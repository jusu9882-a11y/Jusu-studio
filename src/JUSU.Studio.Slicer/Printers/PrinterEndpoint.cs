namespace JUSU.Studio.Slicer.Printers;

/// <summary>Network endpoint for a printer exposing a line-oriented G-code TCP service.</summary>
public sealed record PrinterEndpoint(string Host, int Port = 23)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
            throw new ArgumentException("Printer host is required.", nameof(Host));
        if (Port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(Port), "Printer TCP port must be between 1 and 65535.");
    }
}

/// <summary>Physical motion and heater limits must be set for the connected printer before sending a job.</summary>
public sealed record PrinterSafetyLimits(
    double MaxXMillimetres,
    double MaxYMillimetres,
    double MaxZMillimetres,
    double MaxNozzleTemperatureCelsius,
    double MaxBedTemperatureCelsius)
{
    public void Validate()
    {
        if (!double.IsFinite(MaxXMillimetres) || MaxXMillimetres <= 0 ||
            !double.IsFinite(MaxYMillimetres) || MaxYMillimetres <= 0 ||
            !double.IsFinite(MaxZMillimetres) || MaxZMillimetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxXMillimetres), "Printer axis limits must be finite and positive.");
        if (!double.IsFinite(MaxNozzleTemperatureCelsius) || MaxNozzleTemperatureCelsius is < 0 or > 500)
            throw new ArgumentOutOfRangeException(nameof(MaxNozzleTemperatureCelsius));
        if (!double.IsFinite(MaxBedTemperatureCelsius) || MaxBedTemperatureCelsius is < 0 or > 200)
            throw new ArgumentOutOfRangeException(nameof(MaxBedTemperatureCelsius));
    }
}
