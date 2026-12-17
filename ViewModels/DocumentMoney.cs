using System.Globalization;

namespace CARDIS.ViewModels
{
    /// <summary>
    /// How a document card writes money and quantities.
    ///
    /// Program.cs pins the whole application to the invariant culture, so a number left to
    /// itself comes out as 33024.00 - right for a database and wrong for a Czech invoice.
    /// Every amount a card shows goes through here instead, and the server sends the
    /// finished string to the browser, so a total redrawn after a line changed is spelled
    /// exactly like the one that was rendered with the page.
    ///
    /// Not used for the value of an &lt;input type="number"&gt;: that control only accepts
    /// the invariant form, and a grouped, comma-decimal string in one is simply ignored.
    /// </summary>
    public static class DocumentMoney
    {
        /// <summary>Thousands separated by a non-breaking space, decimals by a comma.</summary>
        private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

        /// <summary>"33 024,00" - two decimals, grouped.</summary>
        public static string Amount(decimal? value) =>
            (value ?? 0m).ToString("#,##0.00", Czech);

        /// <summary>"33 024,00 Kč" - the same, with what the document is priced in.</summary>
        public static string WithCurrency(decimal? value, string? currencyCode) =>
            Amount(value) + "\u00a0" + Symbol(currencyCode);

        /// <summary>
        /// CARDIS has no currency table - the code is typed on the header - so CZK and a
        /// blank both mean crowns, and anything else is shown as whatever was written.
        /// </summary>
        public static string Symbol(string? currencyCode)
        {
            var code = currencyCode?.Trim();

            return string.IsNullOrEmpty(code) || code.Equals("CZK", StringComparison.OrdinalIgnoreCase)
                ? "Kč"
                : code;
        }

        /// <summary>
        /// A quantity or a percentage: grouped, with no more decimals than it needs, so 3
        /// stays 3 and 2.5 stays 2,5. An empty value stays empty - a blank cell says "not
        /// filled in", which a nought would not.
        /// </summary>
        public static string Quantity(decimal? value) =>
            value?.ToString("#,##0.####", Czech) ?? "";

        /// <summary>A price in the table: grouped, two decimals, blank when there is none.</summary>
        public static string Price(decimal? value) =>
            value?.ToString("#,##0.00", Czech) ?? "";
    }
}
