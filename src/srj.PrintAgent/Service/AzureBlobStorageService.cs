using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using srj.Application.Interface.Services;

namespace srj.PrintAgent.Service;

public class AzureBlobStorageService : IFileStorageService
{
    private readonly BlobContainerClient _container;

    public AzureBlobStorageService(
        BlobServiceClient blobServiceClient,
        IConfiguration configuration
    )
    {
        var containerName = configuration["AzureStorage:ContainerName"];

        _container = blobServiceClient.GetBlobContainerClient(containerName);
    }

    public async Task UploadAsync(
        byte[] file,
        string blobPath,
        string contentType
    )
    {
        await _container.CreateIfNotExistsAsync();

        var blob = _container.GetBlobClient(blobPath);

        using var stream = new MemoryStream(file);

        // Replace the existing blob with the new image.
        await blob.UploadAsync(stream, overwrite: true);

        // Set the content type for the uploaded image.
        await blob.SetHttpHeadersAsync(
            new BlobHttpHeaders
            {
                ContentType = contentType
            }
        );
    }

    public async Task<byte[]?> DownloadAsync(string blobPath)
    {
        var blob = _container.GetBlobClient(blobPath);

        if (!await blob.ExistsAsync())
            return null;

        var response = await blob.DownloadContentAsync();

        return response.Value.Content.ToArray();
    }

    public async Task DeleteAsync(string blobPath)
    {
        if (string.IsNullOrWhiteSpace(blobPath))
            return;

        var blob = _container.GetBlobClient(blobPath);

        await blob.DeleteIfExistsAsync();
    }
}