using System.Text.Json;
using System.Text.Json.Serialization;

namespace PcMonitor.Protocol;

/// <summary>
/// Una pieza del dibujo de un instrumento (Docs/Modelos.md). X, Y, W, H, X2, Y2 van en % del ancho o alto del cuadro;
/// R, R2, Width, Radius y Size en % de su lado menor. Ángulos en grados: 0 = las 3, sentido horario.
/// </summary>
public sealed class InstrumentShape
{
    /// <summary>arc, circle, rect, line, needle, ticks, text o graph.</summary>
    public string T { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public double R { get; set; }
    public double R2 { get; set; }
    public double Start { get; set; }
    public double Sweep { get; set; }
    public double Width { get; set; }
    public double Radius { get; set; }
    public double Size { get; set; }
    public int Count { get; set; }
    public string? Color { get; set; }
    /// <summary>Texto de t=text; acepta {value}, {unit}, {label}, {max}, {percent}, {time} y {date}.</summary>
    public string? Text { get; set; }
    /// <summary>left, center (por defecto) o right.</summary>
    public string? Align { get; set; }
    /// <summary>Qué sigue al valor: en un arco "value" (el barrido); en un rectángulo "x" o "y" (se llena); en una aguja "hour", "minute" o "second" (la hora).</summary>
    public string? Bind { get; set; }
}

/// <summary>Un instrumento definido por archivo: su tamaño en celdas y las piezas, que se dibujan en orden.</summary>
public sealed class InstrumentModel
{
    public const int MaxShapes = 200;
    /// <summary>Cada tipo y la sección de la paleta donde aparece.</summary>
    static readonly Dictionary<string, string> Tipos = new(StringComparer.OrdinalIgnoreCase)
    { ["reloj"] = "Relojes", ["medidor"] = "Medidores", ["grafico"] = "Gráficos", ["gráfico"] = "Gráficos", ["cuadro"] = "Cuadros", ["otro"] = "Otros" };
    public static readonly string[] ShapeTypes = ["arc", "circle", "rect", "line", "needle", "ticks", "text", "graph"];
    public static readonly string[] ColorNames = ["accent", "warn", "red", "text", "muted", "card", "bg", "track", "well", "value", "zone", "ink"];

    public string Tipo { get; set; } = "otro";
    [JsonIgnore] public string Group => Tipos.GetValueOrDefault(Tipo ?? "", "Otros");
    public int W { get; set; } = 2;
    public int H { get; set; } = 2;
    public List<InstrumentShape> Shapes { get; set; } = [];

    /// <summary>Lee y valida un archivo de modelo. Si no sirve, devuelve null y explica por qué.</summary>
    public static InstrumentModel? Parse(string json, out string error)
    {
        try
        {
            var m = JsonSerializer.Deserialize<InstrumentModel>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            error = m is null ? "está vacío" : m.Problem() ?? "";
            return error.Length == 0 ? m : null;
        }
        catch (JsonException e) { error = $"JSON mal escrito (línea {e.LineNumber + 1})"; return null; }
    }

    /// <summary>Lo que está mal en el modelo, o null si se puede dibujar.</summary>
    public string? Problem()
    {
        if (Tipo is null || !Tipos.ContainsKey(Tipo)) return "tipo va: reloj, medidor, grafico, cuadro u otro";
        if (W is < 1 or > 4 || H is < 1 or > 4) return "w y h van de 1 a 4";
        if (Shapes is not { Count: > 0 and <= MaxShapes }) return $"shapes necesita entre 1 y {MaxShapes} piezas";
        foreach (var s in Shapes)
        {
            if (s is null || !ShapeTypes.Contains(s.T)) return $"pieza desconocida: \"{s?.T}\"";
            if (s.Count is < 0 or > 200) return "count va de 0 a 200";
            if (s.Color is { } c && !ColorNames.Contains(c) && !(c.Length is 7 or 9 && c[0] == '#' && c.Skip(1).All(Uri.IsHexDigit))) return $"color desconocido: \"{c}\"";
        }
        return null;
    }
}
