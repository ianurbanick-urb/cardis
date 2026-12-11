using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>What one field of a record created from master ends up holding, and why.</summary>
    public class MasterResolvedField
    {
        public required MasterField Field { get; init; }

        public string? Value { get; set; }

        /// <summary>Where the value came from, for the preview to show.</summary>
        public MasterValueSource Source { get; set; }

        /// <summary>
        /// Set when the catalogue did carry a value but it names a code the code table does
        /// not hold, so it was treated as empty and a default took over.
        /// </summary>
        public string? RejectedMasterValue { get; set; }

        /// <summary>
        /// Set when a conversion did match but what it converts to names a code the code
        /// table does not hold - which only a change made straight in the database can
        /// cause, since the Setup page refuses to save one.
        /// </summary>
        public string? RejectedConvertedValue { get; set; }

        /// <summary>Which master field the value was read from - the derived-value case.</summary>
        public string? SourceFieldName { get; set; }

        /// <summary>What that field held before any conversion.</summary>
        public string? RawMasterValue { get; set; }

        /// <summary>
        /// Which conversion won: the make's own, or the one written for every make. Empty
        /// string means every make; null means no conversion was involved.
        /// </summary>
        public string? ConversionMakeCode { get; set; }

        public bool IsMissingRequired => Field.Required && string.IsNullOrWhiteSpace(Value);
    }

    public enum MasterValueSource
    {
        /// <summary>Nothing anywhere - and for a required field, a problem.</summary>
        None,

        /// <summary>The manufacturer's catalogue said so.</summary>
        Master,

        /// <summary>The catalogue said something and the conversion table translated it.</summary>
        Conversion,

        /// <summary>A default written for this make.</summary>
        MakeDefault,

        /// <summary>A default written for every make.</summary>
        AllMakesDefault
    }

    /// <summary>The whole answer for one record: the fields, and what is still missing.</summary>
    public class MasterResolveResult
    {
        public string RecordType { get; init; } = "";

        public string MakeCode { get; init; } = "";

        public List<MasterResolvedField> Fields { get; } = new();

        /// <summary>Field→value, for whoever actually writes the record.</summary>
        public Dictionary<string, string?> Values { get; } = new(StringComparer.Ordinal);

        public List<MasterField> MissingRequired { get; } = new();

        /// <summary>One Czech sentence per missing required field, ready to show.</summary>
        public List<string> Messages { get; } = new();

        /// <summary>
        /// Things that went wrong without stopping anything: a conversion pointing at a
        /// code that is not in the code table, so the value it names was dropped.
        /// </summary>
        public List<string> Warnings { get; } = new();

        public bool CanCreate => MissingRequired.Count == 0;
    }

    /// <summary>One value the catalogue actually uses, and on how many parts.</summary>
    /// <param name="Value">The value as the catalogue spells it.</param>
    /// <param name="Count">How many catalogue rows carry it, so the common ones come first.</param>
    public record MasterValueCount(string Value, int Count);

    /// <summary>What reading one catalogue column turned up.</summary>
    public class MasterValueScan
    {
        public List<MasterValueCount> Values { get; } = new();

        /// <summary>True when there were more values than were asked for.</summary>
        public bool Truncated { get; set; }

        /// <summary>Why there is nothing to read, when there is nothing to read.</summary>
        public string? Message { get; set; }
    }

    public interface IMasterDefaultsService
    {
        /// <summary>
        /// The defaults in force for a make: its own rows, falling back to the rows written
        /// for every make.
        /// </summary>
        Task<Dictionary<string, string?>> GetDefaultsAsync(string recordType, string? makeCode);

        /// <summary>The rows exactly as stored, for the Setup page to tell the two apart.</summary>
        Task<List<MasterDefault>> GetRowsAsync(string recordType, string? makeCode);

        /// <summary>
        /// The conversions in force for a make: its own rows and the rows written for every
        /// make, both kept, because the Setup page shows which is which.
        /// </summary>
        Task<List<MasterValueConvert>> GetConversionsAsync(string recordType, string? makeCode);

        /// <summary>
        /// The values one field actually carries in the manufacturer's catalogue, commonest
        /// first. This is what makes the conversion table fillable: without it somebody has
        /// to guess what spellings the catalogue uses before they can translate them.
        /// </summary>
        Task<MasterValueScan> ScanMasterValuesAsync(
            string recordType, string? makeCode, string? fieldName, int take);

        /// <summary>
        /// What a record created from master would hold: the catalogue's own value where it
        /// is usable, then the make's default, then the default for every make.
        /// </summary>
        Task<MasterResolveResult> ResolveAsync(
            string recordType, string? makeCode, IDictionary<string, string?>? masterValues);

        /// <summary>
        /// Checks a value someone is about to save. Null means it is fine; otherwise a
        /// Czech sentence saying what is wrong with it.
        /// </summary>
        Task<string?> ValidateAsync(MasterField field, string? value, string? makeCode);
    }

    /// <summary>
    /// The one place that decides what a record created from a master catalogue gets.
    ///
    /// Three sources, in this order: the catalogue, because the manufacturer knows its own
    /// part; then the make's default; then the default for every make. A catalogue value
    /// naming a code this dealer does not have is not usable, so it counts as empty and a
    /// default takes over - that is kinder than creating an item pointing at a group that
    /// does not exist.
    /// </summary>
    public class MasterDefaultsService : IMasterDefaultsService
    {
        private readonly CardisDbContext _context;
        private readonly LookupService _lookups;

        public MasterDefaultsService(CardisDbContext context, LookupService lookups)
        {
            _context = context;
            _lookups = lookups;
        }

        public async Task<List<MasterDefault>> GetRowsAsync(string recordType, string? makeCode)
        {
            var make = Normalize(makeCode);

            return await _context.MasterDefaults
                .Where(d => d.Record_Type == recordType && (d.Make_Code == make || d.Make_Code == ""))
                .ToListAsync();
        }

        public async Task<List<MasterValueConvert>> GetConversionsAsync(string recordType, string? makeCode)
        {
            var make = Normalize(makeCode);

            return await _context.MasterValueConverts
                .Where(c => c.Record_Type == recordType && (c.Make_Code == make || c.Make_Code == ""))
                .ToListAsync();
        }

        public async Task<Dictionary<string, string?>> GetDefaultsAsync(string recordType, string? makeCode)
        {
            var make = Normalize(makeCode);
            var rows = await GetRowsAsync(recordType, make);
            var result = new Dictionary<string, string?>(StringComparer.Ordinal);

            // The blanket rows go in first so that the make's own rows overwrite them.
            foreach (var row in rows.Where(r => r.Make_Code == ""))
            {
                result[row.Field_Name] = row.Default_Value;
            }

            if (make.Length > 0)
            {
                foreach (var row in rows.Where(r => r.Make_Code == make))
                {
                    result[row.Field_Name] = row.Default_Value;
                }
            }

            return result;
        }

        public async Task<MasterResolveResult> ResolveAsync(
            string recordType, string? makeCode, IDictionary<string, string?>? masterValues)
        {
            var make = Normalize(makeCode);
            var rows = await GetRowsAsync(recordType, make);
            var conversions = await GetConversionsAsync(recordType, make);
            var result = new MasterResolveResult { RecordType = recordType, MakeCode = make };

            foreach (var field in MasterFieldCatalog.For(recordType))
            {
                var resolved = new MasterResolvedField { Field = field };

                var forField = conversions
                    .Where(c => string.Equals(c.Field_Name, field.Name, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // Which master column this field is read from. A conversion may name
                // another one - a category derived from the group of parts - and a row
                // written for this make decides it before the blanket row does.
                var sourceField = forField
                    .Where(c => c.Source_Field.Trim().Length > 0)
                    .OrderByDescending(c => IsOwnMake(c, make))
                    .Select(c => c.Source_Field.Trim())
                    .FirstOrDefault() ?? field.Name;

                resolved.SourceFieldName = sourceField;

                var fromMaster = Value(masterValues, sourceField);
                resolved.RawMasterValue = fromMaster;

                if (!string.IsNullOrWhiteSpace(fromMaster))
                {
                    var trimmed = fromMaster.Trim();

                    // The database compares codes without regard to case, so the match
                    // here does too - otherwise a catalogue spelling bmw-oem would miss a
                    // row written as BMW-OEM.
                    var conversion = forField
                        .Where(c => string.Equals(EffectiveSource(c, field), sourceField,
                                       StringComparison.OrdinalIgnoreCase)
                            && string.Equals(c.Master_Value.Trim(), trimmed,
                                   StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(c => IsOwnMake(c, make))
                        .FirstOrDefault();

                    if (conversion != null)
                    {
                        var converted = conversion.Converted_Value?.Trim();

                        if (string.IsNullOrWhiteSpace(converted))
                        {
                            // A conversion to nothing is how a catalogue value is thrown
                            // away on purpose; the defaults below then have their say.
                        }
                        else if (await IsUsableAsync(field, converted, make))
                        {
                            resolved.Value = converted;
                            resolved.Source = MasterValueSource.Conversion;
                            resolved.ConversionMakeCode = conversion.Make_Code;
                        }
                        else
                        {
                            // The Setup page refuses to save this, so it means somebody
                            // wrote straight into the table. Say so and carry on.
                            resolved.RejectedConvertedValue = converted;
                            result.Warnings.Add(
                                $"Převod pole {field.Label}: kód '{converted}' v číselníku "
                                + "neexistuje, hodnota z převodníku se nepoužila.");
                        }
                    }
                    else if (await IsUsableAsync(field, trimmed, make))
                    {
                        // A code the dealer does not have is no better than a blank, so it
                        // is put aside - and remembered, so the preview can say what happened.
                        resolved.Value = trimmed;
                        resolved.Source = MasterValueSource.Master;
                    }
                    else
                    {
                        resolved.RejectedMasterValue = trimmed;
                    }
                }

                if (resolved.Value == null)
                {
                    var ownRow = rows.FirstOrDefault(r => r.Make_Code == make
                        && r.Field_Name == field.Name
                        && !string.IsNullOrWhiteSpace(r.Default_Value));

                    if (make.Length > 0 && ownRow != null)
                    {
                        resolved.Value = ownRow.Default_Value;
                        resolved.Source = MasterValueSource.MakeDefault;
                    }
                    else
                    {
                        var allRow = rows.FirstOrDefault(r => r.Make_Code == ""
                            && r.Field_Name == field.Name
                            && !string.IsNullOrWhiteSpace(r.Default_Value));

                        if (allRow != null)
                        {
                            resolved.Value = allRow.Default_Value;
                            resolved.Source = MasterValueSource.AllMakesDefault;
                        }
                    }
                }

                if (resolved.IsMissingRequired)
                {
                    result.MissingRequired.Add(field);
                    result.Messages.Add(MissingMessage(make, field));
                }
                else if (resolved.Value == null && resolved.RejectedMasterValue != null)
                {
                    // The catalogue did say something and it was thrown away. On a field
                    // nobody has to fill in, that would otherwise happen in silence and be
                    // found months later as an empty column, so it is said out loud - with
                    // where to go to fix it, which is the conversion table.
                    result.Warnings.Add(
                        $"{field.Label}: master uvádí '{resolved.RejectedMasterValue}', "
                        + "takový kód ale v číselníku není - pole zůstalo prázdné. "
                        + "Doplňte převod v Setup > Výchozí hodnoty > Převodník hodnot.");
                }

                result.Fields.Add(resolved);
                result.Values[field.Name] = resolved.Value;
            }

            return result;
        }

        /// <summary>
        /// The sentence the specification asks for, naming the make and the field so the
        /// person reading it knows which row to go and write.
        /// </summary>
        public static string MissingMessage(string? makeCode, MasterField field)
        {
            var make = string.IsNullOrWhiteSpace(makeCode) ? "bez značky" : makeCode;

            return $"Pro značku {make} chybí výchozí hodnota {field.Label}, "
                + "doplňte ji v Setup > Výchozí hodnoty";
        }

        public async Task<string?> ValidateAsync(MasterField field, string? value, string? makeCode)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                // Blank is how a default is removed, not an error.
                return null;
            }

            var trimmed = value.Trim();

            switch (field.Editor)
            {
                case MasterFieldEditor.Number:
                    return decimal.TryParse(trimmed,
                        System.Globalization.NumberStyles.Number,
                        System.Globalization.CultureInfo.InvariantCulture, out _)
                        ? null
                        : $"{field.Label}: '{trimmed}' není číslo.";

                case MasterFieldEditor.Boolean:
                    return IsBoolean(trimmed)
                        ? null
                        : $"{field.Label}: zadejte ano nebo ne.";

                case MasterFieldEditor.Lookup:
                    var (isKnown, _) = await _lookups.ResolveAsync(
                        field.LookupEntity!, trimmed, FilterFor(field, makeCode));

                    return isKnown
                        ? null
                        : $"{field.Label}: kód '{trimmed}' v číselníku neexistuje.";

                default:
                    return null;
            }
        }

        /// <summary>
        /// Whether a value out of the catalogue can be used as it stands. Only a code field
        /// can fail this: it has to exist in the code table, and for a make-scoped one, in
        /// that make's part of it.
        /// </summary>
        private async Task<bool> IsUsableAsync(MasterField field, string value, string makeCode)
        {
            return await ValidateAsync(field, value, makeCode) == null;
        }

        /// <summary>
        /// A group of parts means nothing without its make, so the make is handed to the
        /// lookup. Everything else is global and gets no filter.
        /// </summary>
        public static string? FilterFor(MasterField field, string? makeCode) =>
            field.LookupFilteredByMake && !string.IsNullOrWhiteSpace(makeCode) ? makeCode : null;

        /// <summary>
        /// Which master field a conversion row reads from: the one it names, or the field
        /// it sets when it names none.
        /// </summary>
        public static string EffectiveSource(MasterValueConvert row, MasterField field) =>
            row.Source_Field.Trim().Length > 0 ? row.Source_Field.Trim() : field.Name;

        /// <summary>
        /// True for a row belonging to the make being resolved, so it sorts ahead of the
        /// row written for every make.
        /// </summary>
        private static bool IsOwnMake(MasterValueConvert row, string makeCode) =>
            makeCode.Length > 0
            && string.Equals(row.Make_Code, makeCode, StringComparison.OrdinalIgnoreCase);

        /// <summary>Accepts what the form posts and what a person would type.</summary>
        public static bool IsBoolean(string value) =>
            TryParseBoolean(value, out _);

        public static bool TryParseBoolean(string? value, out bool result)
        {
            result = false;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "1":
                case "true":
                case "ano":
                case "on":
                    result = true;
                    return true;

                case "0":
                case "false":
                case "ne":
                case "off":
                    result = false;
                    return true;

                default:
                    return false;
            }
        }

        public async Task<MasterValueScan> ScanMasterValuesAsync(
            string recordType, string? makeCode, string? fieldName, int take)
        {
            var scan = new MasterValueScan();
            var field = MasterFieldCatalog.Find(recordType, fieldName);

            if (field == null)
            {
                scan.Message = "Vyberte pole, jehož hodnoty se mají z master katalogu načíst.";

                return scan;
            }

            if (recordType != MasterFieldCatalog.Item)
            {
                scan.Message = $"Typ záznamu {MasterFieldCatalog.TitleOf(recordType)} nemá "
                    + "v databázi master katalog, ze kterého by se dalo číst.";

                return scan;
            }

            var make = Normalize(makeCode);
            var rows = _context.ItemMasters.AsNoTracking().Where(m => !m.Blocked);

            if (make.Length > 0)
            {
                rows = rows.Where(m => m.Make_Code == make);
            }

            // Named one by one rather than built from the field name: a column name put
            // together from a string is a query nobody can check, and only these four
            // columns are what the catalogue carries anyway.
            var column = field.Name switch
            {
                "Product_Group" => rows.Select(m => m.Product_Group),
                "VAT_Group" => rows.Select(m => m.VAT_Group),
                "Base_Unit_of_Measure" => rows.Select(m => m.Base_Unit_of_Measure),
                "Item_Group" => rows.Select(m => m.Item_Group),
                _ => null
            };

            if (column == null)
            {
                scan.Message = $"Pole {field.Label} v master katalogu není - vyberte ve "
                    + "zdrojovém poli to, ze kterého se má hodnota odvodit.";

                return scan;
            }

            // One more than asked for, so "there are others" needs no second count.
            var found = await column
                .Where(value => value != null && value != "")
                .GroupBy(value => value!)
                .Select(g => new { Value = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Value)
                .Take(take + 1)
                .ToListAsync();

            scan.Truncated = found.Count > take;
            scan.Values.AddRange(found.Take(take).Select(x => new MasterValueCount(x.Value, x.Count)));

            if (scan.Values.Count == 0)
            {
                scan.Message = $"Pole {field.Label} není v master katalogu "
                    + (make.Length > 0 ? $"značky {make} " : "")
                    + "vyplněné u žádného dílu.";
            }

            return scan;
        }

        private static string Normalize(string? makeCode) => (makeCode ?? "").Trim();

        private static string? Value(IDictionary<string, string?>? values, string name) =>
            values != null && values.TryGetValue(name, out var value) ? value : null;
    }
}
