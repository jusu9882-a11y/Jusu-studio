namespace JUSU.Studio.Slicer.Printers;

/// <summary>Line-oriented acknowledged G-code transport. Implementations must not silently drop commands.</summary>
public interface IPrinterTransport : IAsyncDisposable
{
    bool IsConnected { get; }
    Task ConnectAsync(CancellationToken cancellationToken = default);
    Task SendAndAcknowledgeAsync(string command, CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
}
