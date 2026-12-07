using Microsoft.EntityFrameworkCore;
using srj.Application.Interface.Services;
using srj.Infrastructure.DbContext;
using srj.PrintAgent.Interface;

namespace srj.PrintAgent.Service;

public sealed class PrintJobProcessor
{
    private readonly JewelryDbContext _db;
    private readonly IRawPrinterService _printerService;
    private readonly IBarcodeService _barcodeService;
    private readonly IFileStorageService _fileStorage;
    private readonly ILogger<PrintJobProcessor> _logger;

    public PrintJobProcessor(
        JewelryDbContext db,
        IRawPrinterService printerService,
        IBarcodeService barcodeService,
        IFileStorageService fileStorage,
        ILogger<PrintJobProcessor> logger
    )
    {
        _db = db;
        _printerService = printerService;
        _barcodeService = barcodeService;
        _fileStorage = fileStorage;
        _logger = logger;
    }

    public async Task ProcessAsync(Guid printJobId, CancellationToken cancellationToken)
    {
        var job = await _db.PrintJobs.FirstOrDefaultAsync(
            x => x.Id == printJobId,
            cancellationToken
        );

        if (job is null)
        {
            _logger.LogWarning("Print job {PrintJobId} was not found.", printJobId);

            return;
        }

        // Prevent duplicate physical printing of completed jobs.
        if (job.Status == "Completed")
        {
            _logger.LogInformation("Print job {PrintJobId} is already completed.", printJobId);

            return;
        }

        try
        {
            var item = await _db.JewelryItems.FirstOrDefaultAsync(
                x => x.Id == job.JewelryItemId,
                cancellationToken
            );

            if (item is null)
                throw new InvalidOperationException(
                    $"Jewellery item {job.JewelryItemId} was not found."
                );

            job.Status = "Processing";
            job.StartedAt ??= DateTime.UtcNow;
            job.ErrorMessage = null;

            await _db.SaveChangesAsync(cancellationToken);

            // Generate and upload barcode if it does not exist.
            if (string.IsNullOrWhiteSpace(item.BarcodeFilePath))
            {
                _logger.LogInformation("Generating barcode for SKU {Sku}.", item.Sku);

                item.BarcodeFilePath = await _barcodeService.GenerateBarcodeAsync(
                    item.Sku,
                    item.WeightInGrams
                );

                await _db.SaveChangesAsync(cancellationToken);

                _logger.LogInformation(
                    "Barcode generated and uploaded for SKU {Sku}: {BarcodePath}",
                    item.Sku,
                    item.BarcodeFilePath
                );
            }

            // Download barcode image from Azure Blob Storage.
            var imageBytes = await _fileStorage.DownloadAsync(item.BarcodeFilePath);

            // If the stored blob does not exist, regenerate and upload it.
            if (imageBytes is null || imageBytes.Length == 0)
            {
                _logger.LogWarning(
                    "Barcode not found in Azure for SKU {Sku}. Regenerating.",
                    item.Sku
                );

                item.BarcodeFilePath = await _barcodeService.GenerateBarcodeAsync(
                    item.Sku,
                    item.WeightInGrams
                );

                await _db.SaveChangesAsync(cancellationToken);

                imageBytes = await _fileStorage.DownloadAsync(item.BarcodeFilePath);

                if (imageBytes is null || imageBytes.Length == 0)
                    throw new InvalidOperationException(
                        $"Unable to retrieve barcode image from Azure for SKU {item.Sku}."
                    );
            }

            // Send barcode to the configured printer.
            await _printerService.PrintAsync(imageBytes, cancellationToken);

            job.Status = "Completed";
            job.CompletedAt = DateTime.UtcNow;
            job.PrintedAt = DateTime.UtcNow;
            job.ErrorMessage = null;

            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Successfully printed SKU {Sku}. Barcode: {BarcodePath}",
                item.Sku,
                item.BarcodeFilePath
            );
        }
        catch (Exception ex)
        {
            job.Status = "Failed";
            job.RetryCount++;
            job.ErrorMessage = ex.Message;

            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogError(ex, "Printing failed for SKU {Sku}.", job.Sku);

            throw;
        }
    }
}