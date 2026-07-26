using CARDIS.Data;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public class NumberSeriesService
    {
        private readonly CardisDbContext _context;

        public NumberSeriesService(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<string> GetNextCustomerNoAsync()
        {
            var setup = await _context.CustomerSetups.FirstAsync();

            var line = await _context.NumberSeriesLines
                .FirstAsync(x => x.SeriesCode == setup.CustomerNos);

            var lastNo = line.LastNoUsed ?? line.StartingNo;

            var prefix = new string(lastNo.TakeWhile(c => !char.IsDigit(c)).ToArray());

            var numericPart = lastNo.Substring(prefix.Length);

            var nextNumber = int.Parse(numericPart) + line.IncrementByNo;

            var nextNo = prefix + nextNumber.ToString().PadLeft(numericPart.Length, '0');

            line.LastNoUsed = nextNo;
            line.LastDateUsed = DateOnly.FromDateTime(DateTime.Today);

            await _context.SaveChangesAsync();

            return nextNo;
        }
    }
}