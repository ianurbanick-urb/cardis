namespace CARDIS.Models
{
    /// <summary>
    /// What an item is, and what a newly created one is when nobody says otherwise.
    ///
    /// Only <see cref="Inventory"/> items move through stock: the receipt and shipment
    /// services post lines whose item is Inventory and skip the rest, so an item created
    /// with no type at all cannot be received, sold or counted. It is not a kind of item -
    /// it is an item nobody finished.
    ///
    /// The default is therefore applied wherever an item is written rather than trusted to
    /// come from somewhere: the field catalogue carries a default for all makes, the column
    /// carries one for whatever writes past the application, and <see cref="OrDefault"/>
    /// catches what is left - a catalogue row somebody blanked, a direct post with the
    /// field cleared.
    /// </summary>
    public static class ItemTypes
    {
        /// <summary>Goods that are stocked: received, shipped, valued, counted.</summary>
        public const string Inventory = "Inventory";

        /// <summary>Work and other intangibles, which never touch a stock layer.</summary>
        public const string Service = "Service";

        /// <summary>
        /// The given type, or <see cref="Inventory"/> when there is none. An empty type is
        /// read as goods rather than preserved, because that is what a part created from a
        /// manufacturer's catalogue is, and an item that cannot be received is of no use to
        /// anybody. Someone who means Service says so.
        /// </summary>
        public static string OrDefault(string? type) =>
            string.IsNullOrWhiteSpace(type) ? Inventory : type.Trim();

        public static bool IsInventory(string? type) =>
            string.Equals(OrDefault(type), Inventory, StringComparison.OrdinalIgnoreCase);
    }
}
