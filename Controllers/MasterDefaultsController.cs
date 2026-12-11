using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Sklad: what a record created from a manufacturer's catalogue is given.
    ///
    /// One grid per record type, one row per field that can be preset, filtered by make.
    /// With a make selected, a field the make has no row of its own for shows the blanket
    /// value greyed out, so it is clear whether a value is this make's decision or everyone's.
    ///
    /// Nothing is created here. "Vyzkoušet na čísle" runs the same resolution the creation
    /// phase will run and only shows the answer.
    /// </summary>
    [HasPermission(Permissions.SetupMasterDefaultsView)]
    public class MasterDefaultsController : Controller
    {
        /// <summary>
        /// How many distinct catalogue values one scan offers. A catalogue of millions of
        /// parts can still use only a handful of group codes, but nothing guarantees it,
        /// and a page of two thousand rows nobody can fill in helps no one.
        /// </summary>
        private const int ScanLimit = 200;

        private readonly CardisDbContext _context;
        private readonly IMasterDefaultsService _defaults;
        private readonly LookupService _lookups;
        private readonly ICurrentUserService _currentUser;

        public MasterDefaultsController(
            CardisDbContext context,
            IMasterDefaultsService defaults,
            LookupService lookups,
            ICurrentUserService currentUser)
        {
            _context = context;
            _defaults = defaults;
            _lookups = lookups;
            _currentUser = currentUser;
        }

        /// <summary>The form field one default is posted under. Catalogue names only.</summary>
        private static string FormKey(MasterField field) => "value_" + field.Name;

        /// <summary>Czech counts one, few and many differently, and the message shows it.</summary>
        private static string Changes(int count) => count switch
        {
            1 => "změna",
            >= 2 and <= 4 => "změny",
            _ => "změn"
        };

        public async Task<IActionResult> Index(string? recordType, string? make)
        {
            return View(await BuildAsync(recordType, make, null, null));
        }

        /// <summary>
        /// The conversion tab. Its own page rather than a section of the defaults grid,
        /// because the two are keyed differently: a default is one row per field, a
        /// conversion is one row per value of a field.
        /// </summary>
        public async Task<IActionResult> Conversions(
            string? recordType, string? make,
            string? filterField, string? filterSource, bool scan = false)
        {
            return View(await BuildConversionsAsync(recordType, make, filterField, filterSource, scan));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupMasterDefaultsEdit)]
        public async Task<IActionResult> AddConversion(
            string? recordType, string? make, string? fieldName, string? sourceField, string? masterValue)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;
            var makeCode = (make ?? "").Trim();
            var target = MasterFieldCatalog.Find(type, fieldName);
            var value = (masterValue ?? "").Trim();

            // The source may be left empty, meaning the field sets itself from itself.
            var source = (sourceField ?? "").Trim();

            if (target == null)
            {
                TempData["Error"] = "Vyberte cílové pole.";
            }
            else if (value.Length == 0)
            {
                TempData["Error"] = "Zadejte hodnotu, která je v master katalogu.";
            }
            else if (source.Length > 0 && MasterFieldCatalog.Find(type, source) == null)
            {
                TempData["Error"] = $"Zdrojové pole '{source}' není v katalogu polí.";
            }
            else
            {
                var converted = Request.Form["convertedValue_" + target.Name].ToString();
                var error = await _defaults.ValidateAsync(target, converted, makeCode);

                if (error != null)
                {
                    TempData["Error"] = error;
                }
                else if (await _context.MasterValueConverts.AnyAsync(c =>
                    c.Make_Code == makeCode && c.Record_Type == type
                    && c.Field_Name == target.Name && c.Source_Field == source
                    && c.Master_Value == value))
                {
                    TempData["Error"] = $"Převod pro {target.Label} a hodnotu '{value}' už existuje.";
                }
                else
                {
                    _context.MasterValueConverts.Add(new MasterValueConvert
                    {
                        Make_Code = makeCode,
                        Record_Type = type,
                        Field_Name = target.Name,
                        Source_Field = source,
                        Master_Value = value,
                        Converted_Value = await NormalizeOrNullAsync(target, converted, makeCode)
                    });

                    await _context.SaveChangesAsync();

                    TempData["Result"] = $"Převod {target.Label}: '{value}' přidán.";
                }
            }

            return RedirectToAction(nameof(Conversions), new
            {
                recordType = type,
                make = makeCode,
                filterField = (Request.Form["filterField"].ToString() ?? "").Trim(),
                filterSource = (Request.Form["filterSource"].ToString() ?? "").Trim(),

                // Whoever was working through the list of unmapped values is still working
                // through it; reading the catalogue again is cheaper than making them ask
                // for it after every single line.
                scan = Request.Form["scan"].ToString() == "true"
            });
        }

        /// <summary>
        /// Only the converted value can be changed in place - the other five columns are
        /// the key, so changing one of those is a different row and goes through add.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupMasterDefaultsEdit)]
        public async Task<IActionResult> UpdateConversion(
            string? recordType, string? make, string? fieldName, string? sourceField, string? masterValue)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;
            var makeCode = (make ?? "").Trim();
            var target = MasterFieldCatalog.Find(type, fieldName);
            var source = (sourceField ?? "").Trim();
            var value = (masterValue ?? "").Trim();

            var row = target == null
                ? null
                : await _context.MasterValueConverts.FirstOrDefaultAsync(c =>
                    c.Make_Code == makeCode && c.Record_Type == type
                    && c.Field_Name == target.Name && c.Source_Field == source
                    && c.Master_Value == value);

            if (row == null)
            {
                TempData["Error"] = "Takový převod už v tabulce není.";
            }
            else
            {
                var converted = Request.Form["convertedValue_" + target!.Name].ToString();
                var error = await _defaults.ValidateAsync(target, converted, makeCode);

                if (error != null)
                {
                    TempData["Error"] = error;
                }
                else
                {
                    row.Converted_Value = await NormalizeOrNullAsync(target, converted, makeCode);

                    await _context.SaveChangesAsync();

                    TempData["Result"] = $"Převod {target.Label}: '{value}' uložen.";
                }
            }

            return RedirectToAction(nameof(Conversions), new
            {
                recordType = type,
                make = makeCode,
                filterField = (Request.Form["filterField"].ToString() ?? "").Trim(),
                filterSource = (Request.Form["filterSource"].ToString() ?? "").Trim(),

                // Whoever was working through the list of unmapped values is still working
                // through it; reading the catalogue again is cheaper than making them ask
                // for it after every single line.
                scan = Request.Form["scan"].ToString() == "true"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupMasterDefaultsEdit)]
        public async Task<IActionResult> DeleteConversion(
            string? recordType, string? make, string? fieldName, string? sourceField, string? masterValue)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;
            var makeCode = (make ?? "").Trim();
            var source = (sourceField ?? "").Trim();
            var value = (masterValue ?? "").Trim();
            var name = (fieldName ?? "").Trim();

            var row = await _context.MasterValueConverts.FirstOrDefaultAsync(c =>
                c.Make_Code == makeCode && c.Record_Type == type
                && c.Field_Name == name && c.Source_Field == source
                && c.Master_Value == value);

            if (row != null)
            {
                _context.MasterValueConverts.Remove(row);

                await _context.SaveChangesAsync();

                TempData["Result"] = "Převod smazán.";
            }

            return RedirectToAction(nameof(Conversions), new
            {
                recordType = type,
                make = makeCode,
                filterField = (Request.Form["filterField"].ToString() ?? "").Trim(),
                filterSource = (Request.Form["filterSource"].ToString() ?? "").Trim(),

                // Whoever was working through the list of unmapped values is still working
                // through it; reading the catalogue again is cheaper than making them ask
                // for it after every single line.
                scan = Request.Form["scan"].ToString() == "true"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupMasterDefaultsEdit)]
        public async Task<IActionResult> Save(string? recordType, string? make)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;
            var makeCode = (make ?? "").Trim();
            var fields = MasterFieldCatalog.For(type);

            if (fields.Count == 0)
            {
                return RedirectToAction(nameof(Index), new { recordType = type, make = makeCode });
            }

            // Everything is checked before anything is written: a page saved with one bad
            // code should not leave the other six fields half-applied.
            var errors = new List<string>();
            var wanted = new Dictionary<string, string?>(StringComparer.Ordinal);

            foreach (var field in fields)
            {
                var posted = Request.Form[FormKey(field)].ToString();

                if (string.IsNullOrWhiteSpace(posted))
                {
                    wanted[field.Name] = null;
                    continue;
                }

                var error = await _defaults.ValidateAsync(field, posted, makeCode);

                if (error != null)
                {
                    errors.Add(error);
                    continue;
                }

                wanted[field.Name] = await NormalizeAsync(field, posted, makeCode);
            }

            if (errors.Count > 0)
            {
                TempData["Error"] = string.Join(" ", errors);

                return RedirectToAction(nameof(Index), new { recordType = type, make = makeCode });
            }

            var existing = await _context.MasterDefaults
                .Where(d => d.Record_Type == type && d.Make_Code == makeCode)
                .ToListAsync();

            var changed = 0;

            foreach (var field in fields)
            {
                var value = wanted[field.Name];
                var row = existing.FirstOrDefault(d => d.Field_Name == field.Name);

                if (string.IsNullOrWhiteSpace(value))
                {
                    // An emptied field is not an empty default - it is no default at all,
                    // so the row goes and the make falls back to the blanket value.
                    if (row != null)
                    {
                        _context.MasterDefaults.Remove(row);
                        changed++;
                    }

                    continue;
                }

                if (row == null)
                {
                    _context.MasterDefaults.Add(new MasterDefault
                    {
                        Make_Code = makeCode,
                        Record_Type = type,
                        Field_Name = field.Name,
                        Default_Value = value
                    });

                    changed++;
                }
                else if (row.Default_Value != value)
                {
                    row.Default_Value = value;
                    changed++;
                }
            }

            if (changed > 0)
            {
                await _context.SaveChangesAsync();
            }

            TempData["Result"] = changed > 0
                ? $"Výchozí hodnoty uloženy ({changed} {Changes(changed)})."
                : "Nebylo co uložit.";

            return RedirectToAction(nameof(Index), new { recordType = type, make = makeCode });
        }

        /// <summary>
        /// Shows what one catalogue number would come out as. Read-only on purpose: the
        /// point is to find a missing default before a thousand items are created with it.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Test(string? recordType, string? make, string? testMake, string? no)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;

            return View(nameof(Index), await BuildAsync(type, make, testMake, no));
        }

        private async Task<MasterConversionsViewModel> BuildConversionsAsync(
            string? recordType, string? make,
            string? filterField = null, string? filterSource = null, bool scan = false)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;
            var makeCode = (make ?? "").Trim();
            var fields = MasterFieldCatalog.For(type);

            var target = MasterFieldCatalog.Find(type, filterField);
            var fieldFilter = target?.Name ?? "";

            // Empty means the field translates itself; that is both the common case and
            // what the stored rows hold, so it is kept as the empty string throughout.
            var source = MasterFieldCatalog.Find(type, filterSource)?.Name ?? "";

            if (source == fieldFilter)
            {
                source = "";
            }

            var stored = await _defaults.GetConversionsAsync(type, makeCode);

            if (fieldFilter.Length > 0)
            {
                stored = stored
                    .Where(c => string.Equals(c.Field_Name, fieldFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            var rows = stored
                .OrderByDescending(c => c.Make_Code.Length > 0)
                .ThenBy(c => c.Field_Name)
                .ThenBy(c => c.Master_Value)
                .Select(c =>
                {
                    var field = MasterFieldCatalog.Find(type, c.Field_Name);
                    var sourceName = c.Source_Field.Trim().Length > 0
                        ? c.Source_Field.Trim()
                        : c.Field_Name;

                    return new MasterConversionRowViewModel
                    {
                        Row = c,
                        Field = field,
                        SourceLabel = MasterFieldCatalog.Find(type, sourceName)?.Label ?? sourceName,
                        FromAllMakes = makeCode.Length > 0 && c.Make_Code.Length == 0
                    };
                })
                .ToList();

            var candidates = new List<MasterValueCandidateViewModel>();
            string? scanMessage = null;

            if (scan && target != null)
            {
                // Read from the source field when one is named, because that is the column
                // the values will be matched against when a part is created.
                var readFrom = source.Length > 0 ? source : target.Name;
                var found = await _defaults.ScanMasterValuesAsync(type, makeCode, readFrom, ScanLimit);

                scanMessage = found.Message;

                if (found.Truncated)
                {
                    scanMessage = $"Hodnot je víc než {ScanLimit}, zobrazeno prvních "
                        + $"{ScanLimit} podle počtu dílů. Zužte filtr značkou.";
                }

                // A value already translated is in the grid above; offering it again would
                // only invite a duplicate the add refuses anyway.
                var known = stored
                    .Where(c => string.Equals(c.Field_Name, target.Name, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(c.Source_Field.Trim(), source, StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.Master_Value.Trim())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                candidates = found.Values
                    .Where(v => !known.Contains(v.Value.Trim()))
                    .Select(v => new MasterValueCandidateViewModel { Value = v.Value, Count = v.Count })
                    .ToList();

                if (candidates.Count == 0 && scanMessage == null)
                {
                    scanMessage = found.Values.Count == 0
                        ? null
                        : "Všechny hodnoty z master katalogu už převod mají.";
                }
            }

            return new MasterConversionsViewModel
            {
                RecordType = type,
                MakeCode = makeCode,
                Makes = await _context.Makes.OrderBy(m => m.Code).ToListAsync(),
                Fields = fields.ToList(),
                Rows = rows,
                CanEdit = _currentUser.HasPermission(Permissions.SetupMasterDefaultsEdit),
                FieldFilter = fieldFilter,
                SourceFilter = source,
                Scanned = scan && target != null,
                Candidates = candidates,
                ScanMessage = scanMessage,
                ScannedField = scan ? target : null,
                ScannedSource = source
            };
        }

        /// <summary>
        /// A converted value stored the way its code table spells it, or null when the
        /// conversion deliberately throws the catalogue value away.
        /// </summary>
        private async Task<string?> NormalizeOrNullAsync(MasterField field, string? value, string makeCode)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : await NormalizeAsync(field, value, makeCode);
        }

        private async Task<MasterDefaultsViewModel> BuildAsync(
            string? recordType, string? make, string? testMake, string? testNo)
        {
            var type = MasterFieldCatalog.IsKnown(recordType) ? recordType! : MasterFieldCatalog.Item;
            var makeCode = (make ?? "").Trim();

            var makes = await _context.Makes.OrderBy(m => m.Code).ToListAsync();
            var stored = await _defaults.GetRowsAsync(type, makeCode);

            var rows = MasterFieldCatalog.For(type)
                .Select(field => new MasterDefaultRowViewModel
                {
                    Field = field,
                    OwnValue = stored
                        .FirstOrDefault(d => d.Make_Code == makeCode && d.Field_Name == field.Name)
                        ?.Default_Value,
                    AllMakesValue = makeCode.Length == 0
                        ? null
                        : stored
                            .FirstOrDefault(d => d.Make_Code == "" && d.Field_Name == field.Name)
                            ?.Default_Value
                })
                .ToList();

            MasterResolveResult? preview = null;
            ItemMaster? master = null;
            var previewMake = (testMake ?? "").Trim();
            var previewNo = (testNo ?? "").Trim();

            if (previewNo.Length > 0 && type == MasterFieldCatalog.Item)
            {
                master = await _context.ItemMasters
                    .FirstOrDefaultAsync(m => m.Make_Code == previewMake && m.No_ == previewNo);

                if (master == null)
                {
                    TempData["Error"] = $"V master katalogu není číslo '{previewNo}' "
                        + $"pro značku '{previewMake}'.";
                }
                else
                {
                    // Only the fields the catalogue actually carries are handed over; the
                    // rest have nothing to say and fall through to the defaults.
                    preview = await _defaults.ResolveAsync(type, previewMake,
                        ItemFromMasterService.MasterValuesOf(master));
                }
            }

            return new MasterDefaultsViewModel
            {
                RecordType = type,
                MakeCode = makeCode,
                Makes = makes,
                Rows = rows,
                CanEdit = _currentUser.HasPermission(Permissions.SetupMasterDefaultsEdit),
                Preview = preview,
                PreviewNo = previewNo.Length > 0 ? previewNo : null,
                PreviewMake = previewMake.Length > 0 ? previewMake : null,
                PreviewMaster = master
            };
        }

        /// <summary>
        /// Stores one spelling of each kind of value, so two rows meaning the same thing
        /// cannot read differently: a code as its table spells it, a flag as 1 or 0.
        /// </summary>
        private async Task<string?> NormalizeAsync(MasterField field, string value, string makeCode)
        {
            var trimmed = value.Trim();

            switch (field.Editor)
            {
                case MasterFieldEditor.Lookup:
                    var (_, code) = await _lookups.ResolveAsync(
                        field.LookupEntity!, trimmed, MasterDefaultsService.FilterFor(field, makeCode));

                    return code ?? trimmed;

                case MasterFieldEditor.Boolean:
                    return MasterDefaultsService.TryParseBoolean(trimmed, out var flag)
                        ? (flag ? "1" : "0")
                        : trimmed;

                default:
                    return trimmed;
            }
        }
    }
}
