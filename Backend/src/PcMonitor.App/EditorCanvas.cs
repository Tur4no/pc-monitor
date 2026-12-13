using PcMonitor.Protocol;

namespace PcMonitor.App;

// La grilla con la forma del celular: tamaños, dibujo, mouse y arrastre (parte de EditorPanel).
sealed partial class EditorPanel
{
    /// <summary>Tamaños y posiciones que dependen de la orientación: la grilla, el panel de la derecha y el área que se desliza.</summary>
    void ApplyMetrics()
    {
        _doc.Cols = Cols;
        _doc.Sides = null;
        _doc.Fine = true;
        // La grilla se achica para entrar en el área del editor. El margen deja sitio a la barra de desplazamiento.
        _cell = Math.Clamp((_host.Width - 40) / Cols, 15, Landscape ? 30 : 40);
        _canvas.Width = X(Cols);
        CenterCanvas();
        FitCanvas();
    }

    int X(int col) => col * Cell;
    int ColAt(int x) => Math.Clamp(x / Cell, 0, Cols - 1);

    void CenterCanvas() => _canvas.Left = Math.Max(12, (_host.ClientSize.Width - _canvas.Width) / 2);

    /// <summary>Modo simplificado: se ocultan la grilla, la paleta y el inspector; queda solo la lista de filas.</summary>
    void ApplyMode()
    {
        var rows = _doc.Mode == "rows";
        _host.Visible = !rows; _palette.Visible = !rows; _props.Visible = !rows; _rowsPanel.Visible = rows;
        if (rows) RebuildRows();
        ApplyMetrics();
        _canvas.Invalidate();
    }

    void FitCanvas()
    {
        var rows = _doc.Widgets.Select(w => Row(w) + Ht(w)).DefaultIfEmpty(0).Max();
        _canvas.Height = Math.Max(MinRows, rows + 1) * Cell;
    }

    /// <summary>Muestra el diseño actual en todo el editor (tras abrir el archivo o cargar una skin).</summary>
    void ApplyDoc()
    {
        _loading = true; _orient.SelectedIndex = Landscape ? 1 : 0; _modeBox.SelectedIndex = _doc.Mode == "rows" ? 1 : 0; _loading = false;
        _history.Clear(); _selected = null;
        Unify();
        ApplyMetrics();
        ApplyMode();
        Refresh_();
    }

    void SetOrientation(string o)
    {
        if (_doc.Orientation == o) return;
        _doc.Orientation = o;
        // Al achicar las columnas, los cuadros que no entran se acomodan: se angostan y bajan hasta un lugar libre.
        var placed = new List<WidgetSpec>();
        foreach (var w in _doc.Widgets.OrderBy(Row).ThenBy(Col).ToList())
        {
            w.W = Math.Min(Wd(w), Cols); w.Col = Math.Min(Col(w), Cols - Wd(w));
            while (placed.Any(p => Hit(p, w))) w.Row = Row(w) + 1;
            placed.Add(w);
        }
        ApplyMetrics();
        Refresh_();
    }

    static bool Hit(WidgetSpec a, WidgetSpec b) =>
        Col(a) < Col(b) + Wd(b) && Col(b) < Col(a) + Wd(a) && Row(a) < Row(b) + Ht(b) && Row(b) < Row(a) + Ht(a);

    bool Overlaps(WidgetSpec? self, int c, int r, int w, int h) =>
        _doc.Widgets.Any(o => o != self && c < Col(o) + Wd(o) && Col(o) < c + w && r < Row(o) + Ht(o) && Row(o) < r + h);

    RectangleF Rect(WidgetSpec w) => new(X(Col(w)) + 3, Row(w) * Cell + 3, X(Col(w) + Wd(w)) - X(Col(w)) - 6, Ht(w) * Cell - 6);
    RectangleF Grip(WidgetSpec w) { var r = Rect(w); return new RectangleF(r.Right - 16, r.Bottom - 16, 16, 16); }
    WidgetSpec? WidgetAt(Point p) => _doc.Widgets.LastOrDefault(w => Rect(w).Contains(p));

    /// <summary>El sensor de un cuadro: por su id exacto, o por hardware + nombre en un diseño escrito a mano.</summary>
    SensorDto? Find(WidgetSpec w) => _live.Where(h => w.Id is not null || h.Kind == w.Hw).SelectMany(h => h.Sensors)
        .FirstOrDefault(s => w.Id is not null ? s.Id == w.Id : s.Name == w.Name && (w.Kind is null || s.Kind == w.Kind));

    /// <summary>Los sensores de un cuadro: el principal y, en un gráfico, los extra (en el mismo orden que su historia).</summary>
    List<SensorDto?> SeriesOf(WidgetSpec w) => [Find(w), .. (w.Ids ?? new List<string>()).Select(FindId)];

    SensorDto? FindId(string id) => _live.SelectMany(h => h.Sensors).FirstOrDefault(s => s.Id == id);

    TilePainter.Sample SampleOf(WidgetSpec w)
    {
        var s = Find(w);
        _history.TryGetValue(w, out var qs);
        IReadOnlyCollection<double> history = qs is { Count: > 0 } ? qs[0] : Array.Empty<double>();
        IReadOnlyList<IReadOnlyCollection<double>>? extra = qs is { Count: > 1 } ? qs.Skip(1).ToList() : null;
        return new TilePainter.Sample(s?.Value, s?.Unit ?? w.Unit ?? "", s?.Kind == "temperature", UsesSensor(w) && w.Name is null, history, extra);
    }

    void DrawCanvas(Graphics g)
    {
        Color C(string key) => ColorTranslator.FromHtml(_doc.Theme[key]);
        g.Clear(C("bg"));
        DrawBackground(g, new Rectangle(0, 0, _canvas.Width, MinRows * Cell));
        using var line = new Pen(Color.FromArgb(25, 255, 255, 255));
        for (var i = 1; i < Cols; i++) g.DrawLine(line, X(i), 0, X(i), _canvas.Height);
        for (var j = 1; j * Cell < _canvas.Height; j++) g.DrawLine(line, 0, j * Cell, _canvas.Width, j * Cell);
        if (_canvas.Height > MinRows * Cell)
        {
            using var edge = new Pen(Color.FromArgb(160, 230, 90, 90)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            g.DrawLine(edge, 0, MinRows * Cell, _canvas.Width, MinRows * Cell);
            using var f = new Font("Segoe UI", 7.5f);
            g.DrawString("más abajo: se ve deslizando", f, Brushes.IndianRed, 4, MinRows * Cell + 2);
        }
        foreach (var w in _doc.Widgets) TilePainter.Paint(g, w, Rect(w), SampleOf(w), _doc.Theme, ModelFor(w), _background is not null, CardImageOf(w));
        if (_hover is { } h)
        {
            using var pen = new Pen(Color.White, 2);
            g.DrawRectangle(pen, Rectangle.Round(Rect(h)));
        }
        if (_selected is { } s)
        {
            using var pen = new Pen(Look.Amber, 2);
            g.DrawRectangle(pen, Rectangle.Round(Rect(s)));
            g.FillRectangle(Brushes.White, Grip(s));
        }
        if (_ghost is { } gh)
        {
            var r = new Rectangle(X(gh.Col) + 3, gh.Row * Cell + 3, X(gh.Col + gh.W) - X(gh.Col) - 6, gh.H * Cell - 6);
            using var pen = new Pen(_ghostOk ? Color.LimeGreen : Color.IndianRed, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            g.DrawRectangle(pen, r);
        }
    }

    // ---- mouse y arrastre ----

    void CanvasDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (_bgMove.Checked) { _mode = 4; _dragFrom = e.Location; _canvas.Focus(); return; }
        var hit = WidgetAt(e.Location);
        // Con "Mover imagen" marcado, arrastrar el cuadro elegido corre su imagen y no el cuadro.
        if (_move.Checked && hit is not null && hit == _selected && !Grip(hit).Contains(e.Location)) { _mode = 3; _dragFrom = e.Location; _canvas.Focus(); return; }
        _mode = hit is null ? 0 : hit == _selected && Grip(hit).Contains(e.Location) ? 2 : 1;
        if (hit is not null) { _grabX = ColAt(e.X) - Col(hit); _grabY = e.Y / Cell - Row(hit); }
        Select(hit);
    }

    void CanvasMove(MouseEventArgs e)
    {
        if (_mode == 4 && e.Button == MouseButtons.Left) { DragBackground(e.Location); return; }
        if (_mode == 0 || _selected is not { } w || e.Button != MouseButtons.Left)
        {
            _canvas.Cursor = _selected is { } s && Grip(s).Contains(e.Location) ? Cursors.SizeNWSE : WidgetAt(e.Location) is not null ? Cursors.SizeAll : Cursors.Default;
            return;
        }
        if (_mode == 3) { DragPicture(w, e.Location); return; }
        int cx = ColAt(e.X), cy = Math.Max(0, e.Y / Cell);
        if (_mode == 1)
        {
            int c = Math.Clamp(cx - _grabX, 0, Cols - Wd(w)), r = Math.Max(0, cy - _grabY);
            if (!Overlaps(w, c, r, Wd(w), Ht(w))) { w.Col = c; w.Row = r; }
        }
        else
        {
            int nw = Math.Clamp(cx - Col(w) + 1, 1, Cols - Col(w)), nh = Math.Clamp(cy - Row(w) + 1, 1, 24);
            if (!Overlaps(w, Col(w), Row(w), nw, nh)) { w.W = nw; w.H = nh; }
        }
        FitCanvas(); _canvas.Invalidate();
    }

    void DragOver_(DragEventArgs e)
    {
        var p = _canvas.PointToClient(new Point(e.X, e.Y));
        int cx = ColAt(p.X), cy = Math.Max(0, p.Y / Cell);
        _ghost = null; _hover = null;
        if (_payload is PaletteItem it)
        {
            int iw = Fine * it.W, ih = Fine * it.H, col = Math.Min(cx, Cols - iw);
            _ghost = (col, cy, iw, ih); _ghostOk = !Overlaps(null, col, cy, iw, ih);
            e.Effect = DragDropEffects.Copy;
        }
        else if (_payload is SensorRef) { _hover = WidgetAt(p) is { } w && UsesSensor(w) ? w : null; e.Effect = DragDropEffects.Copy; }
        else e.Effect = DragDropEffects.None;
        _canvas.Invalidate();
    }

    void Drop(DragEventArgs e)
    {
        var p = _canvas.PointToClient(new Point(e.X, e.Y));
        int cx = ColAt(p.X), cy = Math.Max(0, p.Y / Cell);
        _ghost = null; _hover = null;
        if (_payload is PaletteItem it)
        {
            var w = Place(new WidgetSpec { Type = it.Type, Style = it.Style, Text = it.Text, W = Fine * it.W, H = Fine * it.H, Points = it.Type == "chart" ? 60 : null }, cx, cy);
            Select(w);
        }
        else if (_payload is SensorRef sr)
        {
            // Sobre un cuadro lo asigna; sobre un lugar vacío crea una "Cifra grande" con ese sensor.
            var w = WidgetAt(p) ?? Place(new WidgetSpec { Type = "value", Style = "big", W = 2 * Fine, H = Fine }, cx, cy);
            Assign(w, sr);
            Select(w);
        }
        FitCanvas(); _canvas.Invalidate();
    }

    /// <summary>Agrega [w] en la columna pedida; si el lugar está ocupado, baja hasta el primero libre.</summary>
    WidgetSpec Place(WidgetSpec w, int cx, int cy)
    {
        var col = Math.Min(cx, Cols - Wd(w)); var row = cy;
        while (Overlaps(null, col, row, Wd(w), Ht(w))) row++;
        w.Col = col; w.Row = row;
        _doc.Widgets.Add(w);
        return w;
    }

    /// <summary>
    /// Le da un sensor al cuadro. El medidor se acopla a lo que mide: toma de máximo el tope del sensor (100 para un
    /// porcentaje o una temperatura, 3000 para un ventilador…) y un color por componente, que se puede cambiar.
    /// </summary>
    void Assign(WidgetSpec w, SensorRef r)
    {
        if (!UsesSensor(w)) { _status.Text = "Ese cuadro no usa sensor."; return; }
        var old = w.Name;
        var oldEs = old is null ? null : SensorNames.Es(old);
        // Al pasar a otro componente, un cuadro que usa el tema del sensor deja los colores del anterior.
        if (w.Hw is not null && w.Hw != r.Hw && w.OwnLook != true) CopyLook(new WidgetSpec(), w);
        if (w.Kind is not null && w.Kind != r.Sensor.Kind) w.Max = null;
        w.Unit = null;
        w.Id = r.Sensor.Id; w.Hw = r.Hw; w.Name = r.Sensor.Name; w.Kind = r.Sensor.Kind;
        if (string.IsNullOrEmpty(w.Label) || w.Label == old || w.Label == oldEs) w.Label = SensorNames.Es(r.Sensor.Name);
        if (EditorPalette.UsesMax(w)) w.Max ??= EditorPalette.DefaultMax(r.Sensor);
        w.Color ??= EditorPalette.DefaultColor(r.Hw);
        Join(w);
        _history.Remove(w);
    }
}
