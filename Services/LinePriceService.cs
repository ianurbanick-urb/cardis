using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>What the line should be priced at, and where that came from.</summary>
    public class LinePriceResult
    {
        public decimal? Price { get; set; }

        /// <summary>The rule that produced it, for the card to show. Null when the item card was used directly.</summary>
        public string? Source { get; set; }

        public string? Warning { get; set; }
    }

    public interface ILinePriceService
    {
        /// <summary>
        /// The price for one item on one document. <paramref name="target"/> is the field
        /// being priced: "Unit Price" on a sales line, "Unit Cost" on a purchase one.
        /// </summary>
        Task<LinePriceResult> ForLineAsync(
            string? itemNo,
            string? salesPriceGroup,
            string? purchOrderType,
            DateOnly? documentDate,
            string target);
    }

    /// <summary>
    /// (B) The price a document line gets.
    ///
    /// A rule in Item_Sales_Price_Calc says which price to start from and what to do to
    /// it for this customer, this order type and this group of parts. Any of those three
    /// may be left empty on the rule, meaning "all of them", so a house rule and an
    /// exception for one customer sit side by side and the more specific one wins.
    ///
    /// With no rule at all the item card's own price is used, which is what a dealer
    /// without any price agreements should get.
    /// </summary>
    public class LinePriceService : ILinePriceService
    {
        private readonly CardisDbContext _context;

        public LinePriceService(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<LinePriceResult> ForLineAsync(
            string? itemNo,
            string? salesPriceGroup,
            string? purchOrderType,
            DateOnly? documentDate,
            string target)
        {
            var result = new LinePriceResult();

            if (string.IsNullOrWhiteSpace(itemNo))
            {
                return result;
            }

            var code = itemNo.Trim();
            var date = documentDate ?? DateOnly.FromDateTime(DateTime.Today);

            var item = await _context.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code);

            if (item == null)
            {
                return result;
            }

            // Without a rule - and that is the ordinary case until someone writes one - the
            // card's own price is the price.
            var fallback = target == "Unit Cost" ? item.Unit_Cost : item.Unit_Price;

            if (string.IsNullOrWhiteSpace(item.Make_Code))
            {
                result.Price = fallback;

                return result;
            }

            var group = salesPriceGroup ?? "";
            var orderType = purchOrderType ?? "";
            var itemGroup = item.Item_Group ?? "";

            var rules = await _context.ItemSalesPriceCalcs
                .AsNoTracking()
                .Where(r => r.Make_Code == item.Make_Code
                            && r.Price_Selection == target
                            && r.Valid_From_Date <= date
                            && (r.Valid_To_Date == null || r.Valid_To_Date >= date)
                            && (r.Item_Sales_Price_Group == group || r.Item_Sales_Price_Group == "")
                            && (r.Purch_Order_Type == orderType || r.Purch_Order_Type == "")
                            && (r.Item_Group == itemGroup || r.Item_Group == ""))
                .ToListAsync();

            if (rules.Count == 0)
            {
                result.Price = fallback;

                return result;
            }

            // Each rule starts from its own base, and its band is measured against that
            // base - so a rule reading the list price and one reading the cost are each
            // compared with the figure they actually work on.
            var averageCost = new Lazy<Task<decimal?>>(() => AverageCostAsync(code));
            var candidates = new List<(ItemSalesPriceCalc Rule, decimal Base)>();

            foreach (var rule in rules)
            {
                var basePrice = await BasePriceAsync(rule, item, date, averageCost);

                if (basePrice != null && rule.From_Sales_Price <= basePrice.Value)
                {
                    candidates.Add((rule, basePrice.Value));
                }
            }

            if (candidates.Count == 0)
            {
                result.Price = fallback;
                result.Warning = $"Pro zboží '{code}' se nenašlo platné cenové pravidlo - "
                    + "použita cena z karty zboží.";

                return result;
            }

            // How many of the three selectors the rule names outright decides it: a rule
            // written for this customer's group beats one written for everybody, however
            // new the other one is.
            var winner = candidates
                .OrderByDescending(c => Specificity(c.Rule, group, orderType, itemGroup))
                .ThenByDescending(c => c.Rule.Valid_From_Date)
                .ThenByDescending(c => c.Rule.From_Sales_Price)
                .First();

            var price = winner.Base
                * (1m + winner.Rule.Surcharge_Percent / 100m)
                * (1m - winner.Rule.Discount_Percent / 100m);

            result.Price = Math.Round(price, 2, MidpointRounding.AwayFromZero);
            result.Source = Describe(winner.Rule);

            return result;
        }

        private static int Specificity(
            ItemSalesPriceCalc rule, string group, string orderType, string itemGroup)
        {
            var score = 0;

            if (rule.Item_Sales_Price_Group == group && group != "") score++;
            if (rule.Purch_Order_Type == orderType && orderType != "") score++;
            if (rule.Item_Group == itemGroup && itemGroup != "") score++;

            return score;
        }

        /// <summary>The figure the rule's percentages are applied to.</summary>
        private async Task<decimal?> BasePriceAsync(
            ItemSalesPriceCalc rule, Item item, DateOnly date, Lazy<Task<decimal?>> averageCost)
        {
            // A rule naming a catalogue category skips the item card entirely and prices
            // off the manufacturer's list, which is how a discount off list is written.
            if (!string.IsNullOrWhiteSpace(rule.Item_Price_Category))
            {
                return await CatalogPriceAsync(item, rule.Item_Price_Category, date);
            }

            return rule.Item_Price_Base switch
            {
                "Sales Price" => item.Unit_Price,
                "List Price" => item.List_Price,
                "Unit Cost (avg.)" => await averageCost.Value ?? item.Unit_Cost,
                _ => item.Unit_Cost
            };
        }

        private async Task<decimal?> CatalogPriceAsync(Item item, string category, DateOnly date)
        {
            if (string.IsNullOrWhiteSpace(item.Make_Code))
            {
                return null;
            }

            var row = await _context.ItemMasterPrices
                .AsNoTracking()
                .Where(p => p.Make_Code == item.Make_Code
                            && p.Item_No == item.Code
                            && p.Item_Price_Category == category
                            && p.Valid_From_Date <= date
                            && (p.Valid_To_Date == null || p.Valid_To_Date >= date))
                .OrderByDescending(p => p.Valid_From_Date)
                .FirstOrDefaultAsync();

            if (row == null)
            {
                return null;
            }

            return row.Qty_per_Price_Indication == 0m
                ? row.Price
                : row.Price / row.Qty_per_Price_Indication;
        }

        /// <summary>
        /// What the stock still on hand actually cost, weighted by how much of each layer
        /// is left. Null when nothing is open, and then the card's cost is used.
        /// </summary>
        private async Task<decimal?> AverageCostAsync(string itemNo)
        {
            var layers = await _context.ItemLedgerEntries
                .AsNoTracking()
                .Where(e => e.Item_No == itemNo && e.Is_Open && e.Remaining_Quantity > 0m)
                .Select(e => new { e.Remaining_Quantity, e.Unit_Cost })
                .ToListAsync();

            var quantity = layers.Sum(l => l.Remaining_Quantity);

            if (quantity <= 0m)
            {
                return null;
            }

            var value = layers.Sum(l => l.Remaining_Quantity * l.Unit_Cost);

            return Math.Round(value / quantity, 2, MidpointRounding.AwayFromZero);
        }

        private static string Describe(ItemSalesPriceCalc rule)
        {
            var who = string.IsNullOrWhiteSpace(rule.Item_Sales_Price_Group)
                ? "všichni"
                : rule.Item_Sales_Price_Group;

            return $"{who} / {rule.Item_Price_Base}";
        }
    }
}
