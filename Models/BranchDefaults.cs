namespace CARDIS.Models
{
    /// <summary>
    /// The branch the application is running for. Hard-coded for now - the same approach the
    /// No. Series registers use (constants in code, the assignment in the DB); it moves into
    /// setup once branches become a real entity.
    /// </summary>
    public static class BranchDefaults
    {
        public const string Code = "PRAHA";
        public const string Name = "Praha";

        /// <summary>Location (warehouse) stock is counted at on the home page and part search.</summary>
        public const string LocationCode = "SKLAD1";
    }
}
