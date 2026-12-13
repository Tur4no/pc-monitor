namespace PcMonitor.Protocol;

/// <summary>
/// Nombres de sensores en español para mostrar en el asistente, la lista del editor y las etiquetas por defecto.
/// Solo se traduce lo que se ve: el protocolo y layout.json siguen usando el nombre original en inglés.
/// </summary>
public static class SensorNames
{
    static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Total"] = "total", ["Core"] = "núcleo", ["Cores"] = "núcleos", ["Max"] = "máx.", ["Average"] = "promedio",
        ["Effective"] = "efectivo", ["Package"] = "paquete", ["Memory"] = "memoria", ["Used"] = "usada", ["Available"] = "libre",
        ["Free"] = "libre", ["Capacity"] = "capacidad", ["Temperature"] = "temperatura", ["Composite"] = "general",
        ["Warning"] = "aviso", ["Critical"] = "crítica", ["Power"] = "potencia", ["Board"] = "placa", ["Fan"] = "ventilador",
        ["Voltage"] = "voltaje", ["Clock"] = "reloj", ["Speed"] = "velocidad", ["Bus"] = "bus", ["Space"] = "espacio",
        ["Read"] = "lectura", ["Written"] = "escritura", ["Write"] = "escritura", ["Activity"] = "actividad", ["Data"] = "datos",
        ["Controller"] = "controlador", ["Video"] = "video", ["Engine"] = "motor", ["Junction"] = "unión", ["Hot"] = "punto", ["Spot"] = "caliente",
        ["Battery"] = "batería", ["Virtual"] = "virtual",
    };

    /// <summary>"CPU Core #3" → "CPU núcleo #3"; lo que no está en la lista queda igual.</summary>
    public static string Es(string name) => string.Join(' ', name.Split(' ').Select(w => Words.TryGetValue(w, out var es) ? es : w));
}
