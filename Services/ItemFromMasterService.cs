using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>What came of one attempt to create a stock item from the catalogue.</summary>
    public class CreateFromMasterResult
    {
        /// <summary>The item, created or found; null when nothing was created.</summary>
        public Item? Item { get; set; }

        /// <summary>True when this call is the one that created it.</summary>
        public bool Created { get; set; }

        /// <summary>True when the item was already there and was handed back unchanged.</summary>
        public bool AlreadyExisted { get; set; }

        /// <summary>Why nothing was created. Null when something was.</summary>
        public string? Error { get; set; }

        /// <summary>
        /// Things worth saying that did not stop the item being created: a field that fell
        /// back to a default, a missing price list, a catalogue field the Item table has
        /// nowhere to put.
        /// </summary>
        public List<string> Warnings { get; } = new();

        public bool Succeeded => Item != null && Error == null;

        public static CreateFromMasterResult Refused(string error) => new() { Error = error };
    }

    /// <summary>One candidate for a part number somebody typed.</summary>
    public record MasterCandidate(string Make_Code, string No_, string? Description, string? Make_Description);

    /// <summary>What a typed part number turned out to be.</summary>
    public enum TypedNumberOutcome
    {
        /// <summary>Already a stock item; nothing to do.</summary>
        Known,

        /// <summary>Not stocked, in the catalogue once, and now created.</summary>
        Created,

        /// <summary>In the catalogue under more than one make; somebody must choose.</summary>
        Ambiguous,

        /// <summary>Not stocked and not in the catalogue either.</summary>
        NotFound,

        /// <summary>In the catalogue, but this user may not create items.</summary>
        NotAllowed,

        /// <summary>In the catalogue once, but creating it failed.</summary>
        Failed
    }

    public class TypedNumberResult
    {
        public TypedNumberOutcome Outcome { get; set; }

        /// <summary>The stock item, for Known and Created.</summary>
        public Item? Item { get; set; }

        /// <summary>The makes to choose between, for Ambiguous.</summary>
        public List<MasterCandidate> Candidates { get; } = new();

        public List<string> Warnings { get; } = new();

        /// <summary>A Czech sentence for the user, whatever the outcome.</summary>
        public string? Message { get; set; }
    }

    public interface IItemFromMasterService
    {
        /// <summary>
        /// Creates one stock item from a catalogue row, or hands back the one that is
        /// already there. Does not check permissions - the caller does, because the answer
        /// differs by where the request came from.
        /// </summary>
        Task<CreateFromMasterResult> CreateAsync(string? makeCode, string? no);

        /// <summary>
        /// The catalogue rows for a part number, across every make, blocked ones left out.
        /// </summary>
        Task<List<MasterCandidate>> FindByNumberAsync(string? no);

        /// <summary>
        /// The whole story for a number somebody typed: known, created, ambiguous, missing
        /// or not allowed. This is what both the browser and a plain form post go through,
        /// so the two cannot disagree.
        /// </summary>
        Task<TypedNumberResult> ResolveTypedNumberAsync(string? no);
    }

    /// <summary>
    /// Creating a stock item out of a manufacturer's catalogue row.
    ///
    /// The catalogue says what the part is. What it is worth and how it is booked come from
    /// the two services built for exactly that: the defaults and the conversion table say
    /// which groups and unit it gets, the price calculation says what it costs. Nothing is
    /// decided here that is already decided somewhere else; this is the step that puts a
    /// row in the Item table and nothing more.
    /// </summary>
    public class ItemFromMasterService : IItemFromMasterService
    {
        private readonly CardisDbContext _context;
        private readonly IMasterDefaultsService _defaults;
        private readonly IItemPriceCalcService _priceCalc;
        private readonly ICurrentUserService _currentUser;

        public ItemFromMasterService(
            CardisDbContext context,
            IMasterDefaultsService defaults,
            IItemPriceCalcService priceCalc,
            ICurrentUserService currentUser)
        {
            _context = context;
            _defaults = defaults;
            _priceCalc = priceCalc;
            _currentUser = currentUser;
        }

        /// <summary>
        /// The catalogue fields the field catalogue knows by the same name. Shared with the
        /// Setup page's preview so that what it predicts is what creation does.
        /// </summary>
        public static Dictionary<string, string?> MasterValuesOf(ItemMaster master) =>
            new(StringComparer.Ordinal)
            {
                ["Product_Group"] = master.Product_Group,
                ["VAT_Group"] = master.VAT_Group,
                ["Base_Unit_of_Measure"] = master.Base_Unit_of_Measure,
                ["Item_Group"] = master.Item_Group
            };

        public async Task<List<MasterCandidate>> FindByNumberAsync(string? no)
        {
            if (string.IsNullOrWhiteSpace(no))
            {
                return new List<MasterCandidate>();
            }

            var number = no.Trim();

            // Equality on the leading key column of IX_Item_Master_No, so this seeks the
            // index rather than scanning a catalogue of millions of rows. The database
            // collation is case-insensitive, so no casing work is needed or wanted - any
            // would stop the index being used.
            return await _context.ItemMasters
                .AsNoTracking()
                .Where(m => m.No_ == number && !m.Blocked)
                .OrderBy(m => m.Make_Code)
                .Select(m => new MasterCandidate(
                    m.Make_Code,
                    m.No_,
                    m.Description,
                    _context.Makes.Where(k => k.Code == m.Make_Code).Select(k => k.Description).FirstOrDefault()))
                .ToListAsync();
        }

        public async Task<TypedNumberResult> ResolveTypedNumberAsync(string? no)
        {
            var result = new TypedNumberResult();

            if (string.IsNullOrWhiteSpace(no))
            {
                result.Outcome = TypedNumberOutcome.NotFound;

                return result;
            }

            var number = no.Trim();

            var existing = await _context.Items.FirstOrDefaultAsync(i => i.Code == number);

            if (existing != null)
            {
                result.Outcome = TypedNumberOutcome.Known;
                result.Item = existing;

                return result;
            }

            var candidates = await FindByNumberAsync(number);

            if (candidates.Count == 0)
            {
                result.Outcome = TypedNumberOutcome.NotFound;
                result.Message = "Zboží nenalezeno.";

                return result;
            }

            // The catalogue has it, so from here on the answer depends on whether this
            // person is allowed to put it in stock.
            if (!_currentUser.HasPermission(Permissions.ItemCreateFromMaster))
            {
                result.Outcome = TypedNumberOutcome.NotAllowed;
                result.Message = "Zboží není založeno, požádejte oprávněnou osobu.";

                return result;
            }

            if (candidates.Count > 1)
            {
                result.Outcome = TypedNumberOutcome.Ambiguous;
                result.Candidates.AddRange(candidates);
                result.Message = $"Číslo {number} je v katalogu u více značek "
                    + $"({string.Join(", ", candidates.Select(c => c.Make_Code))}) - vyberte značku.";

                return result;
            }

            var only = candidates[0];
            var created = await CreateAsync(only.Make_Code, only.No_);

            result.Warnings.AddRange(created.Warnings);

            if (!created.Succeeded)
            {
                result.Outcome = TypedNumberOutcome.Failed;
                result.Message = created.Error;

                return result;
            }

            result.Outcome = created.AlreadyExisted ? TypedNumberOutcome.Known : TypedNumberOutcome.Created;
            result.Item = created.Item;
            result.Message = created.AlreadyExisted
                ? null
                : $"Zboží {created.Item!.Code} založeno z katalogu značky {only.Make_Code}.";

            return result;
        }

        public async Task<CreateFromMasterResult> CreateAsync(string? makeCode, string? no)
        {
            if (string.IsNullOrWhiteSpace(makeCode) || string.IsNullOrWhiteSpace(no))
            {
                return CreateFromMasterResult.Refused("Zadejte značku a číslo z katalogu výrobce.");
            }

            var make = makeCode.Trim();
            var number = no.Trim();

            var master = await _context.ItemMasters
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Make_Code == make && m.No_ == number);

            if (master == null)
            {
                return CreateFromMasterResult.Refused(
                    $"V katalogu výrobce není číslo '{number}' pro značku '{make}'.");
            }

            if (master.Blocked)
            {
                return CreateFromMasterResult.Refused(
                    $"Díl {number} je v katalogu značky {make} blokovaný, zboží z něj nelze založit.");
            }

            // Already stocked? Then this call has nothing to do. Checked before the
            // transaction so that the ordinary repeat - two people quoting the same part
            // minutes apart - costs one read and no lock at all.
            var settled = await AlreadySettledAsync(number, make);

            if (settled != null)
            {
                return settled;
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            // And again inside it, because between the read above and here somebody else
            // may have created it.
            settled = await AlreadySettledAsync(number, make);

            if (settled != null)
            {
                await transaction.CommitAsync();

                return settled;
            }

            var resolved = await _defaults.ResolveAsync(
                MasterFieldCatalog.Item, make, MasterValuesOf(master));

            if (!resolved.CanCreate)
            {
                // Nothing is created while a required field is empty: an item with no
                // product group cannot be posted, so it would only fail later, further
                // from whoever could fix it.
                await transaction.RollbackAsync();

                return CreateFromMasterResult.Refused(
                    $"Zboží {number} nelze založit. " + string.Join(" ", resolved.Messages));
            }

            var item = new Item
            {
                Code = number,
                Make_Code = make,
                Description = master.Description,
                // Straight from the catalogue rather than through MasterFieldCatalog: the
                // vendor is not a dealer's decision to preset, it is who the manufacturer
                // says sells the part.
                Vendor_No = string.IsNullOrWhiteSpace(master.Vendor_No)
                    ? null
                    : master.Vendor_No.Trim(),
                Created_From_Master = true
            };

            ApplyResolved(item, resolved);

            // After ApplyResolved, never before: it writes every field of the catalogue,
            // a field with no default included, so an initial value here would be
            // overwritten with null. An item with no type cannot be received.
            item.Item_Type = ItemTypes.OrDefault(item.Item_Type);

            _context.Items.Add(item);

            var result = new CreateFromMasterResult { Item = item, Created = true };

            result.Warnings.AddRange(resolved.Warnings);

            foreach (var field in resolved.Fields.Where(f =>
                f.Source is MasterValueSource.MakeDefault or MasterValueSource.AllMakesDefault))
            {
                result.Warnings.Add($"{field.Field.Label}: použita výchozí hodnota '{field.Value}'.");
            }

            // A part the manufacturer has not priced is still a part. The item is created
            // without prices and the warning says so, rather than refusing the sale.
            var prices = await _priceCalc.ApplyAsync(item);

            if (!prices.HasChanges)
            {
                result.Warnings.Add(
                    "Ceny se nepodařilo spočítat, zboží je založené bez cen "
                    + "(zkontrolujte ceník výrobce a pravidla v Setup > Cenotvorba).");
            }

            result.Warnings.AddRange(prices.Warnings);

            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                // Two requests for the same number at the same moment: the slower one
                // loses on the primary key. The row it wanted exists, which is all the
                // caller wanted, so it is read back rather than reported as a failure.
                await transaction.RollbackAsync();

                _context.ChangeTracker.Clear();

                var raced = await AlreadySettledAsync(number, make);

                return raced ?? CreateFromMasterResult.Refused(
                    $"Zboží {number} se nepodařilo založit, zkuste to znovu.");
            }

            return result;
        }

        /// <summary>
        /// Whether the number is already decided one way or the other: the same item on
        /// this make is success, the same number on another make is a refusal, because the
        /// Item table is keyed by number alone and two makes cannot share one.
        /// </summary>
        private async Task<CreateFromMasterResult?> AlreadySettledAsync(string number, string make)
        {
            var existing = await _context.Items.FirstOrDefaultAsync(i => i.Code == number);

            if (existing == null)
            {
                return null;
            }

            if (string.Equals(existing.Make_Code, make, StringComparison.OrdinalIgnoreCase))
            {
                return new CreateFromMasterResult { Item = existing, AlreadyExisted = true };
            }

            return CreateFromMasterResult.Refused(
                $"Číslo {number} už existuje u značky {existing.Make_Code ?? "(bez značky)"}.");
        }

        /// <summary>
        /// Writes the resolved catalogue fields onto the item. Each field of the field
        /// catalogue is matched to the Item column of the same name, so adding a field to
        /// the catalogue does not mean editing this method - only the fields the Item table
        /// genuinely has nowhere to put are called out.
        /// </summary>
        private static void ApplyResolved(Item item, MasterResolveResult resolved)
        {
            foreach (var (name, value) in resolved.Values)
            {
                switch (name)
                {
                    case "Product_Group":
                        item.Product_Group = value;
                        break;

                    case "VAT_Group":
                        item.VAT_Group = value;
                        break;

                    case "Base_Unit_of_Measure":
                        item.Base_Unit_of_Measure = value;
                        break;

                    case "Item_Category":
                        item.Item_Category = value;
                        break;

                    case "Item_Group":
                        item.Item_Group = value;
                        break;

                    case "Item_Type":
                        item.Item_Type = value;
                        break;

                    case "Blocked":
                        item.Blocked = MasterDefaultsService.TryParseBoolean(value, out var blocked) && blocked;
                        break;
                }
            }
        }
    }
}
