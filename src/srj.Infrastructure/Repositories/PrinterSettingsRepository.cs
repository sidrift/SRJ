using Microsoft.EntityFrameworkCore;
using srj.Application.Interface.Repository;
using srj.Domain.Models;
using srj.Infrastructure.DbContext;

namespace srj.Infrastructure.Repository;

public class PrinterSettingsRepository : IPrinterSettingsRepository
{
    private readonly JewelryDbContext _dbContext;

    public PrinterSettingsRepository(JewelryDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PrinterSettings?> GetAsync()
    {
        return await _dbContext.PrinterSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1);
    }

    public async Task<PrinterSettings?> UpdateAsync(bool isEnabled)
    {
        var settings = await _dbContext.PrinterSettings
            .FirstOrDefaultAsync(x => x.Id == 1);

        if (settings == null)
            return null;

        settings.IsEnabled = isEnabled;
        settings.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();

        return settings;
    }
}