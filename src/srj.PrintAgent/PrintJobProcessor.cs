using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using srj.Application.Interface.Services;
using srj.Infrastructure.DbContext;

namespace srj.PrintAgent;

public sealed class PrintJobProcessor
{
    private readonly JewelryDbContext _db;
    private readonly ILabelPrinter _printer;
    private readonly IBarcodeService _barcodeService;
    private readonly ILogger<PrintJobProcessor> _logger;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public PrintJobProcessor(
        JewelryDbContext db,
        ILabelPrinter printer,
        IBarcodeService barcodeService,
        ILogger<PrintJobProcessor> logger,
        IHostEnvironment environment,
        IConfiguration configuration
    )
    {
        _db = db;
        _printer = printer;
        _barcodeService = barcodeService;
        _logger = logger;
        _environment = environment;
        _configuration = configuration;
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

            // Generate barcode if it does not exist.
            if (string.IsNullOrWhiteSpace(item.BarcodeFilePath))
            {
                _logger.LogInformation("Generating barcode for SKU {Sku}.", item.Sku);

                item.BarcodeFilePath = await _barcodeService.GenerateBarcodeAsync(
                    item.Sku,
                    item.WeightInGrams
                );

                // Persist barcode path before printing.
                await _db.SaveChangesAsync(cancellationToken);

                _logger.LogInformation(
                    "Barcode generated for SKU {Sku}: {BarcodePath}",
                    item.Sku,
                    item.BarcodeFilePath
                );
            }

            // Resolve the shared barcode directory.
            var barcodeDirectory =
                _configuration["BarcodeStorage:BasePath"] ?? "../barcodes/images";

            // Extract filename from the stored relative path.
            var barcodeFileName = Path.GetFileName(
                item.BarcodeFilePath.Replace('/', Path.DirectorySeparatorChar)
            );

            if (string.IsNullOrWhiteSpace(barcodeFileName))
                throw new InvalidOperationException(
                    $"Invalid barcode filename for SKU {item.Sku}."
                );

            var barcodePath = Path.GetFullPath(
                Path.Combine(_environment.ContentRootPath, barcodeDirectory, barcodeFileName)
            );

            _logger.LogInformation(
                "Looking for barcode for SKU {Sku} at {BarcodePath}",
                item.Sku,
                barcodePath
            );

            if (!File.Exists(barcodePath))
                throw new FileNotFoundException(
                    $"Barcode image not found for SKU {item.Sku}.",
                    barcodePath
                );

            // Read the generated PNG.
            var imageBytes = await File.ReadAllBytesAsync(barcodePath, cancellationToken);

            if (imageBytes.Length == 0)
                throw new InvalidOperationException($"Barcode image is empty for SKU {item.Sku}.");

            // Send barcode to the configured printer.
            await _printer.PrintAsync(imageBytes, cancellationToken);

            job.Status = "Completed";
            job.CompletedAt = DateTime.UtcNow;
            job.PrintedAt = DateTime.UtcNow;
            job.ErrorMessage = null;

            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Successfully printed SKU {Sku}. Barcode: {BarcodePath}",
                item.Sku,
                barcodePath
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