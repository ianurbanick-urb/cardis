namespace CARDIS.Models
{
    /// <summary>
    /// What a document line can be, and what a new, empty line starts as.
    ///
    /// The default is decided on the server and the card only shows it, so a line added
    /// without JavaScript - a direct post, an import - starts as the same type as one added
    /// from the card.
    ///
    /// A vehicle document carries no mark of its own: the vehicle entries create ordinary
    /// documents (VehiclePurchaseController a purchase order, VehicleSalesController a sales
    /// invoice) and hand them to the same card every other document uses. What they do leave
    /// behind is the line they write - <see cref="Model"/> on the purchase order, the vehicle
    /// itself on the sales invoice - so the lines are what says a document is about vehicles,
    /// and that is what <see cref="DefaultFor"/> reads.
    /// </summary>
    public static class DocumentLineTypes
    {
        public const string Item = "Item";
        public const string Model = "Model";
        public const string Vehicle = "Vehicle";
        public const string Account = "Account";
        public const string Labor = "Labor";
        public const string Comment = "Comment";

        /// <summary>
        /// The type a new line starts as: <see cref="Model"/> on a document whose lines are
        /// vehicle models, <see cref="Item"/> on every other one - goods are what a parts
        /// document is made of.
        /// </summary>
        /// <param name="lineTypes">The types of the lines the document already has.</param>
        /// <param name="offeredTypes">
        /// The types this card's new-line row offers. A card that does not offer Model - the
        /// sales and service cards, whose vehicle line is <see cref="Vehicle"/> and which have
        /// no Model at all - keeps <see cref="Item"/> rather than defaulting to a type the
        /// line cannot be.
        /// </param>
        public static string DefaultFor(IEnumerable<string?> lineTypes, IEnumerable<string> offeredTypes)
        {
            var offersModel = offeredTypes.Any(t => string.Equals(t, Model, StringComparison.OrdinalIgnoreCase));

            if (offersModel && lineTypes.Any(t => string.Equals(t, Model, StringComparison.OrdinalIgnoreCase)))
            {
                return Model;
            }

            return Item;
        }

        public static bool IsItem(string? type) =>
            string.Equals(type, Item, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// What a new, empty line starts with in the quantity box: one of the thing, for
        /// goods. Nobody adds a parts line meaning "none of these", so making the user type
        /// the 1 every time is the card asking a question it already knows the answer to.
        ///
        /// Decided here rather than in the card for the same reason as the type: a line
        /// posted straight at the action, with no JavaScript, comes out the same.
        /// </summary>
        /// <returns>The quantity to start with, or null to leave the box alone - an
        /// account, a model or a vehicle has no sensible count to assume.</returns>
        public static decimal? DefaultQuantityFor(string? type) => IsItem(type) ? 1m : null;

        /// <summary>
        /// A goods line that names no goods. The card will not add one - the lookup refuses
        /// an empty number - but a converted or imported document can carry it, and posting
        /// used to meet it much further down, as a missing product group or a part that
        /// "was not found": true, and about the wrong thing. Said plainly and up front, the
        /// line is named and nothing is posted.
        /// </summary>
        public static string? MissingItemOn(string? type, string? no, int lineNo) =>
            IsItem(type) && string.IsNullOrWhiteSpace(no)
                ? $"Řádek {lineNo}: Chybí zboží."
                : null;
    }
}
