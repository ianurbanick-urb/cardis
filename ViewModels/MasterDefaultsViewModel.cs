using CARDIS.Models;
using CARDIS.Services;

namespace CARDIS.ViewModels
{
    /// <summary>One row of the Setup grid: a field, what it holds, and where that came from.</summary>
    public class MasterDefaultRowViewModel
    {
        public required MasterField Field { get; init; }

        /// <summary>What is written for the make being edited, if anything.</summary>
        public string? OwnValue { get; init; }

        /// <summary>What is written for every make, shown greyed out when nothing is own.</summary>
        public string? AllMakesValue { get; init; }

        /// <summary>
        /// True when this make has nothing of its own and is living off the blanket row.
        /// Only ever true while a particular make is selected.
        /// </summary>
        public bool Inherited => OwnValue == null && AllMakesValue != null;

        /// <summary>What the editor shows: the make's own value, never the inherited one.</summary>
        public string? EditorValue => OwnValue;

        /// <summary>What the field would end up holding, own value or inherited.</summary>
        public string? EffectiveValue => OwnValue ?? AllMakesValue;
    }

    /// <summary>What the tab strip needs: where we are, and what the links carry over.</summary>
    public class MasterDefaultsTabsViewModel
    {
        public string RecordType { get; init; } = MasterFieldCatalog.Item;

        public string MakeCode { get; init; } = "";

        /// <summary>True on the conversion tab, so the record-type tabs read as inactive.</summary>
        public bool OnConversions { get; init; }
    }

    /// <summary>One stored conversion, with the catalogue field it sets resolved.</summary>
    public class MasterConversionRowViewModel
    {
        public required MasterValueConvert Row { get; init; }

        /// <summary>Null when the row names a field the catalogue no longer lists.</summary>
        public MasterField? Field { get; init; }

        /// <summary>The source field's label, or the target's when the row names none.</summary>
        public string SourceLabel { get; init; } = "";

        /// <summary>True for a row that applies to every make, seen while a make is picked.</summary>
        public bool FromAllMakes { get; init; }
    }

    /// <summary>The conversion tab: one record type, one make filter, one grid.</summary>
    public class MasterConversionsViewModel
    {
        public string RecordType { get; init; } = MasterFieldCatalog.Item;

        public string MakeCode { get; init; } = "";

        public List<Make> Makes { get; init; } = new();

        /// <summary>The fields the two selects offer, and what the editors are built from.</summary>
        public List<MasterField> Fields { get; init; } = new();

        public List<MasterConversionRowViewModel> Rows { get; init; } = new();

        public bool CanEdit { get; init; }

        /// <summary>The field the grid is narrowed to; empty means every field.</summary>
        public string FieldFilter { get; init; } = "";

        /// <summary>
        /// Which catalogue column the values are read from. Empty means the same one the
        /// filter names - the usual case; another field is how a value is derived, the
        /// category from the parts group.
        /// </summary>
        public string SourceFilter { get; init; } = "";

        /// <summary>Set once "Načti hodnoty z masteru" has run, even if it found nothing.</summary>
        public bool Scanned { get; init; }

        /// <summary>Catalogue values with no conversion yet, offered to be mapped.</summary>
        public List<MasterValueCandidateViewModel> Candidates { get; init; } = new();

        /// <summary>Why the scan found nothing, or that it stopped at the limit.</summary>
        public string? ScanMessage { get; init; }

        /// <summary>The field the candidates belong to; null when nothing was scanned.</summary>
        public MasterField? ScannedField { get; init; }

        /// <summary>The source field name the candidates were read from.</summary>
        public string ScannedSource { get; init; } = "";

        public string Title => MasterFieldCatalog.TitleOf(RecordType);
    }

    /// <summary>
    /// A value the catalogue uses that nothing translates yet. It is not a row of the
    /// conversion table and is not saved - it is an offer to make one.
    /// </summary>
    public class MasterValueCandidateViewModel
    {
        public string Value { get; init; } = "";

        /// <summary>How many catalogue parts carry it.</summary>
        public int Count { get; init; }
    }

    /// <summary>The Setup page: one record type, one make filter, one grid, one preview.</summary>
    public class MasterDefaultsViewModel
    {
        public string RecordType { get; init; } = MasterFieldCatalog.Item;

        /// <summary>Empty means the row set that applies to every make.</summary>
        public string MakeCode { get; init; } = "";

        public List<Make> Makes { get; init; } = new();

        public List<MasterDefaultRowViewModel> Rows { get; init; } = new();

        public bool CanEdit { get; init; }

        /// <summary>Filled in only after "Vyzkoušet na čísle".</summary>
        public MasterResolveResult? Preview { get; init; }

        public string? PreviewNo { get; init; }

        public string? PreviewMake { get; init; }

        /// <summary>The catalogue row the preview was built from, for the heading.</summary>
        public ItemMaster? PreviewMaster { get; init; }

        public bool IsEditable => Rows.Count > 0;

        public string Title => MasterFieldCatalog.TitleOf(RecordType);
    }
}
