using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>What one run of the calculation did to one item.</summary>
    public class ItemPriceCalcResult
    {
        public string Item_No { get; set; } = "";

        /// <summary>The fields that came out different, by their Item_Price_Base name.</summary>
        public Dictionary<string, decimal> Changed { get; } = new();

        /// <summary>Why a field was left alone: no rule, or no catalogue price to start from.</summary>
        public List<string> Warnings { get; } = new();

        public bool HasChanges => Changed.Count > 0;
    }

    /// <summary>What a run over a whole make did.</summary>
    public class ItemPriceCalcBatchResult
    {
        public int Examined { get; set; }
        public int Changed { get; set; }
        public List<string> Warnings { get; } = new();
    }

    public interface IItemPriceCalcService
    {
        /// <summary>
        /// Works out Unit Price, Unit Cost and List Price for one item from the
        /// manufacturer's price list. Nothing is written: the caller decides.
        /// </summary>
        Task<ItemPriceCalcResult> CalculateAsync(Item item, DateOnly? onDate = null);

        /// <summary>Works the prices out and writes the ones that changed onto the item.</summary>
        Task<ItemPriceCalcResult> ApplyAsync(Item item, DateOnly? onDate = null);

        /// <summary>Recalculates every item of one make, in batches.</summary>
        Task<ItemPriceCalcBatchResult> RecalculateMakeAsync(string makeCode, DateOnly? onDate = null);
    }

    /// <summary>
    /// (A) The item card's prices, worked out from the manufacturer's catalogue.
    ///
    /// For each of the three card fields the service finds the one rule in
    /// Item_File_Price_Calc that governs it, reads the catalogue price that rule starts
    /// from, and applies the rule's percentage. A field with no rule, or whose catalogue
    /// price is missing, is left exactly as it was and reported instead - a price that
    /// silently became zero would be worse than one that stayed stale.
    /// </summary>
    public class ItemPriceCalcService : IItemPriceCalcService
    {
        /// <summary>How many items one round of the batch holds in memory at a time.</summary>
        private const int BatchSize = 1000;

        private readonly CardisDbContext _context;

        public ItemPriceCalcService(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<ItemPriceCalcResult> CalculateAsync(Item item, DateOnly? onDate = null)
        {
            var date = onDate ?? DateOnly.FromDateTime(DateTime.Today);
            var result = new ItemPriceCalcResult { Item_No = item.Code };

            if (string.IsNullOrWhiteSpace(item.Make_Code))
            {
                result.Warnings.Add($"Zboží '{item.Code}' nemá značku - ceny nelze spočítat.");

                return result;
            }

            var rules = await RulesForMakeAsync(item.Make_Code, date);
            var prices = await CatalogPricesAsync(item.Make_Code, item.Code, date);

            foreach (var target in ItemFilePriceCalc.PriceBases)
            {
                var calculated = Calculate(item, target, rules, prices, result);

                if (calculated == null)
                {
                    continue;
                }

                if (Current(item, target) != calculated.Value)
                {
                    result.Changed[target] = calculated.Value;
                }
            }

            return result;
        }

        public async Task<ItemPriceCalcResult> ApplyAsync(Item item, DateOnly? onDate = null)
        {
            var result = await CalculateAsync(item, onDate);

            foreach (var (target, value) in result.Changed)
            {
                Assign(item, target, value);
            }

            return result;
        }

        public async Task<ItemPriceCalcBatchResult> RecalculateMakeAsync(string makeCode, DateOnly? onDate = null)
        {
            var date = onDate ?? DateOnly.FromDateTime(DateTime.Today);
            var batch = new ItemPriceCalcBatchResult();

            if (string.IsNullOrWhiteSpace(makeCode))
            {
                return batch;
            }

            var make = makeCode.Trim();

            // The rules are the same for every item of the make, so they are read once
            // rather than per item; a make with 50 000 parts would otherwise be 50 000
            // identical queries.
            var rules = await RulesForMakeAsync(make, date);

            var lastCode = "";

            while (true)
            {
                // Paged by code rather than by Skip: the rows are being written as we go,
                // and a key-ordered window does not reshuffle underneath the next page.
                var items = await _context.Items
                    .Where(i => i.Make_Code == make && string.Compare(i.Code, lastCode) > 0)
                    .OrderBy(i => i.Code)
                    .Take(BatchSize)
                    .ToListAsync();

                if (items.Count == 0)
                {
                    break;
                }

                lastCode = items[^1].Code;

                var codes = items.Select(i => i.Code).ToList();

                var pricesByItem = (await _context.ItemMasterPrices
                        .AsNoTracking()
                        .Where(p => p.Make_Code == make
                                    && codes.Contains(p.Item_No)
                                    && p.Valid_From_Date <= date
                                    && (p.Valid_To_Date == null || p.Valid_To_Date >= date))
                        .ToListAsync())
                    .GroupBy(p => p.Item_No)
                    .ToDictionary(g => g.Key, g => g.ToList());

                foreach (var item in items)
                {
                    batch.Examined++;

                    var prices = pricesByItem.TryGetValue(item.Code, out var rows)
                        ? Latest(rows)
                        : new Dictionary<string, decimal>();

                    var result = new ItemPriceCalcResult { Item_No = item.Code };

                    foreach (var target in ItemFilePriceCalc.PriceBases)
                    {
                        var calculated = Calculate(item, target, rules, prices, result);

                        if (calculated != null && Current(item, target) != calculated.Value)
                        {
                            Assign(item, target, calculated.Value);
                            result.Changed[target] = calculated.Value;
                        }
                    }

                    if (result.HasChanges)
                    {
                        batch.Changed++;
                    }

                    // Only the first few warnings are kept: a make whose rules are wrong
                    // produces one per item, and a page of 50 000 identical lines tells
                    // the user no more than ten do.
                    foreach (var warning in result.Warnings)
                    {
                        if (batch.Warnings.Count < 10 && !batch.Warnings.Contains(warning))
                        {
                            batch.Warnings.Add(warning);
                        }
                    }
                }

                await _context.SaveChangesAsync();

                if (items.Count < BatchSize)
                {
                    break;
                }
            }

            return batch;
        }

        /// <summary>
        /// The one rule that governs this target for this item, applied. Null means the
        /// field is to be left alone, and the reason has been written to the result.
        /// </summary>
        private static decimal? Calculate(
            Item item,
            string target,
            IReadOnlyList<ItemFilePriceCalc> rules,
            IReadOnlyDictionary<string, decimal> prices,
            ItemPriceCalcResult result)
        {
            var itemGroup = item.Item_Group ?? "";

            var candidates = rules
                .Where(r => r.Item_Price_Base == target)
                .Where(r => r.Item_Group == itemGroup || r.Item_Group == "")
                .ToList();

            if (candidates.Count == 0)
            {
                result.Warnings.Add($"Pro '{target}' není pravidlo výpočtu - pole zůstalo beze změny.");

                return null;
            }

            // A rule's band is read against the catalogue price in that rule's own
            // category, so each candidate is measured against its own starting price.
            var matching = candidates
                .Select(rule => new
                {
                    Rule = rule,
                    Price = prices.TryGetValue(rule.Item_Price_Category, out var price)
                        ? (decimal?)price
                        : null
                })
                .Where(x => x.Price != null && x.Rule.From_Old_Price <= x.Price!.Value)
                .ToList();

            if (matching.Count == 0)
            {
                result.Warnings.Add(
                    $"Pro '{target}' chybí ceníková cena výrobce - pole zůstalo beze změny.");

                return null;
            }

            // A rule written for this very group beats the blanket one; after that the
            // newest rule, and then the highest band it still fits in.
            var winner = matching
                .OrderByDescending(x => x.Rule.Item_Group == itemGroup && itemGroup != "")
                .ThenByDescending(x => x.Rule.Valid_From_Date)
                .ThenByDescending(x => x.Rule.From_Old_Price)
                .First();

            var factor = winner.Rule.Calculation_Type == "Reduction"
                ? 1m - winner.Rule.Factor_Percent / 100m
                : 1m + winner.Rule.Factor_Percent / 100m;

            return Math.Round(winner.Price!.Value * factor, 2, MidpointRounding.AwayFromZero);
        }

        private async Task<List<ItemFilePriceCalc>> RulesForMakeAsync(string makeCode, DateOnly date)
        {
            return await _context.ItemFilePriceCalcs
                .AsNoTracking()
                .Where(r => r.Make_Code == makeCode && r.Valid_From_Date <= date)
                .ToListAsync();
        }

        /// <summary>
        /// The catalogue price per category, already divided down to one unit: a list that
        /// quotes 10 pieces for 500 is 50 a piece, and every rule works on the unit price.
        /// </summary>
        private async Task<Dictionary<string, decimal>> CatalogPricesAsync(
            string makeCode, string itemNo, DateOnly date)
        {
            var rows = await _context.ItemMasterPrices
                .AsNoTracking()
                .Where(p => p.Make_Code == makeCode
                            && p.Item_No == itemNo
                            && p.Valid_From_Date <= date
                            && (p.Valid_To_Date == null || p.Valid_To_Date >= date))
                .ToListAsync();

            return Latest(rows);
        }

        /// <summary>The newest still-valid row per category, as a unit price.</summary>
        private static Dictionary<string, decimal> Latest(IEnumerable<ItemMasterPrice> rows)
        {
            return rows
                .GroupBy(p => p.Item_Price_Category)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var newest = g.OrderByDescending(p => p.Valid_From_Date).First();
                        var per = newest.Qty_per_Price_Indication;

                        return per == 0m ? newest.Price : newest.Price / per;
                    });
        }

        private static decimal? Current(Item item, string target) => target switch
        {
            "Unit Price" => item.Unit_Price,
            "Unit Cost" => item.Unit_Cost,
            "List Price" => item.List_Price,
            _ => null
        };

        private static void Assign(Item item, string target, decimal value)
        {
            switch (target)
            {
                case "Unit Price":
                    item.Unit_Price = value;
                    break;

                case "Unit Cost":
                    item.Unit_Cost = value;
                    break;

                case "List Price":
                    item.List_Price = value;
                    break;
            }
        }
    }
}
