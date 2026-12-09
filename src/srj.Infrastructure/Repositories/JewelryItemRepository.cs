using Microsoft.EntityFrameworkCore;
using srj.Application.Dtos.Commons;
using srj.Application.Dtos.Request.Jewelery;
using srj.Application.Dtos.Response.Silver;
using srj.Application.Interface.Repository;
using srj.Application.Messaging;
using srj.Domain.Enums;
using srj.Domain.Models;
using srj.Infrastructure.DbContext;
using System.Text.Json;

namespace srj.Infrastructure.Repositories;

public class JewelryItemRepository : IJewelryItemRepository
{
    private readonly JewelryDbContext _context;

    public JewelryItemRepository(JewelryDbContext context)
    {
        _context = context;
    }

    public async Task<JewelryItem?> GetByIdAsync(Guid id)
    {
        return await _context.JewelryItems.FindAsync(id);
    }

    public async Task<JewelryItem?> GetBySkuAsync(string sku)
    {
        return await _context
            .JewelryItems.Include(x => x.Category)
            .FirstOrDefaultAsync(x => x.Sku == sku);
    }

    public async Task<List<JewelryItem>> GetAllAsync(Metal? metal = null, string? category = null)
    {
        var query = _context.JewelryItems.AsNoTracking().Include(x => x.Category).AsQueryable();

        if (metal.HasValue)
            query = query.Where(x => x.Category.Metal == metal.Value);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var categorySearch = category.ToLower();

            query = query.Where(x => x.Category.Name.ToLower().Contains(categorySearch));
        }

        return await query.OrderByDescending(x => x.CreatedAt).ToListAsync();
    }

    public async Task<JewelryItem> CreateAsync(JewelryItem item)
    {
        if (item.Id == Guid.Empty)
            item.Id = Guid.NewGuid();

        item.CreatedAt = DateTime.UtcNow;

        _context.JewelryItems.Add(item);

        await _context.SaveChangesAsync();

        return item;
    }

    public async Task UpdateAsync(JewelryItem item)
    {
        _context.JewelryItems.Update(item);

        await _context.SaveChangesAsync();
    }


    public async Task DeleteBySkuAsync(string sku)
    {
        var item = await _context.JewelryItems
            .FirstOrDefaultAsync(x => x.Sku == sku);

        if (item == null)
        {
            throw new KeyNotFoundException(
                $"Jewelry item with SKU '{sku}' was not found.");
        }

        var barcodeFilePath = item.BarcodeFilePath;

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            var printJobs = await _context.PrintJobs
                .Where(x => x.JewelryItemId == item.Id)
                .ToListAsync();

            _context.PrintJobs.RemoveRange(printJobs);

            _context.JewelryItems.Remove(item);

            // Queue Azure barcode cleanup if a barcode exists.
            if (!string.IsNullOrWhiteSpace(barcodeFilePath))
            {
                _context.OutboxMessages.Add(new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    Type = nameof(BarcodeDeleteRequested),
                    Payload = JsonSerializer.Serialize(
                        new BarcodeDeleteRequested
                        {
                            BlobPath = barcodeFilePath
                        }),
                    CreatedAt = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }


    public async Task<bool> HasItemsByCategoryIdAsync(long categoryId)
    {
        return await _context.JewelryItems.AnyAsync(x => x.CategoryId == categoryId);
    }

    public async Task<PagedResponse<JewelryListResponse>> SearchAsync(JewelrySearchRequest request)
    {
        var query = _context.JewelryItems.AsNoTracking().Include(x => x.Category).AsQueryable();

        // SKU
        if (!string.IsNullOrWhiteSpace(request.Sku))
        {
            var skuSearch = request.Sku.ToLower();

            query = query.Where(x => x.Sku.ToLower().Contains(skuSearch));
        }

        // Category
        if (request.CategoryId.HasValue)
            query = query.Where(x => x.CategoryId == request.CategoryId.Value);

        // Metal
        if (request.Metal.HasValue)
            query = query.Where(x => x.Category.Metal == request.Metal.Value);

        // Has Stones
        if (request.HasStones.HasValue)
            query = query.Where(x => x.HasStones == request.HasStones.Value);

        // Purity
        if (request.Purity.HasValue)
            switch (request.PurityComparison)
            {
                case ComparisonType.GreaterThan:
                    query = query.Where(x => x.PurityInPercentage > request.Purity.Value);
                    break;

                case ComparisonType.LessThan:
                    query = query.Where(x => x.PurityInPercentage < request.Purity.Value);
                    break;

                default:
                    query = query.Where(x => x.PurityInPercentage == request.Purity.Value);
                    break;
            }

        // Weight
        if (request.Weight.HasValue)
            switch (request.WeightComparison)
            {
                case ComparisonType.GreaterThan:
                    query = query.Where(x => x.WeightInGrams > request.Weight.Value);
                    break;

                case ComparisonType.LessThan:
                    query = query.Where(x => x.WeightInGrams < request.Weight.Value);
                    break;

                default:
                    query = query.Where(x => x.WeightInGrams == request.Weight.Value);
                    break;
            }

        if (request.IsSold.HasValue)
            query = query.Where(x => x.IsSold == request.IsSold.Value);

        if (!string.IsNullOrWhiteSpace(request.WorkerName))
            query = query.Where(x =>
                x.WorkerName != null
                && x.WorkerName.ToLower().Contains(request.WorkerName.ToLower())
            );

        if (request.DateOfSale.HasValue)
        {
            var startUtc = ConvertIndiaDateToUtc(
                request.DateOfSale.Value);

            var endUtc = ConvertIndiaDateToUtc(
                request.DateOfSale.Value.AddDays(1));

            query = query.Where(x =>
                x.DateOfSale.HasValue &&
                x.DateOfSale.Value >= startUtc &&
                x.DateOfSale.Value < endUtc);
        }

        var totalRecords = await query.CountAsync();

        var totalWeightInGrams = await query.SumAsync(x => x.WeightInGrams);

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new JewelryListResponse
            {
                Id = x.Id,
                Sku = x.Sku,
                CategoryId = x.CategoryId,
                CategoryName = x.Category.Name,
                Metal = x.Category.Metal,
                WeightInGrams = x.WeightInGrams,
                Purity = x.PurityInPercentage,
                HasStones = x.HasStones,
                StoneWeight = x.StoneWeight,
                StonePrice = x.StonePrice,
                HallMarkCharge = x.HallMarkCharge,
                MakingChargeType = x.MakingChargeType,
                MakingChargePercentage = x.MakingChargePercentage,
                MakingChargeWeight = x.MakingChargeWeight,
                CreatedAt = x.CreatedAt,
                IsSold = x.IsSold,
                WorkerName = x.WorkerName,
                DateOfSale = x.DateOfSale,
            })
            .ToListAsync();

        return new PagedResponse<JewelryListResponse>
        {
            Items = items,
            PageNumber = request.PageNumber,
            PageSize = request.PageSize,
            TotalCount = totalRecords,
            TotalWeightInGrams = totalWeightInGrams,
        };
    }

    public async Task<JewelryItem> CreateWithPrintJobAsync(JewelryItem item)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            if (item.Id == Guid.Empty)
                item.Id = Guid.NewGuid();

            item.CreatedAt = DateTime.UtcNow;

            // Barcode will be generated by PrintAgent.
            item.BarcodeFilePath = null;

            _context.JewelryItems.Add(item);

            var printJob = CreatePrintJob(item);
            _context.PrintJobs.Add(printJob);

            var outboxMessage = CreateOutboxMessage(printJob);
            _context.OutboxMessages.Add(outboxMessage);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return item;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task UpdateWithPrintJobAsync(JewelryItem item)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            // Save the changed jewellery item.
            _context.JewelryItems.Update(item);

            // Create a new print job for the updated weight.
            var printJob = CreatePrintJob(item);

            _context.PrintJobs.Add(printJob);

            // Queue the print request through the transactional outbox.
            var outboxMessage = CreateOutboxMessage(printJob);

            _context.OutboxMessages.Add(outboxMessage);

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<Guid> CreateReprintJobAsync(JewelryItem item)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            // Create a completely new PrintJob for the existing jewellery item.
            var printJob = CreatePrintJob(item);

            _context.PrintJobs.Add(printJob);

            // Queue the print request through the transactional outbox.
            var outboxMessage = CreateOutboxMessage(printJob);

            _context.OutboxMessages.Add(outboxMessage);

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return printJob.Id;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private static PrintJob CreatePrintJob(JewelryItem item)
    {
        return new PrintJob
        {
            Id = Guid.NewGuid(),
            JewelryItemId = item.Id,
            Sku = item.Sku,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
        };
    }

    private static OutboxMessage CreateOutboxMessage(PrintJob printJob)
    {
        return new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = "PrintJobRequested",
            Payload = JsonSerializer.Serialize(new { PrintJobId = printJob.Id }),
            CreatedAt = DateTime.UtcNow,
        };
    }

    private static readonly TimeZoneInfo IndiaTimeZone =
    TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows()
            ? "India Standard Time"
            : "Asia/Kolkata");

    private static DateTime ConvertIndiaDateToUtc(DateTime date)
    {
        var indiaDateTime = DateTime.SpecifyKind(
            date.Date,
            DateTimeKind.Unspecified);

        return TimeZoneInfo.ConvertTimeToUtc(
            indiaDateTime,
            IndiaTimeZone);
    }
}