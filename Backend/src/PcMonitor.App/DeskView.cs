using PcMonitor.Protocol;

namespace PcMonitor.App;

// La parte del editor que usa la vista en la PC: el mismo dibujo del celular, sin grilla ni selección.
sealed partial class EditorPanel
{
    /// <summary>Con la vista en la PC abierta los sensores se siguen leyendo aunque el editor no se vea.</summary>
    public bool PreviewOpen;
    public bool IsRows => _doc.Mode == "rows";
    public Color PreviewBack => ColorTranslator.FromHtml(_doc.Theme["bg"]);
    public Size PreviewSize => new(X(Cols), Math.Max(MinRows, _doc.Widgets.Select(w => Row(w) + Ht(w)).DefaultIfEmpty(0).Max()) * Cell);

    public void PaintPreview(Graphics g)
    {
        DrawBackground(g, new Rectangle(0, 0, X(Cols), MinRows * Cell));
        foreach (var w in _doc.Widgets) TilePainter.Paint(g, w, Rect(w), SampleOf(w), _doc.Theme, ModelFor(w), _background is not null, CardImageOf(w));
    }
}

/// <summary>La pantalla del celular en el escritorio: solo un borde fino. Se arrastra desde cualquier punto y se estira
/// desde los bordes; clic derecho para las opciones y doble clic o Esc para volver.</summary>
sealed class DeskView : Form
{
    const int Edge = 8;
    readonly EditorPanel _editor;
    readonly string _file;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly ContextMenuStrip _menu = new();
    Size _before;

    public DeskView(EditorPanel editor, string file, Action quit)
    {
        _editor = editor; _file = file;
        Text = "PC Monitor"; // para Alt+Tab; no hay barra de título
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        DoubleBuffered = ResizeRedraw = true;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        var top = new ToolStripMenuItem("Siempre visible") { CheckOnClick = true };
        top.CheckedChanged += (_, _) => TopMost = top.Checked;
        _menu.Items.Add(top);
        _menu.Items.Add("Volver a PC Monitor", null, (_, _) => Close());
        _menu.Items.Add("Salir", null, (_, _) => quit());

        StartPosition = FormStartPosition.Manual;
        var phone = editor.PreviewSize;
        var area = Screen.PrimaryScreen!.WorkingArea;
        var scale = Math.Min(1f, area.Height * 0.8f / phone.Height);
        var size = new Size((int)(phone.Width * scale), (int)(phone.Height * scale));
        Bounds = new Rectangle(new Point(area.Right - size.Width - 40, area.Top + 40), size);
        Restore(top);
        FormClosing += (_, _) => Save();
        _timer.Tick += (_, _) => Invalidate();
        _timer.Start();
    }

    /// <summary>Vuelve al lugar y tamaño de la última vez, si sigue estando en alguna pantalla.</summary>
    void Restore(ToolStripMenuItem top)
    {
        try
        {
            if (!File.Exists(_file) || File.ReadAllText(_file).Split(',') is not [var x, var y, var w, var h, var t]) return;
            var r = new Rectangle(int.Parse(x), int.Parse(y), int.Parse(w), int.Parse(h));
            if (r.Width < 100 || r.Height < 100 || !Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r))) return;
            Bounds = r;
            top.Checked = t == "1";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException) { }
    }

    void Save()
    {
        try { File.WriteAllText(_file, $"{Left},{Top},{Width},{Height},{(TopMost ? 1 : 0)}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_editor.PreviewBack);
        var phone = _editor.PreviewSize;
        var scale = Math.Min((Width - 4f) / phone.Width, (Height - 4f) / phone.Height);
        var state = g.Save();
        g.TranslateTransform((Width - phone.Width * scale) / 2, (Height - phone.Height * scale) / 2);
        g.ScaleTransform(scale, scale);
        _editor.PaintPreview(g);
        g.Restore(state);
        using var border = new Pen(Color.FromArgb(120, 128, 128, 128), 2);
        g.DrawRectangle(border, 1, 1, Width - 2, Height - 2);
    }

    // Al soltar el borde, la ventana toma la proporción del celular.
    protected override void OnResizeBegin(EventArgs e) { _before = Size; base.OnResizeBegin(e); }
    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        if (Size == _before) return; // solo se movió
        var phone = _editor.PreviewSize;
        if (Width != _before.Width) Height = Width * phone.Height / phone.Width;
        else Width = Height * phone.Width / phone.Height;
    }

    protected override void WndProc(ref Message m)
    {
        const int NcHitTest = 0x84, NcRButtonUp = 0xA5, NcDblClk = 0xA3, Caption = 2;
        if (m.Msg == NcHitTest)
        {
            var p = PointToClient(new Point((short)(long)m.LParam, (short)((long)m.LParam >> 16)));
            int x = p.X < Edge ? 0 : p.X >= Width - Edge ? 2 : 1, y = p.Y < Edge ? 0 : p.Y >= Height - Edge ? 2 : 1;
            // HTTOPLEFT..HTBOTTOMRIGHT; el centro cuenta como barra de título, así se arrastra desde cualquier punto.
            m.Result = (IntPtr)new[] { 13, 12, 14, 10, Caption, 11, 16, 15, 17 }[y * 3 + x];
            return;
        }
        if (m.Msg == NcRButtonUp) { _menu.Show(Cursor.Position); return; }
        if (m.Msg == NcDblClk) { Close(); return; }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _timer.Dispose(); _menu.Dispose(); }
        base.Dispose(disposing);
    }
}
