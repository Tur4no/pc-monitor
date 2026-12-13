using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// La lista del modo simplificado tal como la ve el celular: un título por componente en su color, el nombre, el valor
/// y una barra fina. El título tiene al lado el selector de color de su grupo. Cada fila tiene una X para quitarla, se ordena arrastrándola y se renombra con un clic en el nombre.
/// </summary>
sealed class RowsList : Panel, IMessageFilter
{
    /// <summary>Una línea: un título (Heading) o una fila (Id, Name, Kind, Unit).</summary>
    public sealed record Line(string? Heading, Color Tint, string? Id, string Name, string Kind, string Unit);

    /// <summary>Se dispara con (fila de origen, fila de destino), contando solo las filas.</summary>
    public event Action<int, int>? Moved;
    public event Action<int>? Removed;
    public event Action<string, string>? Renamed;
    /// <summary>Se tocó el selector de color de un grupo: llega el id del componente.</summary>
    public event Action<string>? Colored;

    /// <summary>Dibuja la imagen de fondo del celular; null = color liso.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Action<Graphics, Rectangle>? Backdrop { get; set; }

    List<Line> _lines = [];
    Dictionary<string, SensorDto> _values = [];
    readonly List<Rectangle> _rects = [];
    readonly List<(Rectangle Box, string Group)> _swatches = [];
    int _drag = -1, _dropAt = -1;
    bool _moved, _nameClick;
    Point _down;
    TextBox? _edit;
    string? _editId; // sensor del nombre que se está editando

    public RowsList()
    {
        DoubleBuffered = true; ResizeRedraw = true; BackColor = Look.Paper3;
        Resize += (_, _) => Relayout();
    }

    public void SetLines(List<Line> lines, Dictionary<string, SensorDto> values)
    {
        _lines = lines; _values = values;
        Relayout();
    }

    /// <summary>Solo cambian los valores (cada segundo); la lista no se vuelve a armar.</summary>
    public void SetValues(Dictionary<string, SensorDto> values) { _values = values; Invalidate(); }

    void Relayout()
    {
        _rects.Clear();
        var y = 4;
        foreach (var line in _lines)
        {
            if (line.Heading is not null) { _rects.Add(new Rectangle(0, y, Width, 30)); y += 30; }
            else { _rects.Add(new Rectangle(0, y, Width, 50)); y += 54; }
        }
        var h = Math.Max(y + 4, 60);
        if (Height != h) Height = h;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Backdrop?.Invoke(g, ClientRectangle);
        _swatches.Clear();
        using var nameFont = Look.Face(11f); using var headFont = Look.Face(10.5f, FontStyle.Bold);
        using var monoFont = Look.MonoFace(12f); using var xFont = Look.Face(10f);
        using var card = new SolidBrush(Color.FromArgb(Backdrop is null ? 255 : 200, Look.Paper2)); using var track = new SolidBrush(Look.Rule); // con imagen, la tarjeta la deja ver
        using var ink = new SolidBrush(Look.Ink); using var muted = new SolidBrush(Look.Muted);
        var left = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        for (var i = 0; i < _lines.Count && i < _rects.Count; i++)
        {
            var line = _lines[i]; var r = _rects[i];
            using var tint = new SolidBrush(line.Tint);
            if (line.Heading is not null)
            {
                g.DrawString(line.Heading, headFont, tint, new RectangleF(r.X + 4, r.Y, r.Width - 40, r.Height), left);
                var box = new Rectangle(r.X + 12 + (int)Math.Min(g.MeasureString(line.Heading, headFont).Width, r.Width - 40), r.Y + 6, 18, 18);
                using var edge = new Pen(Look.Ink);
                g.FillRectangle(tint, box); g.DrawRectangle(edge, box);
                _swatches.Add((box, line.Id!));
                continue;
            }

            g.FillRectangle(card, r);
            _values.TryGetValue(line.Id!, out var s);
            g.DrawString(line.Name, nameFont, ink, new RectangleF(r.X + 14, r.Y + 4, r.Width - 260, 24), left);
            var hasValue = s?.Value is not null;
            var text = hasValue ? $"{s!.Value:0.#} {s.Unit}".Trim() : "sin dato";
            g.DrawString(text, monoFont, hasValue ? tint : muted, new RectangleF(r.Right - 260, r.Y + 4, 190, 24), right);
            g.FillRectangle(track, r.X + 14, r.Bottom - 12, r.Width - 60, 3);
            if (hasValue && (line.Unit == "%" || line.Kind == "temperature"))
                g.FillRectangle(tint, r.X + 14, r.Bottom - 12, (int)((r.Width - 60) * Math.Clamp(s!.Value!.Value / 100, 0, 1)), 3);
            g.DrawString("✕", xFont, muted, RemoveRect(i), center);
        }
        if (_moved && _dropAt >= 0 && _rects.Count > 0)
        {
            using var pen = new Pen(Look.Cool, 3);
            var y = _dropAt < _rects.Count ? _rects[_dropAt].Y - 2 : _rects[^1].Bottom + 2;
            g.DrawLine(pen, 0, y, Width, y);
        }
    }

    Rectangle RemoveRect(int i) { var r = _rects[i]; return new Rectangle(r.Right - 36, r.Y, 36, r.Height); }
    Rectangle NameRect(int i) { var r = _rects[i]; return new Rectangle(r.X + 14, r.Y + 4, r.Width - 260, 24); }

    int LineAt(Point p)
    {
        for (var i = 0; i < _rects.Count; i++) if (_rects[i].Contains(p)) return i;
        return -1;
    }

    /// <summary>Cuántas filas (no títulos) hay antes de la línea i.</summary>
    int RowsBefore(int i)
    {
        var n = 0;
        for (var k = 0; k < i && k < _lines.Count; k++) if (_lines[k].Heading is null) n++;
        return n;
    }

    /// <summary>La línea antes de la que se suelta el arrastre, según la mitad de la fila donde está el puntero.</summary>
    int DropIndex(int y)
    {
        for (var i = 0; i < _rects.Count; i++) if (y < _rects[i].Y + _rects[i].Height / 2) return i;
        return _lines.Count;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _edit is not null) return;
        foreach (var (box, group) in _swatches)
            if (box.Contains(e.Location)) { Colored?.Invoke(group); return; }
        var i = LineAt(e.Location);
        if (i < 0 || _lines[i].Heading is not null) return;
        if (RemoveRect(i).Contains(e.Location)) { Removed?.Invoke(RowsBefore(i)); return; }
        _drag = i; _down = e.Location; _moved = false; _nameClick = NameRect(i).Contains(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag < 0) return;
        if (!_moved)
        {
            if (Math.Abs(e.Y - _down.Y) < 5) return;
            _moved = true; Cursor = Cursors.SizeAll;
        }
        _dropAt = DropIndex(e.Location.Y);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag < 0) return;
        var from = _drag; var moved = _moved; var nameClick = _nameClick; var drop = _dropAt;
        _drag = -1; _moved = false; _dropAt = -1; Cursor = Cursors.Default;
        if (moved)
        {
            var fromRow = RowsBefore(from);
            var before = RowsBefore(drop);
            var to = fromRow < before ? before - 1 : before;
            if (to != fromRow) Moved?.Invoke(fromRow, to);
            Invalidate();
            return;
        }
        if (nameClick && _lines[from].Id is { } id) StartRename(from, id);
    }

    void StartRename(int i, string id)
    {
        if (_editId is { } prev) Commit(prev); // otro nombre en edición: se confirma antes de empezar este
        _edit = new TextBox { Bounds = NameRect(i), BorderStyle = BorderStyle.FixedSingle, BackColor = Look.Paper3, ForeColor = Look.Ink, Font = Look.Face(11f), Text = _lines[i].Name };
        _edit.KeyDown += (_, k) =>
        {
            if (k.KeyCode == Keys.Enter) { k.SuppressKeyPress = true; Commit(id); }
            else if (k.KeyCode == Keys.Escape) { k.SuppressKeyPress = true; EndEdit(); }
        };
        _edit.Leave += (_, _) => Commit(id);
        Controls.Add(_edit);
        _editId = id;
        Application.AddMessageFilter(this);
        _edit.Focus(); _edit.SelectAll();
    }

    /// <summary>Un clic en cualquier otro lugar confirma el nombre: un panel vacío no le quita el foco al cuadro de texto.</summary>
    public bool PreFilterMessage(ref Message m)
    {
        const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204;
        if ((m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN) && _edit is not null && m.HWnd != _edit.Handle && _editId is { } id)
            BeginInvoke(new Action(() => Commit(id))); // después del clic, así el mensaje sigue su curso
        return false;
    }

    /// <summary>Guarda el nombre nuevo. Vacío = volver al nombre que trae el sensor.</summary>
    void Commit(string id)
    {
        if (_edit is not { } e) return;
        var text = e.Text.Trim();
        EndEdit();
        Renamed?.Invoke(id, text);
    }

    void EndEdit()
    {
        if (_edit is not { } e) return;
        _edit = null; _editId = null;
        Application.RemoveMessageFilter(this);
        Controls.Remove(e);
        e.Dispose();
    }
}
