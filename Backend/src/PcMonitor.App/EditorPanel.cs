using System.Text.Json;
using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// Editor de la pantalla del celular (la pestaña "Pantalla" de la ventana principal). Arriba, una paleta de relojes,
/// medidores, gráficos y cuadros; abajo, una grilla con la forma del celular (vertical u horizontal). Se arrastra un
/// cuadro a la grilla, se mueve y se estira con el mouse, y se le asigna lo que mide arrastrando un sensor encima.
/// "Enviar al celular" guarda layout.json y el servidor lo manda. La grilla y el arrastre están en EditorCanvas.cs.
/// </summary>
sealed partial class EditorPanel : UserControl
{
    sealed record SensorRef(string Hw, SensorDto Sensor);
    sealed class Surface : Panel { public Surface() { DoubleBuffered = true; ResizeRedraw = true; } }

    const int Thumb = 62, PaletteTop = 8, PaletteW = 264; // Thumb: cuadros en la vista "Todos" (dos por fila); PaletteW: ancho de la paleta útil

    static int Col(WidgetSpec w) => w.Col ?? 0;
    static int Row(WidgetSpec w) => w.Row ?? 0;
    static int Wd(WidgetSpec w) => w.W ?? 1;
    static int Ht(WidgetSpec w) => w.H ?? 1;
    bool UsesSensor(WidgetSpec w) => EditorPalette.UsesSensor(w) && ModelFor(w)?.Group != "Relojes"; // un reloj propio no lleva sensor

    // Vertical: 4 columnas. Horizontal: 8 columnas (la pantalla es el doble de ancha que de alta).
    bool Landscape => _doc.Orientation == "landscape";
    const int Fine = 2; // cada medida de instrumento y de paleta son dos celdas
    int Cols => Landscape ? 16 : 10;
    int _cell = 80;
    int Cell => _cell; // la fija ApplyMetrics según el ancho del editor
    int MinRows => Landscape ? 8 : 20;

    readonly string _layoutPath;
    readonly Func<IReadOnlyList<HardwareDto>> _read;
    readonly Action _chooseSensors;
    readonly Dictionary<WidgetSpec, List<Queue<double>>> _history = []; // una historia por sensor del gráfico (el principal, primero)
    readonly List<(Rectangle Rect, PaletteItem Item)> _slots = [];
    readonly List<(string Name, int Y)> _groupLabels = [];
    readonly Surface _paletteBar = new() { Location = new Point(0, 40), Size = new Size(280, 236) };
    // Elige qué sección de la paleta se ve. "Todos" muestra las cuatro juntas, chicas; una sección sola se ve grande.
    readonly FlatCombo _section = new() { Location = new Point(8, 8), Size = new Size(280, 26) };
    // El sensor del cuadro elegido se elige acá, en un desplegable con el componente y el sensor (no hay lista aparte).
    readonly FlatCombo _sensorBox = new() { Location = new Point(16, 118), Size = new Size(268, 26) };
    // Sumar más sensores a un gráfico: cada elección agrega una línea más (la misma lista que el desplegable de arriba).
    readonly FlatCombo _extraBox = new() { Location = new Point(16, 170), Size = new Size(268, 26) };
    // Un sensor extra por fila: su desplegable (se puede cambiar) y una X al lado para quitarlo. Debajo de "Sumar otro sensor".
    sealed class ExtraRow { public required FlatCombo Box; public required Button X; public required string Id; }
    readonly List<ExtraRow> _extraRows = [];
    readonly Panel _extraPanel = new() { Location = new Point(16, 200), Size = new Size(268, 0) };
    readonly Dictionary<Control, int> _baseTop = []; // lo que está debajo de las filas extra se corre según cuántas haya
    readonly Label _sumarLabel = new() { Text = "Sumar otro sensor (gráficos)", Location = new Point(16, 150), AutoSize = true, ForeColor = Look.Muted };
    readonly Label[] _themeHex = new Label[1];
    const int ExtraRowH = 30, SumarBlockH = 86; // SumarBlockH: de "Sumar otro sensor" (150) a lo que sigue (236)
    string _sensorSig = "";
    sealed record SensorChoice(string Text, SensorRef? Ref) { public override string ToString() => Text; }
    readonly Panel _host = new() { Dock = DockStyle.Fill, AutoScroll = true };
    readonly Surface _canvas = new() { Location = new Point(12, 12), AllowDrop = true };
    readonly Panel _props = new() { Dock = DockStyle.Right, Width = 300 };
    readonly Label _what = new() { Location = new Point(16, 40), Size = new Size(268, 56) };
    readonly TextBox _label = new();
    readonly TextBox _max = new() { Text = "0" };
    readonly FlatCombo _orient = new() { Location = new Point(12, 14), Size = new Size(120, 26) };
    readonly FlatCombo _modeBox = new() { Location = new Point(140, 14), Size = new Size(140, 26) };
    readonly Label _status = new() { Location = new Point(14, 330), Size = new Size(320, 60) };
    readonly Button[] _themeButtons = new Button[1];
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    static readonly string[] ThemeNames = ["Fondo"];

    LayoutDoc _doc;
    IReadOnlyList<HardwareDto> _live = [];
    object? _payload; // lo que se está arrastrando: un PaletteItem o un SensorRef (el arrastre en sí lleva solo un texto)
    WidgetSpec? _selected, _hover;
    (int Col, int Row, int W, int H)? _ghost;
    bool _ghostOk, _loading;
    int _mode, _grabX, _grabY; // _mode: 0 nada, 1 mover, 2 cambiar tamaño

    public Action? ViewOnPc;

    public EditorPanel(string layoutPath, Func<IReadOnlyList<HardwareDto>> read, Action chooseSensors, Action<string, string> rename)
    {
        _layoutPath = layoutPath; _read = read; _chooseSensors = chooseSensors; _rename = rename;
        _doc = Open(layoutPath);

        ReloadModels();
        LoadBackground();
        _section.SelectedIndexChanged += (_, _) => { if (!_loading) { BuildPalette(); _paletteBar.Invalidate(); } };
        _paletteBar.Paint += (_, e) => DrawPalette(e.Graphics);
        _paletteBar.MouseDown += (_, e) =>
        {
            foreach (var (rect, item) in _slots)
                if (rect.Contains(e.Location)) { _payload = item; _paletteBar.DoDragDrop("pcmonitor", DragDropEffects.Copy); _payload = null; return; }
        };

        _sensorBox.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _selected is not { } w || _sensorBox.SelectedItem is not SensorChoice c) return;
            if (c.Ref is { } r) Assign(w, r); else ClearSensor(w);
            _canvas.Invalidate();
            ShowSelected();
        };

        _extraBox.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _selected is not { } w || _extraBox.SelectedItem is not SensorChoice { Ref: { } r }) return;
            w.Ids ??= new List<string>();
            if (r.Sensor.Id != w.Id && !w.Ids.Contains(r.Sensor.Id)) w.Ids.Add(r.Sensor.Id);
            _extraBox.SelectedIndex = 0; // vuelve a "Ninguno": se suma un sensor por vez
            ShowSelected(); _canvas.Invalidate();
        };

        _canvas.Paint += (_, e) => DrawCanvas(e.Graphics);
        _canvas.MouseDown += (_, e) => CanvasDown(e);
        _canvas.MouseWheel += (_, e) => ZoomPicture(e);
        _canvas.MouseMove += (_, e) => CanvasMove(e);
        _canvas.MouseUp += (_, _) => { _mode = 0; FitCanvas(); };
        _canvas.DragEnter += (_, e) => DragOver_(e);
        _canvas.DragOver += (_, e) => DragOver_(e);
        _canvas.DragLeave += (_, _) => { _ghost = null; _hover = null; _canvas.Invalidate(); };
        _canvas.DragDrop += (_, e) => Drop(e);
        _orient.Items.AddRange(new object[] { "Vertical", "Horizontal" });
        _orient.SelectedIndexChanged += (_, _) => { if (!_loading) SetOrientation(_orient.SelectedIndex == 1 ? "landscape" : "portrait"); };
        _max.TextChanged += (_, _) =>
        {
            if (_selected is not { } w || _loading) return;
            w.Max = double.TryParse(_max.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var m) && m > 0 ? m : null;
            _canvas.Invalidate();
        };
        _label.TextChanged += (_, _) => EditLabel();

        _modeBox.Items.AddRange(new object[] { "Instrumentos", "Simplificado" });
        _modeBox.SelectedIndexChanged += (_, _) => { if (_loading) return; _doc.Mode = _modeBox.SelectedIndex == 1 ? "rows" : "tiles"; ApplyMode(); };
        _host.Resize += (_, _) => ApplyMetrics();

        // Arriba: la barra de herramientas (orientación, modo, skin de la app, enviar). Izquierda: elementos y sensores. Derecha: el cuadro elegido.
        var send = Btn("Enviar al celular", 584, 10, 170, Send, 32);
        var bar = _bar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Look.Paper3 };
        bar.Controls.AddRange([_orient, _modeBox, send, Btn("Ver en PC", 764, 10, 130, () => ViewOnPc?.Invoke(), 32)]);

        _props.Controls.AddRange([
            new Label { Text = "Cuadro elegido", Font = Look.Face(11f, FontStyle.Bold), Location = new Point(16, 12), Size = new Size(268, 24) }, _what,
            Caption("Sensor que mide", 16, 98), _sensorBox,
            _sumarLabel, _extraBox,
            _extraPanel,
            Caption("Texto o etiqueta", 16, 236), Boxed.Wrap(_label, new Point(16, 256), 160), Caption("Máximo (0 = auto)", 186, 236), Boxed.Wrap(_max, new Point(186, 256), 98),
            .. LookControls(),
            Btn("Quitar cuadro", 16, 494, 268, Remove),
            Caption("Fondo de pantalla", 16, 536),
            Btn("Imagen de fondo", 106, 558, 110, PickBackground, 34), Btn("Quitar", 222, 558, 62, RemoveBackground, 34),
            new Label { Text = "Arrastrá un elemento de la izquierda al celular, elegí el sensor que mide y estiralo desde la esquina. Suprimir lo quita.", Location = new Point(16, 642), Size = new Size(268, 70), ForeColor = Look.Muted },
            _status,
        ]);
        _status.Location = new Point(16, 718); _status.Size = new Size(268, 60); _status.ForeColor = Look.Muted;
        for (var i = 0; i < _themeButtons.Length; i++)
        {
            var key = LayoutDoc.ThemeKeys[i];
            var x = 16; var y = 558;
            var b = Btn(ThemeNames[i], x, y, 84, () => PickColor(key), 34);
            b.Font = new Font(Font.FontFamily, 8.5f);
            _props.Controls.Add(_themeButtons[i] = b);
            _props.Controls.Add(_themeHex[i] = new Label { Location = new Point(x, y + 36), Size = new Size(84, 16), ForeColor = Look.Muted, Font = new Font(Font.FontFamily, 7.5f), TextAlign = ContentAlignment.MiddleCenter });
        }
        foreach (Control c in _props.Controls) if (c.Top >= 236) _baseTop[c] = c.Top;
        _props.AutoScroll = true; // con varios sensores extra, lo de abajo se corre y el panel se desplaza

        // Izquierda: solo los elementos para arrastrar al celular. Los sensores se eligen en el desplegable del cuadro.
        _palette.Controls.AddRange([_section, _paletteBar]);
        BuildRows();

        Controls.AddRange([_host, _rowsPanel, _palette, _props, bar]);
        _host.Controls.Add(_canvas);
        Look.Apply(this);
        Look.Primary(send);
        _paletteBar.BackColor = Look.Paper3; _host.BackColor = Look.Paper3; bar.BackColor = Look.Paper3;

        ReloadSensors();
        ApplyDoc();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Disposed += (_, _) => _timer.Dispose();
    }

    /// <summary>Vuelve a leer los sensores elegidos (al abrir el editor y cada vez que termina el asistente de sensores).</summary>
    public void ReloadSensors()
    {
        _live = _read();
        RefreshSensorBox(true);
        if (_doc.Mode == "rows") RebuildRows();
        _canvas.Invalidate();
    }

    /// <summary>
    /// Arma el desplegable con "Componente · Sensor" de todos los sensores elegidos. Se rearma solo si cambia la lista
    /// (no en cada lectura), así no se cierra mientras lo tenés abierto.
    /// </summary>
    void RefreshSensorBox(bool force = false)
    {
        var sig = string.Join("|", _live.SelectMany(h => h.Sensors.Select(s => s.Id)));
        if (!force && sig == _sensorSig) return;
        _sensorSig = sig;
        var keep = (_sensorBox.SelectedItem as SensorChoice)?.Ref?.Sensor.Id;
        _loading = true;
        _sensorBox.Items.Clear();
        _sensorBox.Items.Add(new SensorChoice("Ninguno", null));
        foreach (var h in _live)
            foreach (var s in h.Sensors)
                _sensorBox.Items.Add(new SensorChoice($"{h.Name} · {SensorNames.Es(s.Name)}", new SensorRef(h.Kind, s)));
        _sensorBox.SelectedIndex = Math.Max(0, _sensorBox.Items.Cast<SensorChoice>().ToList().FindIndex(c => c.Ref?.Sensor.Id == keep));
        _extraBox.Items.Clear(); _extraBox.Items.AddRange(_sensorBox.Items); _extraBox.SelectedIndex = 0;
        foreach (var row in _extraRows) FillChoices(row.Box, row.Id);
        _loading = false;
    }

    /// <summary>Una fila por sensor extra del gráfico: desplegable para cambiarlo y X para quitarlo.</summary>
    void RebuildExtraRows(WidgetSpec? w)
    {
        var was = _loading; _loading = true;
        foreach (var row in _extraRows) { _extraPanel.Controls.Remove(row.Box); _extraPanel.Controls.Remove(row.X); } // sin Dispose: se llama desde su propio evento
        _extraRows.Clear();
        if (w is { Type: "chart", Ids: { Count: > 0 } ids })
            for (var i = 0; i < ids.Count; i++) AddExtraRow(w, ids[i], i);
        var h = _extraRows.Count * ExtraRowH;
        var chart = w is { Type: "chart" };
        _sumarLabel.Visible = _extraBox.Visible = _extraPanel.Visible = chart; // sin gráfico no aparece el bloque de sumar
        h = chart ? h : 0;
        _extraPanel.Size = new Size(268, h);
        var dy = chart ? h : -SumarBlockH; // lo que está debajo sube cuando el bloque no está
        foreach (var (c, top) in _baseTop) c.Top = top + dy;
        _loading = was;
    }

    void AddExtraRow(WidgetSpec w, string id, int index)
    {
        var row = new ExtraRow { Box = new FlatCombo { Location = new Point(0, index * ExtraRowH), Size = new Size(236, 26) }, X = null!, Id = id };
        row.X = Btn("X", 240, index * ExtraRowH, 26, () => { w.Ids?.Remove(row.Id); RebuildExtraRows(w); _canvas.Invalidate(); }, 26);
        FillChoices(row.Box, id);
        row.Box.SelectedIndexChanged += (_, _) => PickExtra(w, row);
        _extraRows.Add(row);
        _extraPanel.Controls.Add(row.Box); _extraPanel.Controls.Add(row.X);
    }

    /// <summary>Cambia el sensor de una fila. Un sensor que ya está en el cuadro no se repite: la fila vuelve a su valor.</summary>
    void PickExtra(WidgetSpec w, ExtraRow row)
    {
        if (_loading || row.Box.SelectedItem is not SensorChoice { Ref: { } r } || w.Ids is null) return;
        var i = w.Ids.IndexOf(row.Id);
        if (i < 0) return;
        if (r.Sensor.Id == w.Id || w.Ids.Contains(r.Sensor.Id)) { RebuildExtraRows(w); return; }
        w.Ids[i] = r.Sensor.Id; row.Id = r.Sensor.Id;
        _history.Remove(w); // la historia del gráfico era de otro sensor
        _canvas.Invalidate();
    }

    void FillChoices(FlatCombo box, string id)
    {
        var was = _loading; _loading = true;
        box.Items.Clear();
        box.Items.AddRange(_sensorBox.Items.Cast<object>().Skip(1).ToArray()); // sin "Ninguno": para quitar la fila está la X
        var at = box.Items.Cast<SensorChoice>().ToList().FindIndex(c => c.Ref?.Sensor.Id == id);
        if (at < 0) { box.Items.Insert(0, new SensorChoice($"{id} (sin datos)", null)); at = 0; }
        box.SelectedIndex = at;
        _loading = was;
    }

    /// <summary>Lo que se muestra en el desplegable para el cuadro elegido: su sensor, o "Ninguno".</summary>
    void SyncSensorBox(WidgetSpec? w)
    {
        _sensorBox.Enabled = w is not null && UsesSensor(w);
        if (w is null || !UsesSensor(w)) return;
        var i = _sensorBox.Items.Cast<SensorChoice>().ToList().FindIndex(c => c.Ref?.Sensor.Id == w.Id);
        _sensorBox.SelectedIndex = i < 0 ? 0 : i;
    }

    /// <summary>Quita el sensor de un cuadro (vuelve a "Ninguno").</summary>
    static void ClearSensor(WidgetSpec w) { w.Id = null; w.Hw = null; w.Name = null; w.Kind = null; }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Delete && _selected is not null && ActiveControl is not (TextBox or NumericUpDown or ComboBox)) { Remove(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    static LayoutDoc Open(string path)
    {
        try
        {
            if (!File.Exists(path)) return new LayoutDoc();
            var doc = LayoutDoc.FromJson(File.ReadAllText(path));
            doc.Background = null; doc.Images = null; // viven en background.jpg e images\; Send los vuelve a poner
            Migrate(doc);
            return doc;
        }
        catch (Exception e) when (e is IOException or JsonException) { return new LayoutDoc(); }
    }

    /// <summary>Un diseño viejo (widgets apilados, sin lugar en la grilla) se acomoda uno debajo del otro con el tamaño de su variante.</summary>
    static void Migrate(LayoutDoc d)
    {
        d.Widgets.RemoveAll(w => !EditorPalette.Types.Contains(w.Type));
        // Un diseño vertical de 4 columnas pasa a la grilla con laterales: todo se corre una columna.
        var portrait = d.Orientation != "landscape";
        if (portrait && d.Fine != true && d.Sides != true) { foreach (var w in d.Widgets) w.Col += 1; d.Sides = true; }
        d.Refine();
        var row = d.Widgets.Where(w => w.Col is not null).Select(w => Row(w) + Ht(w)).DefaultIfEmpty(0).Max();
        foreach (var w in d.Widgets.Where(w => w.Col is null))
        {
            var item = EditorPalette.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Type == w.Type);
            w.Style ??= item?.Style; w.W = Fine * (item?.W ?? 2); w.H = Fine * (item?.H ?? 1); w.Col = portrait ? 1 : 0; w.Row = row; row += w.H.Value;
        }
    }

    static Label Caption(string text, int x, int y) => new() { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Look.Muted };

    static Button Btn(string text, int x, int y, int w, Action click, int h = 28)
    {
        var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, h) };
        b.Click += (_, _) => click();
        return b;
    }

    // ---- paleta ----

    void BuildPalette()
    {
        // Columna de 280 px (la barra de desplazamiento ocupa el resto de la paleta de 300). Con "Todos", cuadros chicos en
        // filas de dos; con una sección, un cuadro por fila a lo ancho, con la escala más grande que entre en la paleta.
        _slots.Clear(); _groupLabels.Clear();
        var section = _section.SelectedItem as string;
        var one = section is not null && section != "Todos";
        var y = PaletteTop;
        foreach (var (group, items) in Groups().Where(g => !one || g.Group == section))
        {
            _groupLabels.Add((group, y)); y += 24;
            var cell = one ? Math.Min(100, PaletteW / items.Max(i => i.W)) : Thumb;
            int x = 8, rowH = 0;
            foreach (var item in items)
            {
                int w = item.W * cell, h = item.H * cell, slot = one ? w : Math.Max(w, 76);
                if (x + slot > 280 && x > 8) { x = 8; y += rowH + 20; rowH = 0; }
                _slots.Add((new Rectangle(x, y, w, h), item));
                x += slot + 8; rowH = Math.Max(rowH, h);
            }
            y += rowH + 26;
        }
        _paletteBar.Height = y;
    }

    void DrawPalette(Graphics g)
    {
        var theme = LayoutDoc.DefaultTheme();
        var demo = new TilePainter.Sample(62, "%", false, false, Enumerable.Range(0, 30).Select(i => 50 + 30 * Math.Sin(i / 4.0)).ToList());
        using var small = Look.Face(8f); using var group = Look.Face(9.5f, FontStyle.Bold);
        using var light = new SolidBrush(Look.Muted); using var ink = new SolidBrush(Look.Ink);
        foreach (var (name, y) in _groupLabels) g.DrawString(name, group, ink, 8, y);
        foreach (var (rect, item) in _slots)
        {
            var spec = new WidgetSpec { Type = item.Type, Style = item.Style, Label = item.Caption, Text = item.Text, Points = 30 };
            TilePainter.Paint(g, spec, rect, demo, theme, ModelFor(spec));
            g.DrawString(item.Caption, small, light, rect.X, rect.Bottom + 1);
        }
    }

    // ---- panel de propiedades ----

    void Select(WidgetSpec? w) { _selected = w; ShowSelected(); _canvas.Invalidate(); if (w is not null) FitWindow(); }

    /// <summary>Al elegir un cuadro, la ventana crece (nunca se achica sola) hasta que se vea entero el panel de propiedades.</summary>
    void FitWindow()
    {
        if (FindForm() is not { IsHandleCreated: true } f || f.WindowState != FormWindowState.Normal) return;
        var need = _props.Controls.Cast<Control>().Where(c => c.Visible).Max(c => c.Bottom) + 16 + 52;
        var area = Screen.FromControl(f).WorkingArea;
        var size = new Size(Math.Min(Math.Max(f.ClientSize.Width, 1280), area.Width), Math.Min(Math.Max(f.ClientSize.Height, need), area.Height));
        if (size != f.ClientSize) f.ClientSize = size;
    }

    void Refresh_()
    {
        for (var i = 0; i < _themeButtons.Length; i++)
        {
            var c = ColorTranslator.FromHtml(_doc.Theme[LayoutDoc.ThemeKeys[i]]);
            _themeButtons[i].BackColor = c;
            _themeButtons[i].ForeColor = c.GetBrightness() > 0.55f ? Color.Black : Color.White;
            _themeHex[i].Text = _doc.Theme[LayoutDoc.ThemeKeys[i]];
        }
        ShowSelected();
        _canvas.Invalidate();
    }

    void ShowSelected()
    {
        _loading = true;
        var w = _selected;
        var caption = w is null ? "" : Groups().SelectMany(g => g.Items).FirstOrDefault(i => i.Type == w.Type && i.Style == w.Style)?.Caption ?? w.Type;
        _what.Text = w is null ? "Ningún cuadro elegido. Hacé clic en uno del celular."
            : $"{caption}\r\n" + (!UsesSensor(w) ? "Este cuadro no usa sensor." : w.Name is null ? "Sensor: ninguno. Arrastrá uno de la lista." : $"Sensor: {SensorNames.Es(w.Name)} [{w.Kind}]") + (w.Ids is { Count: > 0 } extra ? $"\r\n+ {extra.Count} sensor(es) extra" : "");
        SyncSensorBox(w);
        RebuildExtraRows(w);
        _extraBox.Enabled = w is { Type: "chart" };
        _label.Enabled = w is { Type: not "clock" };
        _label.Text = w is null ? "" : (w.Type == "title" ? w.Text : w.Label) ?? "";
        _max.Enabled = w is not null && EditorPalette.UsesMax(w) && UsesSensor(w);
        _max.Text = (w?.Max ?? 0).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        ShowLook();
        _loading = false;
    }

    void EditLabel()
    {
        if (_loading || _selected is not { } w) return;
        if (w.Type == "title") w.Text = _label.Text; else w.Label = _label.Text;
        _canvas.Invalidate();
    }

    void Remove()
    {
        if (_selected is not { } w) return;
        _doc.Widgets.Remove(w); _history.Remove(w);
        Select(null); FitCanvas();
    }

    static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    void PickColor(string key)
    {
        using var dialog = new ColorDialog { Color = ColorTranslator.FromHtml(_doc.Theme[key]), FullOpen = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _doc.Theme[key] = Hex(dialog.Color);
        Refresh_();
    }


    Panel _bar = null!;

    /// <summary>MainWindow pone acá el desplegable de la skin de la app.</summary>
    public void AddToBar(params Control[] controls) => _bar.Controls.AddRange(controls);

    /// <summary>El diseño en edición, enviado o no: pasa a la ventana nueva al cambiar de skin.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public LayoutDoc Doc { get => _doc; set { _doc = value; ApplyDoc(); } }

    void Tick()
    {
        if (!Visible && !PreviewOpen) return; // en la bandeja o en otra pestaña no hay nada que dibujar
        _live = _read();
        ReloadModels();
        RefreshSensorBox();
        UpdateRowValues();
        foreach (var w in _doc.Widgets.Where(w => w.Type == "chart"))
        {
            if (!_history.TryGetValue(w, out var qs)) _history[w] = qs = [];
            var sensors = SeriesOf(w);
            while (qs.Count > sensors.Count) qs.RemoveAt(qs.Count - 1);
            while (qs.Count < sensors.Count) qs.Add(new Queue<double>());
            for (var i = 0; i < sensors.Count; i++)
            {
                if (sensors[i]?.Value is not double v) continue;
                qs[i].Enqueue(v);
                while (qs[i].Count > (w.Points ?? 60)) qs[i].Dequeue();
            }
        }
        _canvas.Invalidate();
    }
}
