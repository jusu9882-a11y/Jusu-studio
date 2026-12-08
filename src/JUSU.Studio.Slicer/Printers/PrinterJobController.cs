using System.Globalization;
using JUSU.Studio.Slicer.Slicing;

namespace JUSU.Studio.Slicer.Printers;

public sealed record PrinterJobProgress(int SentCommands, int TotalCommands, double FractionComplete)
{
    public int PercentComplete => (int)Math.Round(FractionComplete * 100, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Coordinates a printer connection and streams only validated, bounded G-code commands.
/// This is a job sender, not a firmware simulator or a substitute for a printer-specific preflight.
/// </summary>
public sealed class PrinterJobController
{
    private static readonly HashSet<string> AllowedCommands =
    [
        "G0", "G1", "G21", "G28", "G90", "G92",
        "M82", "M84", "M104", "M109", "M140", "M190"
    ];

    private readonly IPrinterTransport _transport;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private PrinterConnectionState _state = PrinterConnectionState.Disconnected;

    public PrinterJobController(IPrinterTransport transport) =>
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    public PrinterConnectionState State => _state;
    public event Action<PrinterConnectionState>? StateChanged;
    public event Action<PrinterJobProgress>? ProgressChanged;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (_state is PrinterConnectionState.Connected or PrinterConnectionState.Printing) return;
            if (_state is PrinterConnectionState.Connecting) throw new InvalidOperationException("Printer connection is already in progress.");
            SetState(PrinterConnectionState.Connecting);
            try
            {
                await _transport.ConnectAsync(cancellationToken);
                SetState(PrinterConnectionState.Connected);
            }
            catch
            {
                SetState(PrinterConnectionState.Faulted);
                throw;
            }
        }
        finally { _operationGate.Release(); }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        // Fail immediately during streaming instead of waiting behind the job's operation lock.
        if (_state == PrinterConnectionState.Printing)
            throw new InvalidOperationException("Cannot disconnect while a print job is streaming.");
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (_state == PrinterConnectionState.Printing)
                throw new InvalidOperationException("Cannot disconnect while a print job is streaming.");
            await _transport.DisconnectAsync(cancellationToken);
            SetState(PrinterConnectionState.Disconnected);
        }
        finally { _operationGate.Release(); }
    }

    public async Task SendJobAsync(string gcode, PrinterSafetyLimits limits,
        IProgress<PrinterJobProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gcode);
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        var commands = ValidateAndPrepare(gcode, limits);
        if (commands.Count == 0) throw new InvalidDataException("The G-code job contains no commands.");

        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (_state != PrinterConnectionState.Connected || !_transport.IsConnected)
                throw new InvalidOperationException("Connect to a printer before sending a job.");
            SetState(PrinterConnectionState.Printing);
            var sent = 0;
            try
            {
                foreach (var command in commands)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _transport.SendAndAcknowledgeAsync(command, cancellationToken);
                    sent++;
                    var update = new PrinterJobProgress(sent, commands.Count, (double)sent / commands.Count);
                    progress?.Report(update);
                    ProgressChanged?.Invoke(update);
                }
                SetState(PrinterConnectionState.Connected);
            }
            catch (OperationCanceledException)
            {
                // Cancellation stops further streaming. It deliberately does not issue unverified firmware-specific stop commands.
                SetState(_transport.IsConnected ? PrinterConnectionState.Connected : PrinterConnectionState.Faulted);
                throw;
            }
            catch
            {
                SetState(PrinterConnectionState.Faulted);
                throw;
            }
        }
        finally { _operationGate.Release(); }
    }

    private static List<string> ValidateAndPrepare(string gcode, PrinterSafetyLimits limits)
    {
        var report = GCodeAnalyzer.Analyze(gcode);
        if (!report.IsValid)
            throw new InvalidDataException("G-code syntax validation failed: " +
                string.Join("; ", report.Issues.Take(5).Select(issue => $"line {issue.LineNumber}: {issue.Message}")));

        var commands = new List<string>();
        using var reader = new StringReader(gcode);
        var lineNumber = 0;
        while (reader.ReadLine() is { } raw)
        {
            lineNumber++;
            var comment = raw.IndexOf(';');
            var line = (comment >= 0 ? raw[..comment] : raw).Trim();
            if (line.Length == 0) continue;
            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var command = words[0].ToUpperInvariant();
            if (!AllowedCommands.Contains(command))
                throw new InvalidDataException($"Unsupported or potentially unsafe printer command '{command}' on line {lineNumber}.");
            var values = new Dictionary<char, double>();
            foreach (var word in words.Skip(1))
            {
                var letter = char.ToUpperInvariant(word[0]);
                if (!double.TryParse(word.AsSpan(1), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                    !double.IsFinite(value))
                    throw new InvalidDataException($"Invalid numeric parameter on line {lineNumber}.");
                if (!values.TryAdd(letter, value))
                    throw new InvalidDataException($"Duplicate parameter '{letter}' on line {lineNumber}.");
            }
            CheckAxis(values, 'X', limits.MaxXMillimetres, lineNumber);
            CheckAxis(values, 'Y', limits.MaxYMillimetres, lineNumber);
            CheckAxis(values, 'Z', limits.MaxZMillimetres, lineNumber);
            if (command is "M104" or "M109")
                CheckTemperature(values, limits.MaxNozzleTemperatureCelsius, lineNumber, "nozzle");
            if (command is "M140" or "M190")
                CheckTemperature(values, limits.MaxBedTemperatureCelsius, lineNumber, "bed");
            commands.Add(line);
        }
        return commands;
    }

    private static void CheckAxis(IReadOnlyDictionary<char, double> values, char axis, double maximum, int line)
    {
        if (values.TryGetValue(axis, out var value) && (value < 0 || value > maximum))
            throw new InvalidDataException($"Axis {axis} value {value} mm exceeds configured printer bounds on line {line}.");
    }

    private static void CheckTemperature(IReadOnlyDictionary<char, double> values, double maximum, int line, string heater)
    {
        if (values.TryGetValue('S', out var value) && (value < 0 || value > maximum))
            throw new InvalidDataException($"{heater} temperature {value} C exceeds configured printer limit on line {line}.");
    }

    private void SetState(PrinterConnectionState state)
    {
        if (_state == state) return;
        _state = state;
        StateChanged?.Invoke(state);
    }
}
