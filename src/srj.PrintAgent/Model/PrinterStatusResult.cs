namespace srj.PrintAgent.Model
{
    public sealed class PrinterStatusResult
    {
        public string PrinterName { get; set; } = string.Empty;

        public bool IsReady { get; set; }

        public string Status { get; set; } = string.Empty;

        public string? Details { get; set; }

        public uint RawStatus { get; set; }
    }
}
