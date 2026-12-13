using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// Modo simplificado del editor: la lista de lo que muestra el celular (<see cref="RowsList"/>), con agregar, ordenar
/// arrastrando, quitar y renombrar. Reemplaza la grilla y la paleta mientras el modo es "rows". Se guarda en <see cref="LayoutDoc.Rows"/>.
/// </summary>
sealed partial class EditorPanel
{
    readonly Panel _palette = new() { Dock = DockStyle.Left, Width = 300, AutoScroll = true, BackColor = Look.Paper3 };
    readonly Panel _rowsPanel = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Look.Paper3, Visible = false };
    readonly FlatCombo _addRow = new() { Location = new Point(16, 56), Size = new Size(560, 26) };
    readonly RowsList _list = new() { Location = new Point(16, 126) };
    Action<string, string> _rename = (_, _) => { };
    readonly CheckBox _useImage = new() { Text = "Usar imagen de fondo", Location = new Point(16, 90), AutoSize = true };
    readonly Label _noImage = new() { Text = "No hay imagen: cargala en Instrumentos con «Imagen de fondo».", Location = new Point(220, 92), AutoSize = true, Visible = false };

    void BuildRows()
    {
        var title = new Label { Text = "Lo que muestra el celular, de arriba abajo", Font = Look.Face(11f, FontStyle.Bold), Location = new Point(16, 16), AutoSize = true };
        var add = new Button { Text = "Agregar", Location = new Point(588, 55), Size = new Size(90, 26) };
        add.Click += (_, _) =>
        {
            if (_addRow.SelectedItem is not SensorChoice { Ref: { } r }) return;
            _doc.Rows ??= new List<string>();
            _doc.Rows.Add(r.Sensor.Id);
            RebuildRows();
        };
        _list.Moved += (from, to) => { var id = _doc.Rows![from]; _doc.Rows.RemoveAt(from); _doc.Rows.Insert(to, id); RebuildRows(); };
        _list.Removed += i => { _doc.Rows?.RemoveAt(i); RebuildRows(); };
        _list.Renamed += (id, text) => _rename(id, text);
        _list.Colored += PickGroupColor;
        _useImage.CheckedChanged += (_, _) => { _doc.RowsBackground = _useImage.Checked ? true : null; ShowRowsBackground(); };
        _noImage.ForeColor = Look.Muted;
        _rowsPanel.Controls.AddRange([title, _addRow, add, _useImage, _noImage, _list]);
        _rowsPanel.Resize += (_, _) => RebuildRowsWidth();
        Look.Apply(_rowsPanel);
        _rowsPanel.BackColor = Look.Paper3;
    }

    /// <summary>La casilla y la vista previa según <see cref="LayoutDoc.RowsBackground"/> y la imagen que haya.</summary>
    void ShowRowsBackground()
    {
        var on = _doc.RowsBackground == true;
        _useImage.Checked = on;
        _noImage.Visible = on && _background is null;
        _list.Backdrop = on && _background is not null ? DrawBackground : null;
        _list.Invalidate();
    }

    /// <summary>Color del grupo: el título, los valores y las barras, acá y (al enviar) en el celular.</summary>
    void PickGroupColor(string group)
    {
        var kind = _live.FirstOrDefault(h => h.Id == group)?.Kind ?? "";
        using var dialog = new ColorDialog { Color = Tint(group, kind), FullOpen = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        (_doc.RowColors ??= [])[group] = Hex(dialog.Color);
        RebuildRows();
    }

    void RebuildRowsWidth() => _list.Width = Math.Max(300, _rowsPanel.ClientSize.Width - 48);

    /// <summary>Arma la lista a partir de <see cref="LayoutDoc.Rows"/>. Se llama al entrar al modo y cuando cambia la lista o los sensores elegidos.</summary>
    void RebuildRows()
    {
        var byId = new Dictionary<string, (HardwareDto Hw, SensorDto S)>();
        foreach (var h in _live) foreach (var s in h.Sensors) byId[s.Id] = (h, s);
        _doc.Rows ??= byId.Keys.ToList(); // primera vez: todos los sensores elegidos, en el orden del asistente
        _doc.Rows.RemoveAll(id => !byId.ContainsKey(id)); // un sensor que dejó de estar elegido sale de la lista

        // Títulos por componente, igual que en el celular: un título cada vez que cambia el componente.
        var lines = new List<RowsList.Line>();
        string? lastHw = null;
        foreach (var id in _doc.Rows)
        {
            var (hw, s) = byId[id];
            if (hw.Id != lastHw) { lines.Add(new RowsList.Line(hw.Name, Tint(hw.Id, hw.Kind), hw.Id, "", "", "")); lastHw = hw.Id; }
            lines.Add(new RowsList.Line(null, Tint(hw.Id, hw.Kind), id, SensorNames.Es(s.Name), s.Kind, s.Unit));
        }
        RebuildRowsWidth();
        _list.SetLines(lines, byId.ToDictionary(kv => kv.Key, kv => kv.Value.S));
        RefreshAddList(byId);
        ShowRowsBackground();
    }

    Color Tint(string group, string kind) => ColorTranslator.FromHtml(_doc.RowColors?.GetValueOrDefault(group) ?? EditorPalette.DefaultColor(kind));

    /// <summary>Lo que se puede agregar: los sensores elegidos que todavía no están en la lista.</summary>
    void RefreshAddList(Dictionary<string, (HardwareDto Hw, SensorDto S)> byId)
    {
        _addRow.Items.Clear();
        foreach (var (id, (hw, s)) in byId)
            if (!_doc.Rows!.Contains(id)) _addRow.Items.Add(new SensorChoice($"{hw.Name} · {SensorNames.Es(s.Name)}", new SensorRef(hw.Kind, s)));
        if (_addRow.Items.Count == 0) _addRow.Items.Add(new SensorChoice("No queda ningún sensor para agregar", null));
        _addRow.SelectedIndex = 0;
    }

    /// <summary>Solo cambian los valores (cada segundo); la lista no se vuelve a armar.</summary>
    void UpdateRowValues()
    {
        if (_doc.Mode != "rows") return;
        var values = new Dictionary<string, SensorDto>();
        foreach (var h in _live) foreach (var s in h.Sensors) values[s.Id] = s;
        _list.SetValues(values);
    }
}
