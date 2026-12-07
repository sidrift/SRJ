namespace srj.PrintAgent.Interface;

public interface IRawPrinterService
{
    Task PrintAsync(byte[] imageBytes, CancellationToken cancellationToken);
}