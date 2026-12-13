using System.Text.Json;
using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>Un cuadro de la paleta del editor: su nombre, tipo y variante, y cuántas celdas ocupa al soltarlo en la grilla.</summary>
sealed record PaletteItem(string Caption, string Type, string? Style, int W, int H, string? Text = null);

static class EditorPalette
{
    static readonly string[] Sections = ["Relojes", "Medidores", "Gráficos", "Cuadros", "Otros"];

    /// <summary>Junto al programa: una ficha por instrumento (el nombre del archivo es el nombre que se ve) y los personalizados.</summary>
    public static readonly string Dir = Path.Combine(AppFolders.Root, "Instrumentos");

    public static (string Group, PaletteItem[] Items)[] Groups { get; private set; } = Load();

    public static void Reload() => Groups = Load();

    static (string Group, PaletteItem[] Items)[] Load()
    {
        var cards = new List<(string Group, int Order, PaletteItem Item)>();
        foreach (var f in Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.json") : [])
            if (Card(f) is { } card) cards.Add(card);
        return [.. Sections.Select(s => (s, cards.Where(c => c.Group == s).OrderBy(c => c.Order).ThenBy(c => c.Item.Caption).Select(c => c.Item).ToArray()))];
    }

    /// <summary>null si el archivo no es una ficha (es un instrumento personalizado, con "shapes", o está mal escrito).</summary>
    public static (string Group, int Order, PaletteItem Item)? Card(string file)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var o = doc.RootElement;
            if (!o.TryGetProperty("widget", out var type)) return null;
            string? Text(string key) => o.TryGetProperty(key, out var v) ? v.GetString() : null;
            int Number(string key) => o.TryGetProperty(key, out var v) ? v.GetInt32() : 1;
            return (Text("seccion") ?? "Otros", Number("orden"),
                new PaletteItem(Path.GetFileNameWithoutExtension(file), type.GetString()!, Text("estilo"), Number("w"), Number("h"), Text("texto")));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or IOException or UnauthorizedAccessException) { return null; }
    }

    public static readonly string[] Types = ["title", "clock", "value", "bar", "chart", "ring", "gauge", "custom"];

    public static bool UsesSensor(WidgetSpec w) => w.Type is "value" or "bar" or "chart" or "ring" or "gauge" or "custom";
    public static bool UsesMax(WidgetSpec w) => w.Type is "bar" or "chart" or "ring" or "gauge" or "custom";

    /// <summary>El tope de escala de un medidor según lo que mide: así el medidor se acopla al sensor (porcentaje, calor, ventilador…).</summary>
    public static double? DefaultMax(SensorDto s) => s.Unit == "%" ? 100 : s.Kind switch
    {
        "temperature" => 100, "fan" => 3000, "power" => 200, "clock" => 6000, "voltage" => 2, _ => null,
    };

    /// <summary>Un color por componente, para reconocerlo de un vistazo en el celular.</summary>
    public static string DefaultColor(string hwKind) => hwKind switch
    {
        "cpu" => "#6AB0F0", "gpu" => "#5CCB7E", "memory" => "#F5B93C", "storage" => "#B59CF0", "motherboard" => "#F0905F", _ => "#6AB0F0",
    };
}
