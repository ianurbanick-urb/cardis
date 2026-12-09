using CARDIS.Data;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// Hands out document numbers. Which series a document draws from depends on where it is
    /// made: the branch and the location of its header decide, through No_Series_Setup.
    /// </summary>
    public class NumberSeriesService
    {
        private readonly CardisDbContext _context;

        public NumberSeriesService(CardisDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// The next number for this register at this branch and location, or null with the
        /// reason when the setup has nothing to say about the combination.
        /// </summary>
        public async Task<(string? Number, string? Error)> GetNextNoAsync(
            string registerCode, string? branchId, string? locationCode)
        {
            if (string.IsNullOrWhiteSpace(branchId) || string.IsNullOrWhiteSpace(locationCode))
            {
                return (null, "Doklad nejde založit bez pobočky a lokace uživatele.");
            }

            var assignment = await _context.BranchNoSeriesSetups
                .FirstOrDefaultAsync(x => x.Branch_ID == branchId
                    && x.Location_Code == locationCode
                    && x.Register_Code == registerCode);

            if (string.IsNullOrWhiteSpace(assignment?.No_Series_Code))
            {
                return (null,
                    $"Pro pobočku {branchId} a lokaci {locationCode} není nastavená číselná řada " +
                    $"pro {registerCode}. Doplňte ji v Setup → Přiřazení číselných řad.");
            }

            var line = await _context.NumberSeriesLines
                .FirstOrDefaultAsync(x => x.SeriesCode == assignment.No_Series_Code);

            if (line == null)
            {
                return (null, $"Číselná řada {assignment.No_Series_Code} nemá žádný řádek.");
            }

            var lastNo = line.LastNoUsed ?? line.StartingNo;

            // The counter is the trailing run of digits, not the first one: a series whose
            // name carries a location (SH-SKLAD1-000, SI-SKLAD2-000) has digits in the middle
            // too, and splitting at the first of them would try to parse "1-000".
            var splitAt = lastNo.Length;

            while (splitAt > 0 && char.IsDigit(lastNo[splitAt - 1]))
            {
                splitAt--;
            }

            var prefix = lastNo.Substring(0, splitAt);

            var numericPart = lastNo.Substring(splitAt);

            if (numericPart.Length == 0)
            {
                return (null,
                    $"Číselná řada {assignment.No_Series_Code} má poslední číslo '{lastNo}' bez číselné části, " +
                    "další číslo z něj nejde odvodit.");
            }

            var nextNumber = int.Parse(numericPart) + line.IncrementByNo;

            var nextNo = prefix + nextNumber.ToString().PadLeft(numericPart.Length, '0');

            line.LastNoUsed = nextNo;
            line.LastDateUsed = DateOnly.FromDateTime(DateTime.Today);

            await _context.SaveChangesAsync();

            return (nextNo, null);
        }
    }
}
