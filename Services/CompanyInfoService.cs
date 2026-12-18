using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// The one place a printed document reads the company's own details from - name, address,
    /// tax numbers, contact. A shipment print is the first caller; an invoice or order print is
    /// meant to ask the same service rather than read Company_Information itself, so the
    /// header reads the same way everywhere and a field added once is available everywhere.
    /// </summary>
    public interface ICompanyInfoService
    {
        /// <summary>
        /// The company record. Never null - the migration seeds the one row a singleton table
        /// is supposed to have, and this falls back to an empty one if it were ever missing,
        /// the same way a blank header beats a page that cannot render at all.
        /// </summary>
        Task<CompanyInformation> GetAsync();

        /// <summary>
        /// The address as a printed document shows it: each non-blank part on its own line,
        /// a blank one simply skipped rather than printed as an empty row. Shared so a shipment,
        /// an invoice and a customer's own address box all break a line the same way.
        /// </summary>
        IReadOnlyList<string> AddressLines(CompanyInformation company);

        /// <summary>
        /// The whole left-hand header a printed document shows, worked out once so a
        /// shipment, an invoice or an order print all ask one question instead of each
        /// re-reading Company_Information and re-deriving the address lines its own way.
        /// </summary>
        Task<CompanyPrintInfo> GetForPrintAsync();
    }

    /// <summary>
    /// What a printed document's own header needs - nothing it does not. Bank details are
    /// kept apart from the rest (<see cref="BankName"/> and friends) because not every
    /// document prints them: a shipment is not a payment document and never shows them,
    /// while an invoice is expected to.
    /// </summary>
    public sealed class CompanyPrintInfo
    {
        public string? Name { get; set; }
        public string? Name2 { get; set; }
        public IReadOnlyList<string> AddressLines { get; set; } = Array.Empty<string>();
        public string? RegistrationNo { get; set; }
        public string? VatRegistrationNo { get; set; }
        public string? PhoneNo { get; set; }
        public string? Email { get; set; }
        public string? HomePage { get; set; }
        public string? BankName { get; set; }
        public string? BankAccountNo { get; set; }
        public string? SwiftCode { get; set; }
        public string? RegistryNote { get; set; }
        public string? LogoPath { get; set; }
    }

    public class CompanyInfoService : ICompanyInfoService
    {
        private readonly CardisDbContext _context;

        public CompanyInfoService(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<CompanyInformation> GetAsync() =>
            await _context.CompanyInformations.AsNoTracking().FirstOrDefaultAsync()
            ?? new CompanyInformation();

        public IReadOnlyList<string> AddressLines(CompanyInformation company)
        {
            var cityLine = string.Join(" ", new[] { company.Post_Code, company.City }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

            return new[] { company.Address, company.Address_2, cityLine, company.Country_Code }
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => line!)
                .ToList();
        }

        public async Task<CompanyPrintInfo> GetForPrintAsync()
        {
            var company = await GetAsync();

            return new CompanyPrintInfo
            {
                Name = company.Name,
                Name2 = company.Name_2,
                AddressLines = AddressLines(company),
                RegistrationNo = company.Registration_No,
                VatRegistrationNo = company.VAT_Registration_No,
                PhoneNo = company.Phone_No,
                Email = company.Email,
                HomePage = company.Home_Page,
                BankName = company.Bank_Name,
                BankAccountNo = company.Bank_Account_No,
                SwiftCode = company.Swift_Code,
                RegistryNote = company.Registry_Note,
                LogoPath = company.Logo_Path
            };
        }
    }
}
