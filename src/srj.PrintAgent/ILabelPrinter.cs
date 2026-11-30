namespace srj.PrintAgent;

public interface ILabelPrinter
{
    Task PrintAsync(byte[] imageBytes, CancellationToken cancellationToken);
}
