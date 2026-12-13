using System.Security.Cryptography;
using PcMonitor.Protocol;

namespace PcMonitor.App;

// Aspecto propio de cada cuadro (tarjeta, imagen, acento, aviso, texto) y la imagen de fondo (parte de EditorPanel).
sealed partial class EditorPanel
{
    const int MaxCardImageBytes = 90_000;

    readonly List<(Button Button, string Key)> _ownColors = [];
    Button? _cardImageBtn, _noCardImageBtn;
    readonly CheckBox _shared = new() { Text = "Usar tema del sensor", Location = new Point(16, 316), Size = new Size(268, 22) };
    readonly CheckBox _move = new() { Text = "Mover imagen (arrastrar y rueda)", Location = new Point(16, 440), Size = new Size(268, 22) };
    readonly ContextMenuStrip _cardMenu = new();
    readonly ContextMenuStrip _warnMenu = new();
    readonly CheckBox _bgMove = new() { Text = "Mover imagen (arrastrar y rueda)", Location = new Point(16, 614), Size = new Size(268, 22) };

    /// <summary>El grupo que comparte aspecto: el componente del sensor. Relojes, títulos y cuadros sin sensor no tienen.</summary>
    string? Group(WidgetSpec w) => UsesSensor(w) ? w.Hw : null;

    static void CopyLook(WidgetSpec from, WidgetSpec to) =>
        (to.Card, to.Color, to.Warn, to.TextColor, to.CardImage, to.ImageX, to.ImageY, to.ImageZoom, to.WarnAt) =
        (from.Card, from.Color, from.Warn, from.TextColor, from.CardImage, from.ImageX, from.ImageY, from.ImageZoom, from.WarnAt);

    /// <summary>El aspecto de [source] pasa a ser el de su componente y el de todos los cuadros que lo usan.</summary>
    void Share(WidgetSpec source)
    {
        if (Group(source) is not { } group || source.OwnLook == true) return;
        var theme = new WidgetSpec();
        CopyLook(source, theme);
        (_doc.SensorThemes ??= [])[group] = theme;
        foreach (var w in _doc.Widgets.Where(w => Group(w) == group && w.OwnLook != true)) { CopyLook(source, w); FillMax(w); }
    }

    /// <summary>El cuadro toma el tema de su componente; si todavía no hay uno, lo crea con lo que tiene.</summary>
    void Join(WidgetSpec w)
    {
        if (Group(w) is not { } group || w.OwnLook == true) return;
        if (_doc.SensorThemes?.GetValueOrDefault(group) is { } theme) { CopyLook(theme, w); FillMax(w); }
        else Share(w);
    }

    /// <summary>El porcentaje de aviso se mide contra el máximo: una cifra sin máximo toma el tope de su sensor.</summary>
    void FillMax(WidgetSpec w)
    {
        if (w.WarnAt is not null && w.Max is null && Find(w) is { } s) w.Max = EditorPalette.DefaultMax(s);
    }

    /// <summary>Un cuadro con sensor pero sin componente anotado lo toma de los sensores que se están leyendo.</summary>
    bool FillHw(WidgetSpec w)
    {
        if (w.Hw is not null || w.Id is null) return false;
        w.Hw = _live.FirstOrDefault(h => h.Sensors.Any(s => s.Id == w.Id))?.Kind;
        return w.Hw is not null;
    }

    /// <summary>Un diseño sin temas por sensor: cada componente toma el del cuadro que más cosas propias tiene.</summary>
    void Unify()
    {
        foreach (var w in _doc.Widgets) FillHw(w);
        static int Custom(WidgetSpec w) => new[] { w.Card, w.Warn, w.TextColor, w.CardImage }.Count(v => v is not null);
        foreach (var group in _doc.Widgets.Where(w => Group(w) is not null && w.OwnLook != true).GroupBy(w => Group(w)!).ToList())
        {
            if (_doc.SensorThemes?.ContainsKey(group.Key) != true) Share(group.MaxBy(Custom)!);
            else foreach (var w in group) Join(w);
        }
    }

    void ToggleShared()
    {
        if (_loading || _selected is not { } w) return;
        w.OwnLook = _shared.Checked ? null : true;
        Join(w);
        ShowLook(); _canvas.Invalidate();
    }
    readonly Dictionary<string, Image> _images = [];

    string ImagesDir => Path.Combine(DataDir, "images");

    IEnumerable<Control> LookControls()
    {
        yield return Caption("Colores de este cuadro", 16, 296);
        _shared.CheckedChanged += (_, _) => ToggleShared();
        yield return _shared;
        yield return _move;
        BuildWarnMenu();
        _move.CheckedChanged += (_, _) => { if (_move.Checked) _bgMove.Checked = false; };
        _bgMove.CheckedChanged += (_, _) => { if (_bgMove.Checked) _move.Checked = false; };
        yield return _bgMove;
        _cardMenu.Items.Add("Elegir color…", null, (_, _) => PickOwnColor("card"));
        _cardMenu.Items.Add("Transparente", null, (_, _) => SetCard("transparent"));
        _cardMenu.Items.Add("Color por defecto", null, (_, _) => SetCard(null));
        (string Text, string Key, int X, int Y)[] colors = [("Tarjeta", "card", 16, 344), ("Acento", "accent", 106, 344), ("Aviso", "warn", 196, 344), ("Texto", "text", 16, 376)];
        foreach (var (text, key, x, y) in colors)
        {
            var b = Btn(text, x, y, 84, () => { if (key is not ("card" or "warn")) PickOwnColor(key); });
            // El selector de Windows no admite opciones nuevas: la tarjeta abre antes un menú.
            if (key == "card") b.Click += (_, _) => _cardMenu.Show(b, 0, b.Height);
            if (key == "warn") b.Click += (_, _) => _warnMenu.Show(b, 0, b.Height);
            _ownColors.Add((b, key));
            yield return b;
        }
        yield return _cardImageBtn = Btn("Imagen de tarjeta", 106, 376, 174, PickCardImage);
        yield return _noCardImageBtn = Btn("Quitar imagen", 16, 408, 268, () => { if (_selected is { } w) { w.CardImage = null; w.ImageX = w.ImageY = w.ImageZoom = null; Share(w); ShowLook(); _canvas.Invalidate(); } });
    }

    static string? OwnColor(WidgetSpec w, string key) => key switch { "card" => w.Card, "accent" => w.Color, "warn" => w.Warn, _ => w.TextColor };

    void ShowLook()
    {
        var w = _selected;
        var on = w is { Type: not "title" };
        foreach (var (button, key) in _ownColors)
        {
            button.Enabled = on || (w is not null && key == "accent"); // un título solo tiene color de letra: el acento
            var hex = w is null ? null : OwnColor(w, key) ?? _doc.Theme[key];
            var c = hex is null || hex == "transparent" ? Look.Paper2 : ColorTranslator.FromHtml(hex);
            button.BackColor = c;
            if (key == "card") button.Text = hex == "transparent" ? "Transparente" : "Tarjeta";
            if (key == "warn") button.Text = w?.WarnAt is double at ? $"Aviso {at:0} %" : "Aviso";
            button.ForeColor = hex is null || hex == "transparent" ? Look.Ink : c.GetBrightness() > 0.55f ? Color.Black : Color.White;
        }
        _cardImageBtn!.Enabled = on;
        _noCardImageBtn!.Enabled = w?.CardImage is not null;
        if (w is not null && FillHw(w)) Join(w);
        var was = _loading; _loading = true;
        _move.Enabled = w?.CardImage is not null;
        if (!_move.Enabled) _move.Checked = false;
        _shared.Enabled = w is not null && Group(w) is not null;
        _shared.Checked = _shared.Enabled && w!.OwnLook != true;
        _loading = was;
    }

    void BuildWarnMenu()
    {
        _warnMenu.Items.Add("Elegir color…", null, (_, _) => PickOwnColor("warn"));
        var percent = new ToolStripMenuItem("Porcentaje de aviso");
        foreach (var p in new[] { 70, 80, 85, 90, 95 }) percent.DropDownItems.Add($"{p} %", null, (_, _) => SetWarnAt(p));
        var other = new ToolStripTextBox { ToolTipText = "Otro porcentaje (1 a 100) y Enter" };
        other.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (int.TryParse(other.Text.Trim().TrimEnd('%'), out var p) && p is >= 1 and <= 100) { SetWarnAt(p); _warnMenu.Close(); }
        };
        percent.DropDownItems.Add(new ToolStripLabel("Otro (Enter):"));
        percent.DropDownItems.Add(other);
        percent.DropDownItems.Add("Sin porcentaje", null, (_, _) => SetWarnAt(null));
        _warnMenu.Items.Add(percent);
    }

    void SetWarnAt(int? percent)
    {
        if (_selected is not { } w) return;
        w.WarnAt = percent;
        FillMax(w);
        Share(w);
        ShowLook(); _canvas.Invalidate();
    }

    // El fondo se mueve igual que la imagen de una tarjeta, medido sobre la pantalla del celular.
    void DragBackground(Point to)
    {
        _doc.BackgroundX = Math.Round(Math.Clamp((_doc.BackgroundX ?? 0) + (to.X - _dragFrom.X) / (double)_canvas.Width, -2, 2), 3);
        _doc.BackgroundY = Math.Round(Math.Clamp((_doc.BackgroundY ?? 0) + (to.Y - _dragFrom.Y) / (double)(MinRows * Cell), -2, 2), 3);
        _dragFrom = to;
        _canvas.Invalidate();
    }

    void SetCard(string? card)
    {
        if (_selected is not { } w) return;
        w.Card = card;
        Share(w);
        ShowLook(); _canvas.Invalidate();
    }

    void PickOwnColor(string key)
    {
        if (_selected is not { } w) return;
        using var dialog = new ColorDialog { Color = ColorTranslator.FromHtml(OwnColor(w, key) ?? _doc.Theme[key]), FullOpen = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var hex = Hex(dialog.Color);
        switch (key)
        {
            case "card": w.Card = hex; break;
            case "accent": w.Color = hex; break;
            case "warn": w.Warn = hex; break;
            default: w.TextColor = hex; break;
        }
        Share(w);
        ShowLook(); _canvas.Invalidate();
    }

    // Mover la imagen: el corrimiento es una fracción del cuadro, así vale igual en la PC y en el celular.
    void DragPicture(WidgetSpec w, Point to)
    {
        var r = Rect(w);
        w.ImageX = Math.Round(Math.Clamp((w.ImageX ?? 0) + (to.X - _dragFrom.X) / r.Width, -2, 2), 3);
        w.ImageY = Math.Round(Math.Clamp((w.ImageY ?? 0) + (to.Y - _dragFrom.Y) / r.Height, -2, 2), 3);
        _dragFrom = to;
        Share(w); _canvas.Invalidate();
    }

    void ZoomPicture(MouseEventArgs e)
    {
        if (_bgMove.Checked)
        {
            _doc.BackgroundZoom = Math.Round(Math.Clamp((_doc.BackgroundZoom ?? 1) * (e.Delta > 0 ? 1.1 : 1 / 1.1), 0.2, 5), 3);
            if (e is HandledMouseEventArgs h) h.Handled = true;
            _canvas.Invalidate();
            return;
        }
        if (!_move.Checked || _selected is not { CardImage: not null } w || !Rect(w).Contains(e.Location)) return;
        w.ImageZoom = Math.Round(Math.Clamp((w.ImageZoom ?? 1) * (e.Delta > 0 ? 1.1 : 1 / 1.1), 0.2, 5), 3);
        if (e is HandledMouseEventArgs handled) handled.Handled = true; // que no se deslice la grilla
        Share(w); _canvas.Invalidate();
    }

    Point _dragFrom;

    static string? AskImage(IWin32Window owner)
    {
        using var dialog = new OpenFileDialog { Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.bmp" };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    void PickCardImage()
    {
        if (_selected is not { } w || AskImage(this) is not { } path) return;
        try
        {
            var bytes = Shrink(path, 800, MaxCardImageBytes);
            var name = Convert.ToHexString(SHA256.HashData(bytes))[..16];
            Directory.CreateDirectory(ImagesDir);
            File.WriteAllBytes(Path.Combine(ImagesDir, name + ".jpg"), bytes);
            w.CardImage = name;
            w.ImageX = w.ImageY = w.ImageZoom = null;
            Share(w);
            _status.Text = "Imagen puesta. Falta enviarla al celular.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            _status.Text = "No pude usar esa imagen.";
        }
        ShowLook(); _canvas.Invalidate();
    }

    void PickBackground()
    {
        if (AskImage(this) is not { } path) return;
        try
        {
            File.WriteAllBytes(BackgroundPath, Shrink(path, 1920, MaxBackgroundBytes));
            _doc.BackgroundX = _doc.BackgroundY = _doc.BackgroundZoom = null;
            LoadBackground();
            _status.Text = "Fondo puesto. Falta enviarlo al celular.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            _status.Text = "No pude usar esa imagen.";
        }
    }

    /// <summary>Un nombre de imagen es el comienzo de su hash: solo hexadecimales, nunca una ruta.</summary>
    static bool SafeImageName(string name) => name.Length is > 0 and <= 64 && name.All(char.IsAsciiHexDigit);

    Image? CardImageOf(WidgetSpec w)
    {
        if (w.CardImage is not { } name || !SafeImageName(name)) return null;
        if (_images.TryGetValue(name, out var cached)) return cached;
        try { return _images[name] = Image.FromStream(new MemoryStream(File.ReadAllBytes(Path.Combine(ImagesDir, name + ".jpg")))); }
        catch (Exception e) when (e is IOException or ArgumentException) { return null; }
    }

    /// <summary>Las imágenes de tarjeta que usa el diseño, para que viajen dentro del archivo.</summary>
    Dictionary<string, string>? UsedImages()
    {
        var used = new Dictionary<string, string>();
        foreach (var name in _doc.Widgets.Select(w => w.CardImage).OfType<string>().Where(SafeImageName).Distinct())
        {
            var path = Path.Combine(ImagesDir, name + ".jpg");
            if (File.Exists(path)) used[name] = Convert.ToBase64String(File.ReadAllBytes(path));
        }
        return used.Count == 0 ? null : used;
    }

}
