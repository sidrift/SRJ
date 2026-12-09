using Microsoft.EntityFrameworkCore;
using srj.Application.Interface.Services;
using srj.Infrastructure.DbContext;
using srj.PrintAgent.Interface;

namespace srj.PrintAgent.Service;

public sealed class PrintJobProcessor
{
    private const int MaxRetries = 3;
    private static readonly TimeSpan ProcessingTimeout = TimeSpan.FromMinutes(5);
    private readonly JewelryDbContext _db;
    private readonly IRawPrinterService _printerService;
    private readonly IBarcodeService _barcodeService;
    private readonly IFileStorageService _fileStorage;
    private readonly ILogger<PrintJobProcessor> _logger;

    private readonly IPrinterStatusService _printerStatusService;

    public PrintJobProcessor(
        JewelryDbContext db,
        IRawPrinterService printerService,
        IBarcodeService barcodeService,
        IFileStorageService fileStorage,
        ILogger<PrintJobProcessor> logger,
        IPrinterStatusService printerStatusService)
    {
        _db = db;
        _printerService = printerService;
        _barcodeService = barcodeService;
        _fileStorage = fileStorage;
        _logger = logger;
        _printerStatusService = printerStatusService;
    }

    public async Task ProcessAsync(
        Guid printJobId,
        CancellationToken cancellationToken)
    {

        // Check printer availability BEFORE claiming the job.
        var printerStatus = await _printerStatusService.CheckAsync(
            cancellationToken);

        if (!printerStatus.IsReady)
        {
            _logger.LogWarning(
                "Printer is unavailable. Print job {PrintJobId} remains Pending. Status: {Status}. Details: {Details}",
                printJobId,
                printerStatus.Status,
                printerStatus.Details);

            return;
        }

        var now = DateTime.UtcNow;
        var staleBefore = now - ProcessingTimeout;

        // Atomically claim the job. Only one caller can succeed.
        var claimed = await _db.PrintJobs
            .Where(x =>
                x.Id == printJobId &&
                (
                    x.Status == "Pending" ||

                    (x.Status == "Failed" &&
                     x.RetryCount < MaxRetries &&
                     (x.NextAttemptAt == null ||
                      x.NextAttemptAt <= now)) ||

                   (x.Status == "Processing" &&
 x.RetryCount < MaxRetries &&
 x.StartedAt != null &&
 x.StartedAt <= staleBefore)
                ))
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.Status, "Processing")
                .SetProperty(x => x.StartedAt, now)
                .SetProperty(x => x.NextAttemptAt, (DateTime?)null)
                .SetProperty(x => x.ErrorMessage, (string?)null)
                .SetProperty(
                    x => x.RetryCount,
                    x => x.Status == "Pending"
                        ? x.RetryCount
                        : x.RetryCount + 1
                ),
                cancellationToken);

        if (claimed == 0)
        {
            _logger.LogInformation(
                "Print job {PrintJobId} was not eligible for processing or was already claimed.",
                printJobId);

            return;
        }

        var job = await _db.PrintJobs.FirstOrDefaultAsync(
            x => x.Id == printJobId,
            cancellationToken);

        if (job is null)
            return;

        try
        {
            var item = await _db.JewelryItems.FirstOrDefaultAsync(
                x => x.Id == job.JewelryItemId,
                cancellationToken);

            if (item is null)
            {
                throw new InvalidOperationException(
                    $"Jewellery item {job.JewelryItemId} was not found.");
            }

            // Generate and upload barcode if it does not exist.
            if (string.IsNullOrWhiteSpace(item.BarcodeFilePath))
            {
                _logger.LogInformation(
                    "Generating barcode for SKU {Sku}.",
                    item.Sku);

                item.BarcodeFilePath =
                    await _barcodeService.GenerateBarcodeAsync(
                        item.Sku,
                        item.WeightInGrams);

                await _db.SaveChangesAsync(cancellationToken);
            }

            // Download barcode image from Azure.
            var imageBytes = await _fileStorage.DownloadAsync(
                item.BarcodeFilePath);

            // Regenerate if the stored blob is missing.
            if (imageBytes is null || imageBytes.Length == 0)
            {
                _logger.LogWarning(
                    "Barcode not found in Azure for SKU {Sku}. Regenerating.",
                    item.Sku);

                item.BarcodeFilePath =
                    await _barcodeService.GenerateBarcodeAsync(
                        item.Sku,
                        item.WeightInGrams);

                await _db.SaveChangesAsync(cancellationToken);

                imageBytes = await _fileStorage.DownloadAsync(
                    item.BarcodeFilePath);

                if (imageBytes is null || imageBytes.Length == 0)
                {
                    throw new InvalidOperationException(
                        $"Unable to retrieve barcode image from Azure for SKU {item.Sku}.");
                }
            }

            // Send barcode to the configured printer.
            await _printerService.PrintAsync(
                imageBytes,
                cancellationToken);

            job.Status = "Completed";
            job.CompletedAt = DateTime.UtcNow;
            job.PrintedAt = DateTime.UtcNow;
            job.ErrorMessage = null;
            job.NextAttemptAt = null;

            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Successfully printed SKU {Sku}. Barcode: {BarcodePath}",
                item.Sku,
                item.BarcodeFilePath);
        }
        catch (Exception ex)
        {
            job.Status = "Failed";
            job.ErrorMessage = ex.Message;

            // Retry delays: 30 seconds, 60 seconds, 120 seconds.
            if (job.RetryCount < MaxRetries)
            {
                var delaySeconds = 30 * Math.Pow(2, job.RetryCount);

                job.NextAttemptAt = DateTime.UtcNow.AddSeconds(
                    delaySeconds);
            }
            else
            {
                job.NextAttemptAt = null;
            }

            // Save failure state even if the worker is shutting down.
            await _db.SaveChangesAsync(CancellationToken.None);

            _logger.LogError(
                ex,
                "Printing failed for SKU {Sku}. Retry count: {RetryCount}",
                job.Sku,
                job.RetryCount);

            throw;
        }
    }
}