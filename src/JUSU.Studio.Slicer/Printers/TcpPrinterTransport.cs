using System.Net.Sockets;
using System.Text;

namespace JUSU.Studio.Slicer.Printers;

/// <summary>
/// Basic line-oriented TCP transport for printers configured with a raw G-code TCP service.
/// It is not a USB/serial driver and must only be used with a printer endpoint documented for this protocol.
/// </summary>
public sealed class TcpPrinterTransport : IPrinterTransport
{
    private readonly PrinterEndpoint _endpoint;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TcpClient? _client;
    private NetworkStream? _stream;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    public TcpPrinterTransport(PrinterEndpoint endpoint)
    {
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _endpoint.Validate();
    }

    public bool IsConnected => _client?.Connected == true && _stream?.CanWrite == true;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (IsConnected) return;
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(_endpoint.Host, _endpoint.Port, cancellationToken);
            var stream = client.GetStream();
            _client = client;
            _stream = stream;
            _reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
            _writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true)
            {
                NewLine = "\n",
                AutoFlush = true
            };
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public async Task SendAndAcknowledgeAsync(string command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command) || command.Contains('\n') || command.Contains('\r'))
            throw new ArgumentException("Exactly one non-empty G-code command is required.", nameof(command));
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected || _writer is null || _reader is null)
                throw new InvalidOperationException("Printer TCP connection is not open.");
            await _writer.WriteLineAsync(command.AsMemory(), cancellationToken);
            for (var responseCount = 0; responseCount < 32; responseCount++)
            {
                var response = await _reader.ReadLineAsync(cancellationToken);
                if (response is null) throw new IOException("Printer closed the connection before acknowledging the command.");
                var line = response.Trim();
                if (line.StartsWith("error", StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Printer rejected command: {line}");
                if (line.Equals("ok", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("ok ", StringComparison.OrdinalIgnoreCase)) return;
            }
            throw new IOException("Printer did not acknowledge the command after 32 response lines.");
        }
        finally { _gate.Release(); }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _writer?.Dispose();
            _reader?.Dispose();
            _stream?.Dispose();
            _client?.Dispose();
            _writer = null;
            _reader = null;
            _stream = null;
            _client = null;
        }
        finally { _gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _gate.Dispose();
    }
}
