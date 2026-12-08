namespace srj.Application.Messaging
{
    public sealed class BarcodeDeleteRequested
    {
        public string BlobPath { get; set; } = string.Empty;
    }
}
