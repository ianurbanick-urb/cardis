namespace CARDIS.Services
{
    /// <summary>How a default value is typed in, and therefore how it is checked.</summary>
    public enum MasterFieldEditor
    {
        Text,
        Number,
        Boolean,
        Lookup
    }

    /// <summary>
    /// One field a record created from master can be given a default for: what it is called
    /// on the target table, what it is called to the user, how it is entered, and whether
    /// the record cannot be created without it.
    /// </summary>
    public class MasterField
    {
        public required string Name { get; init; }

        public required string Label { get; init; }

        public MasterFieldEditor Editor { get; init; } = MasterFieldEditor.Text;

        /// <summary>The <c>LookupService</c> key, for <see cref="MasterFieldEditor.Lookup"/>.</summary>
        public string? LookupEntity { get; init; }

        /// <summary>
        /// True when the lookup is only meaningful within one make - a group of parts is
        /// "B" of BMW, not "B" of everything - so the make narrows what is offered and what
        /// counts as valid.
        /// </summary>
        public bool LookupFilteredByMake { get; init; }

        /// <summary>The record cannot be created while this is empty.</summary>
        public bool Required { get; init; }

        /// <summary>One line under the field, where the reason is not obvious.</summary>
        public string? Hint { get; init; }
    }

    /// <summary>
    /// Which fields of which master record type can be given a default, in one place.
    ///
    /// The lists are written out rather than derived from the tables by reflection,
    /// because what belongs here is a judgment the column list cannot make: the key, the
    /// make and the description come from the catalogue itself, the three prices are the
    /// pricing rules' business, and a field nobody should preset has no row.
    /// </summary>
    public static class MasterFieldCatalog
    {
        public const string Item = "Item";
        public const string Model = "Model";
        public const string Labor = "Labor";

        /// <summary>The tabs of the Setup page, in order.</summary>
        public static IReadOnlyList<string> RecordTypes { get; } = new[] { Item, Model, Labor };

        public static string TitleOf(string? recordType) => recordType switch
        {
            Item => "Zboží",
            Model => "Model",
            Labor => "Práce",
            _ => recordType ?? ""
        };

        public static bool IsKnown(string? recordType) =>
            recordType != null && RecordTypes.Contains(recordType, StringComparer.Ordinal);

        /// <summary>
        /// The fields of one record type, or an empty list for a type that has none yet.
        /// Labor is listed as a type on purpose: the table does not exist, and an empty
        /// list says so where a missing entry would look like an oversight.
        /// </summary>
        public static IReadOnlyList<MasterField> For(string? recordType) => recordType switch
        {
            Item => ItemFields,
            Model => ModelFields,
            Labor => Array.Empty<MasterField>(),
            _ => Array.Empty<MasterField>()
        };

        public static MasterField? Find(string? recordType, string? fieldName) =>
            fieldName == null
                ? null
                : For(recordType).FirstOrDefault(f => f.Name == fieldName);

        /// <summary>
        /// Columns of dbo.Item that may be preset. Left out: Code (the key, which comes
        /// from the catalogue number), Make_Code and Description (the catalogue's own),
        /// and Unit_Price, Unit_Cost and List_Price (worked out by the pricing rules, so a
        /// default here would be overwritten on the first recalculation).
        /// </summary>
        private static readonly MasterField[] ItemFields =
        {
            new()
            {
                Name = "Product_Group",
                Label = "Skupina zboží",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "ProductGroup",
                Required = true
            },
            new()
            {
                Name = "VAT_Group",
                Label = "DPH skupina",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "VatGroup",
                Required = true
            },
            new()
            {
                Name = "Base_Unit_of_Measure",
                Label = "Měrná jednotka",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "UnitOfMeasure",
                Required = true
            },
            new()
            {
                Name = "Item_Category",
                Label = "Kategorie zboží",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "ItemCategory"
            },
            new()
            {
                Name = "Item_Group",
                Label = "Skupina dílů",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "ItemGroup",
                LookupFilteredByMake = true,
                Hint = "Pásmo dílů v rámci značky - u výchozí hodnoty pro všechny značky nemá smysl."
            },
            new()
            {
                Name = "Item_Type",
                Label = "Typ zboží",
                Editor = MasterFieldEditor.Text,
                Hint = "Inventory pro skladové zboží, Service pro nehmotné."
            },
            new()
            {
                Name = "Blocked",
                Label = "Blokováno",
                Editor = MasterFieldEditor.Boolean,
                Hint = "Zakládat zboží zablokované má smysl, dokud ho někdo neprojde."
            }
        };

        /// <summary>
        /// Columns of dbo.Model on the same terms. The table is narrow: Code, Description
        /// and Make come from the catalogue, which leaves the two booking groups.
        /// </summary>
        private static readonly MasterField[] ModelFields =
        {
            new()
            {
                Name = "Product_Group",
                Label = "Skupina zboží",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "ProductGroup",
                Required = true
            },
            new()
            {
                Name = "VAT_Group",
                Label = "DPH skupina",
                Editor = MasterFieldEditor.Lookup,
                LookupEntity = "VatGroup",
                Required = true
            }
        };
    }
}
