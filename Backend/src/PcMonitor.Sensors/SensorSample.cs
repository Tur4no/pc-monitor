namespace PcMonitor.Sensors;

/// <summary>Un sensor en un instante. Value es null si el sensor no devolvió dato (nunca se inventa un cero).</summary>
public sealed record SensorSample(
    string HardwareId,
    string HardwareName,
    string HardwareKind,
    string SensorId,
    string SensorName,
    string SensorKind,
    double? Value,
    string Unit)
{
    /// <summary>Convierte valor y unidad del sensor de la librería a los de Docs\Protocolo.md.</summary>
    public static (string Kind, string Unit, double? Value)? Normalize(string libraryKind, float? raw)
    {
        // La librería devuelve NaN en algunos relojes de CPU; NaN no es JSON válido, se trata como "sin dato".
        if (raw is { } f && !float.IsFinite(f)) raw = null;
        return libraryKind switch
        {
            "Load" => ("load", "%", raw),
            "Clock" => ("clock", "MHz", raw),
            "Temperature" => ("temperature", "°C", raw),
            "Voltage" => ("voltage", "V", raw),
            "Power" => ("power", "W", raw),
            "Data" => ("data", "GB", raw),
            "SmallData" => ("data", "GB", raw / 1024.0),
            "Fan" => ("fan", "RPM", raw),
            _ => null, // tipos fuera del protocolo v1 (corriente, flujo, etc.)
        };
    }
}
