using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using srj.Application.Interface.Services;
using srj.Infrastructure.DbContext;
using srj.PrintAgent.Interface;
using srj.PrintAgent.Service;
using srj.PrintAgent.Worker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString =
    builder.Configuration.GetConnectionString("JewelryDatabase")
    ?? throw new InvalidOperationException("JewelryDatabase connection string is missing.");

var blobConnectionString = builder.Configuration["AzureStorage:ConnectionString"];

builder.Services.AddSingleton(new BlobServiceClient(blobConnectionString));

builder.Services.AddScoped<IFileStorageService, AzureBlobStorageService>();

builder.Services.AddDbContext<JewelryDbContext>(options => options.UseNpgsql(connectionString));

// Barcode generation belongs to PrintAgent.
builder.Services.AddScoped<IBarcodeService, BarcodeService>();

// Register exactly one printer implementation.
builder.Services.AddSingleton<IRawPrinterService, RawPrinterService>();

// Print job processing.
builder.Services.AddScoped<PrintJobProcessor>();

// SignalR background worker.
builder.Services.AddHostedService<BackgroundWorker>();

// Printer availability monitoring.
builder.Services.AddSingleton<IPrinterStatusService, PrinterStatusService>();

await builder.Build().RunAsync();
