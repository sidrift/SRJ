using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using srj.Application.Interface.Services;
using srj.Application.Services;
using srj.Infrastructure.DbContext;
using srj.PrintAgent;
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
builder.Services.AddSingleton<IRawPrinterService, RawPrinterServiceService>();

// Print job processing.
builder.Services.AddScoped<PrintJobProcessor>();

// RabbitMQ background worker.
builder.Services.AddHostedService<BackgroundWorker>();

await builder.Build().RunAsync();
