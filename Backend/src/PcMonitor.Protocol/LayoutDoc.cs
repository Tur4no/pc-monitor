using System.Text.Json;
using System.Text.Json.Serialization;

namespace PcMonitor.Protocol;

/// <summary>Un widget del diseño (Docs/Protocolo.md, fase 6b). Los campos que no aplican al tipo quedan en null y no se escriben.</summary>
public sealed class WidgetSpec
{
    public string Type { get; set; } = "";
    public string? Text { get; set; }
    public string? Label { get; set; }
    /// <summary>Id exacto del sensor (por ejemplo /amdcpu/0/load/0). Gana sobre Hw + Name, que se repiten entre memorias y discos.</summary>
    public string? Id { get; set; }
    public string? Hw { get; set; }
    public string? Name { get; set; }
    public string? Kind { get; set; }
    public string? Unit { get; set; }
    public double? Max { get; set; }
    public int? Points { get; set; }
    /// <summary>Variante del dibujo (por ejemplo clock: digital, seconds, date, analog; chart: line, area, bars).</summary>
    public string? Style { get; set; }
    /// <summary>Color propio del cuadro (#RRGGBB): reemplaza al acento del tema en su gráfico, medidor, barra o título.</summary>
    public string? Color { get; set; }
    /// <summary>Colores propios de tarjeta, aviso y letra (#RRGGBB). Null = los del tema.</summary>
    public string? Card { get; set; }
    public string? Warn { get; set; }
    public string? TextColor { get; set; }
    /// <summary>Imagen de la tarjeta: nombre de una entrada de <see cref="LayoutDoc.Images"/> y de images\nombre.jpg.</summary>
    public string? CardImage { get; set; }
    /// <summary>Imagen de la tarjeta: corrimiento (fracción del cuadro) y aumento sobre el recorte centrado.</summary>
    public double? ImageX { get; set; }
    public double? ImageY { get; set; }
    public double? ImageZoom { get; set; }
    /// <summary>Porcentaje del máximo desde el que el cuadro entero usa el color de aviso. Null = como siempre (85 % en barras y anillos).</summary>
    public double? WarnAt { get; set; }
    /// <summary>True = aspecto propio. Null = usa el tema del sensor, compartido con los cuadros del mismo componente.</summary>
    public bool? OwnLook { get; set; }
    /// <summary>Lugar en la grilla del celular, en celdas. Sin <c>Col</c> el celular apila los widgets uno debajo del otro.</summary>
    public int? Col { get; set; }
    public int? Row { get; set; }
    public int? W { get; set; }
    public int? H { get; set; }
    /// <summary>Sensores extra de un gráfico, además de <c>Id</c>: cada uno es una línea más, con su color.</summary>
    public List<string>? Ids { get; set; }
}

/// <summary>El contenido de layout.json: colores y widgets. Lo escribe el editor y el celular lo dibuja.</summary>
public sealed class LayoutDoc
{
    public static readonly string[] ThemeKeys = ["bg", "card", "accent", "warn", "text", "muted"];

    /// <summary>"portrait" (vertical, 4 columnas) o "landscape" (horizontal, 8 columnas). El celular bloquea la pantalla en esa orientación.</summary>
    public string Orientation { get; set; } = "portrait";
    public int Cols { get; set; } = 4;
    /// <summary>"tiles" (instrumentos en grilla) o "rows" (modo simplificado: una fila por sensor elegido, sin widgets).</summary>
    public string Mode { get; set; } = "tiles";
    /// <summary>Modo filas: los ids de sensor, de arriba abajo. Null = todos los sensores elegidos, en su orden.</summary>
    public List<string>? Rows { get; set; }
    /// <summary>Modo filas: color propio de cada grupo (id del componente → #RRGGBB). El que no está usa el de su tipo.</summary>
    public Dictionary<string, string>? RowColors { get; set; }
    /// <summary>Modo filas: true = detrás va la imagen de fondo cargada en Instrumentos.</summary>
    public bool? RowsBackground { get; set; }
    /// <summary>Modo filas: la skin de la app de PC (colores y letra), para que el celular se vea como el editor. Solo en el enviado.</summary>
    public Dictionary<string, string>? Skin { get; set; }
    /// <summary>Modo filas: id de sensor → el nombre tal como se ve en el editor.</summary>
    public Dictionary<string, string>? Names { get; set; }
    public Dictionary<string, string> Theme { get; set; } = DefaultTheme();
    public List<WidgetSpec> Widgets { get; set; } = [];
    /// <summary>True: la primera y la última columna de la grilla son de medio ancho (diseño vertical).</summary>
    public bool? Sides { get; set; }
    /// <summary>El aspecto compartido de cada componente (cpu, gpu, memory…): solo se usan sus campos de color e imagen.</summary>
    public Dictionary<string, WidgetSpec>? SensorThemes { get; set; }
    /// <summary>Los modelos de instrumento que usan los cuadros "custom" (por nombre): viajan con el diseño, así el celular siempre los tiene.</summary>
    public Dictionary<string, InstrumentModel>? Models { get; set; }
    /// <summary>Fondo: corrimiento (fracción de la pantalla) y aumento sobre el recorte centrado.</summary>
    public double? BackgroundX { get; set; }
    public double? BackgroundY { get; set; }
    public double? BackgroundZoom { get; set; }
    /// <summary>Fondo de pantalla del celular, un JPEG en base64. Solo lo lleva el layout.json enviado.</summary>
    public string? Background { get; set; }
    /// <summary>Imágenes de tarjeta que usan los cuadros (nombre → JPEG en base64): viajan con el diseño.</summary>
    public Dictionary<string, string>? Images { get; set; }

    /// <summary>True: las posiciones ya están en la grilla fina (16 columnas en horizontal, 10 en vertical).</summary>
    public bool? Fine { get; set; }

    /// <summary>Parte cada celda en cuatro sin mover nada. En vertical, los laterales de medio ancho pasan a ser una columna nueva.</summary>
    public void Refine()
    {
        if (Fine == true) return;
        var sides = Sides == true && Orientation != "landscape";
        int X(int c) => !sides ? 2 * c : c <= 0 ? 0 : c >= 6 ? 10 : 2 * c - 1;
        foreach (var w in Widgets)
        {
            if (w.Col is { } col) { w.Col = X(col); w.W = X(col + (w.W ?? 1)) - X(col); }
            else if (w.W is { } width) w.W = 2 * width;
            if (w.Row is { } row) w.Row = 2 * row;
            if (w.H is { } height) w.H = 2 * height;
        }
        Sides = null;
        Fine = true;
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public static Dictionary<string, string> DefaultTheme() => new()
    {
        // Tema Console de Hallmark: grafito en tres pasos, azul frío para lo que mide un instrumento, ámbar para el aviso.
        ["bg"] = "#14171A", ["card"] = "#1B1F23", ["accent"] = "#6AB0F0",
        ["warn"] = "#F5B93C", ["text"] = "#EEF0F2", ["muted"] = "#A3A9B0",
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>Lee un layout.json; los colores que falten se completan con los de la skin por defecto.</summary>
    public static LayoutDoc FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<LayoutDoc>(json, Options) ?? new LayoutDoc();
        foreach (var (key, color) in DefaultTheme()) doc.Theme.TryAdd(key, color);
        return doc;
    }
}
