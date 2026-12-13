using System.Drawing.Drawing2D;
using System.Text.Json;

namespace PcMonitor.App;

/// <summary>
/// El aspecto de la app de escritorio: colores, letras y forma. Sale de la skin elegida en Ajustes (un .json de la
/// carpeta Skins, junto al programa); lo que la skin no diga queda como en Grafito. No toca lo que muestra el celular.
/// </summary>
static class Look
{
    // Windows dibuja con su tema claro los bordes, las flechas y las barras de desplazamiento. Estas llamadas le piden el tema que corresponde.
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string app, string? id);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public const string Default = "Grafito";
    public static readonly string SkinsDir = Path.Combine(AppFolders.Root, "Skins");

    public static string Name { get; private set; } = Default;
    public static Color Paper { get; private set; }
    public static Color Paper2 { get; private set; }
    public static Color Paper3 { get; private set; }
    public static Color Ink { get; private set; }
    public static Color Muted { get; private set; }
    public static Color Rule { get; private set; }
    public static Color Amber { get; private set; }
    public static Color AmberInk { get; private set; }
    public static Color Cool { get; private set; }
    public static Font Body { get; private set; } = null!;
    public static Font Mono { get; private set; } = null!;
    static string _family = "Segoe UI", _title = "Segoe UI", _mono = "Consolas";
    static float _scale = 1;
    static int _radius, _border = 1;

    public static bool IsDark => Paper.GetBrightness() < 0.5f;

    static Look() => Load(Default);

    /// <summary>Lee la skin [name]. Devuelve false (y deja Grafito) si el archivo no se puede leer.</summary>
    public static bool Load(string name)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var ok = true;
        try
        {
            var path = Path.Combine(SkinsDir, name + ".json");
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                foreach (var p in doc.RootElement.EnumerateObject()) values[p.Name] = p.Value.Clone();
            }
            else ok = name == Default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException) { values.Clear(); ok = false; }

        Color C(string key, int fallback)
        {
            var rgb = fallback;
            if (values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: 7 } h && h[0] == '#'
                && int.TryParse(h.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var parsed)) rgb = parsed;
            return Color.FromArgb(255, Color.FromArgb(rgb));
        }
        string F(string key, string fallback) => values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String
            && FontFamily.Families.Any(f => f.Name.Equals(v.GetString(), StringComparison.OrdinalIgnoreCase)) ? v.GetString()! : fallback;
        double N(string key, double fallback, double min, double max) =>
            values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? Math.Clamp(d, min, max) : fallback;

        Name = ok ? name : Default;
        Paper = C("paper", 0x14171A); Paper2 = C("panel", 0x1B1F23); Paper3 = C("bar", 0x0F1214);
        Ink = C("ink", 0xEEF0F2); Muted = C("muted", 0xA3A9B0); Rule = C("line", 0x343A40);
        Amber = C("accent", 0xF5B93C); AmberInk = C("accentInk", 0x2A1E05); Cool = C("highlight", 0x6AB0F0);
        _family = F("font", "Segoe UI"); _title = F("titleFont", _family); _mono = F("monoFont", "Consolas");
        _scale = (float)N("fontScale", 1, 0.85, 1.15);
        _radius = (int)N("radius", 0, 0, 20); _border = (int)N("border", 1, 1, 3);
        Body = Face(9f); Mono = MonoFace(9.5f);
        return ok;
    }

    /// <summary>La letra de la skin; desde 11 puntos es la de los títulos.</summary>
    public static Font Face(float size, FontStyle style = FontStyle.Regular) => new(size >= 11 ? _title : _family, size * _scale, style);
    public static Font MonoFace(float size) => new(_mono, size * _scale);

    /// <summary>Lo que el celular necesita para dibujar el modo simplificado como se ve acá. Las letras de Windows no
    /// existen en Android: viaja la familia de Android que más se parece.</summary>
    public static Dictionary<string, string> ForPhone()
    {
        static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        static string Android(string family) => family switch
        {
            "Consolas" => "monospace", "Cambria" or "Georgia" => "serif", "Bahnschrift" => "sans-serif-condensed",
            "Arial Black" => "sans-serif-black", _ => "sans-serif",
        };
        return new()
        {
            ["bg"] = Hex(Paper3), ["card"] = Hex(Paper2), ["ink"] = Hex(Ink), ["muted"] = Hex(Muted), ["track"] = Hex(Rule),
            ["font"] = Android(_family), ["title"] = Android(_title), ["mono"] = Android(_mono),
            ["scale"] = _scale.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["dec"] = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator,
        };
    }

    static void Native(Control k)
    {
        void Set() => SetWindowTheme(k.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null);
        if (k.IsHandleCreated) Set(); else k.HandleCreated += (_, _) => Set();
    }

    /// <summary>Sin la animación de Windows al aparecer o cerrarse.</summary>
    public static void NoAnimation(Form f) { int on = 1; DwmSetWindowAttribute(f.Handle, 3, ref on, sizeof(int)); }

    /// <summary>Dibuja ya la ventana y todos sus controles, y espera a que Windows tome el resultado.</summary>
    public static void PaintNow(Form f) { RedrawWindow(f.Handle, 0, 0, 0x1 | 0x80 | 0x100); DwmFlush(); } // invalidar, con hijos, ahora

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(nint window, nint rect, nint region, uint flags);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmFlush();

    /// <summary>Barra de título clara u oscura según la skin (Windows 10 1903 o posterior).</summary>
    static void TitleBar(Form f)
    {
        void Set() { int on = IsDark ? 1 : 0; DwmSetWindowAttribute(f.Handle, 20, ref on, sizeof(int)); }
        if (f.IsHandleCreated) Set(); else f.HandleCreated += (_, _) => Set();
    }

    /// <summary>Pinta [root] y todo lo que contiene. Los Label y Panel heredan fondo y tinta del padre.</summary>
    public static void Apply(Control root)
    {
        root.BackColor = Paper; root.ForeColor = Ink; root.Font = Body;
        if (root is Form f) TitleBar(f);
        foreach (Control k in root.Controls) { Style(k); Apply2(k); }
    }

    static void Apply2(Control c) { foreach (Control k in c.Controls) { Style(k); Apply2(k); } }

    static void Style(Control k)
    {
        switch (k)
        {
            // Si ya es plano, ya se pintó: una segunda pasada no le quita el color a la acción principal ni al botón rojo.
            case Button b when b.FlatStyle != FlatStyle.Flat:
                b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Rule; b.FlatAppearance.BorderSize = 1;
                b.BackColor = Paper2; b.ForeColor = Ink; b.UseVisualStyleBackColor = false;
                if (_radius > 0 || _border > 1) b.Paint += (s, e) => { var x = (Button)s!; Frame(e.Graphics, x, x.FlatAppearance.BorderSize > 0 ? x.FlatAppearance.BorderColor : null); };
                break;
            case ComboBox cb: cb.FlatStyle = FlatStyle.Flat; cb.BackColor = Paper3; cb.ForeColor = Ink; Native(cb); break;
            case TextBox or NumericUpDown: k.BackColor = Paper3; k.ForeColor = Ink; Native(k); break;
            case ListBox or ListView: k.BackColor = Paper3; k.ForeColor = Ink; Native(k); break; // también CheckedListBox
            case Panel { AutoScroll: true } p: Native(p); break; // barras de desplazamiento
            case TabControl tc: tc.Appearance = TabAppearance.Normal; break;
            case TreeView t: t.BackColor = Paper3; t.ForeColor = Ink; t.BorderStyle = BorderStyle.FixedSingle; t.LineColor = Rule; break;
        }
    }

    /// <summary>La forma de la skin sobre un control ya dibujado: redondea las esquinas y traza el borde.</summary>
    public static void Frame(Graphics g, Control c, Color? line)
    {
        var half = _border / 2f;
        var r = Math.Min(_radius, (c.Height - _border) / 2f);
        var box = new RectangleF(half, half, c.Width - _border, c.Height - _border);
        using var path = new GraphicsPath();
        if (r <= 0) path.AddRectangle(box);
        else
        {
            var d = 2 * r;
            path.AddArc(box.X, box.Y, d, d, 180, 90); path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
            path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90); path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
        }
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (r > 0 && c.Parent is { } parent)
        {
            using var outside = new GraphicsPath();
            outside.AddRectangle(new Rectangle(-1, -1, c.Width + 2, c.Height + 2));
            outside.AddPath(path, false);
            using var back = new SolidBrush(parent.BackColor);
            g.FillPath(back, outside);
        }
        if (line is { } color) { using var pen = new Pen(color, _border); g.DrawPath(pen, path); }
        g.Restore(state);
    }

    /// <summary>La acción principal de una pantalla: relleno de acento.</summary>
    public static void Primary(Button b) { b.BackColor = Amber; b.ForeColor = AmberInk; b.FlatAppearance.BorderColor = Amber; b.Font = new Font(Body, FontStyle.Bold); }
}
