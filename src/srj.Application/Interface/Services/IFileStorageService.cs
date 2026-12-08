namespace srj.Application.Interface.Services;

public interface IFileStorageService
{
    Task UploadAsync(byte[] file, string blobPath, string contentType);

    Task<byte[]?> DownloadAsync(string blobPath);

    Task DeleteAsync(string blobPath);
}