namespace PcMonitor.App;

/// <summary>
/// Desplegable oscuro dibujado a mano. El ComboBox de Windows se ve claro con el tema oscuro, con bordes blancos y
/// flechas claras. Tiene la misma API básica que ComboBox (Items, SelectedIndex, SelectedItem, SelectedIndexChanged).
/// </summary>
sealed class FlatCombo : Control
{
    readonly List<object> _items = [];
    readonly ContextMenuStrip _menu = new() { ShowImageMargin = false, Font = Look.Body, Renderer = new ToolStripProfessionalRenderer(new DarkTable()), BackColor = Look.Paper2 };
    int _index = -1;

    public FlatCombo()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = 26; Cursor = Cursors.Hand; BackColor = Look.Paper3; ForeColor = Look.Ink; Font = Look.Body;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public List<object> Items => _items;

    public event EventHandler? SelectedIndexChanged;
    /// <summary>Solo cuando el usuario elige una opción (no cuando se cambia por código).</summary>
    public event EventHandler? Picked;

    /// <summary>El texto de la opción elegida. Si se asigna un texto que no está en la lista, se agrega y queda elegido.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public override string Text
    {
        get => SelectedItem?.ToString() ?? "";
        set
        {
            var i = _items.FindIndex(x => x.ToString() == value);
            if (i < 0) { _items.Add(value); i = _items.Count - 1; }
            SelectedIndex = i;
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _index;
        set
        {
            var v = value >= 0 && value < _items.Count ? value : -1;
            if (v == _index) return;
            _index = v;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem => _index >= 0 ? _items[_index] : null;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _items.Count == 0) return;
        // Un solo menú reutilizado: si se desechara al cerrarse, el clic de la opción caería sobre un objeto ya descartado.
        _menu.Items.Clear();
        for (var i = 0; i < _items.Count; i++)
        {
            var index = i;
            var item = new ToolStripMenuItem(_items[i].ToString() ?? "") { ForeColor = Look.Ink, BackColor = Look.Paper2, Checked = i == _index };
            item.Click += (_, _) => { SelectedIndex = index; Picked?.Invoke(this, EventArgs.Empty); };
            _menu.Items.Add(item);
        }
        _menu.Show(this, new Point(0, Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Look.Frame(e.Graphics, this, Look.Rule);
        var color = Enabled ? Look.Ink : Look.Muted;
        TextRenderer.DrawText(g, SelectedItem?.ToString() ?? "", Font, new Rectangle(8, 0, Width - 30, Height), color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
        using var arrow = new SolidBrush(Look.Muted);
        var cx = Width - 14; var cy = Height / 2;
        g.FillPolygon(arrow, new[] { new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3) });
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    /// <summary>Colores del menú desplegable en el tema oscuro.</summary>
    sealed class DarkTable : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Look.Rule;
        public override Color MenuItemBorder => Look.Rule;
        public override Color MenuBorder => Look.Rule;
        public override Color ToolStripDropDownBackground => Look.Paper2;
        public override Color ImageMarginGradientBegin => Look.Paper2;
        public override Color ImageMarginGradientMiddle => Look.Paper2;
        public override Color ImageMarginGradientEnd => Look.Paper2;
        public override Color MenuItemSelectedGradientBegin => Look.Rule;
        public override Color MenuItemSelectedGradientEnd => Look.Rule;
        public override Color MenuItemPressedGradientBegin => Look.Rule;
        public override Color MenuItemPressedGradientEnd => Look.Rule;
    }
}

/// <summary>Campo de texto con marco propio, para que el borde no quede blanco con el tema oscuro.</summary>
static class Boxed
{
    public static Panel Wrap(TextBox t, Point at, int width)
    {
        var p = new Panel { Location = at, Size = new Size(width, 26), BackColor = Look.Paper3, Padding = new Padding(6, 4, 6, 0) };
        t.BorderStyle = BorderStyle.None; t.Dock = DockStyle.Fill; t.BackColor = Look.Paper3; t.ForeColor = Look.Ink;
        p.Paint += (_, e) => Look.Frame(e.Graphics, p, Look.Rule);
        p.Controls.Add(t);
        return p;
    }
}
