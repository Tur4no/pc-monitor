using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// Asistente de sensores: pasa componente por componente (procesador, memoria, placa de video, discos, placa madre) y
/// deja tildar los sensores que van a estar en la lista del editor y en lo que se manda al celular. Se abre solo la
/// primera vez, cuando todavía no existe sensors.json, y se puede volver a abrir desde el editor.
/// </summary>
sealed class SensorWizard : UserControl
{
    /// <summary>Se dispara al tocar "Terminar" en el último paso: el dueño guarda <see cref="Result"/>.</summary>
    public event EventHandler? Finished;

    // Lista con columnas y casillas. Con doble búfer y cambiando solo la celda del valor, no parpadea.
    sealed class SensorList : ListView
    {
        bool _sizing;

        /// <summary>Columnas fijas: 2/4, 1/4 y 1/4 del ancho interior (sin la barra de desplazamiento).</summary>
        public void FitColumns()
        {
            if (Columns.Count != 3) return;
            var w = ClientSize.Width;
            _sizing = true;
            Columns[0].Width = w / 2; Columns[1].Width = w / 4; Columns[2].Width = w - w / 2 - w / 4;
            _sizing = false;
        }

        public SensorList()
        {
            // El usuario no puede cambiar el ancho; solo FitColumns.
            ColumnWidthChanging += (_, e) => { if (!_sizing) { e.Cancel = true; e.NewWidth = Columns[e.ColumnIndex].Width; } };
            ClientSizeChanged += (_, _) => FitColumns();
            HandleCreated += (_, _) => BeginInvoke(FitColumns); // recién con la ventana creada se sabe si hay barra
            DoubleBuffered = true;
            View = View.Details; CheckBoxes = true; FullRowSelect = true; HideSelection = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable; BorderStyle = BorderStyle.FixedSingle;
            // La cabecera de Windows es clara: se dibuja a mano; las filas se dibujan como siempre.
            OwnerDraw = true;
            DrawColumnHeader += (_, e) =>
            {
                using var back = new SolidBrush(Look.Paper2);
                e.Graphics.FillRectangle(back, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header!.Text, Font, Rectangle.Inflate(e.Bounds, -6, 0), Look.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            };
            DrawItem += (_, e) => e.DrawDefault = true;
            DrawSubItem += (_, e) => e.DrawDefault = true;
        }
    }

    static readonly Dictionary<string, string> KindNames = new()
    {
        ["cpu"] = "Procesador", ["memory"] = "Memoria", ["gpu"] = "Placa de video", ["storage"] = "Disco", ["motherboard"] = "Placa madre",
    };

    /// <summary>La columna "Tipo": qué mide el sensor.</summary>
    static readonly Dictionary<string, string> TypeNames = new()
    {
        ["load"] = "Uso", ["clock"] = "Frecuencia", ["temperature"] = "Temperatura", ["voltage"] = "Voltaje",
        ["power"] = "Consumo", ["data"] = "Datos", ["fan"] = "Ventilador",
    };

    readonly List<HardwareDto> _steps;
    readonly HashSet<string> _chosen;
    readonly Dictionary<string, string> _names; // nombres que puso el usuario, por id de sensor
    readonly Dictionary<string, SensorDto> _sensors = new(); // los sensores que muestra la lista, por id

    // Tres columnas: los pasos a la izquierda, la lista al centro y la vista previa del celular (modo simplificado) a la derecha.
    readonly Label _title = new() { Location = new Point(264, 18), Size = new Size(836, 30), Font = Look.Face(15f, FontStyle.Bold) };
    readonly Label _hint = new() { Location = new Point(264, 52), Size = new Size(836, 40), ForeColor = Look.Muted };
    readonly SensorList _list = new() { Location = new Point(264, 100), Size = new Size(836, 470) };
    readonly Button _finish = new() { Text = "Finalizar", Size = new Size(110, 34) };
    readonly Button _all = new() { Text = "Marcar todos", Size = new Size(120, 34) };
    readonly Button _none = new() { Text = "Ninguno", Size = new Size(100, 34) };
    readonly Panel _stepper = new() { Location = Point.Empty, Size = new Size(240, 640), BackColor = Look.Paper3 };
    readonly List<Label> _stepLabels = [];
    readonly Func<IReadOnlyList<HardwareDto>> _read;
    bool _refreshing;
    int _i;

    public SensorWizard(Func<IReadOnlyList<HardwareDto>> read, SensorSelection? current)
    {
        _read = read;
        // Sin datos no sirven: los sensores que no devuelven valor no se ofrecen.
        _steps = SensorSelection.MergeMemory(read()).Select(h => h with { Sensors = [.. h.Sensors.Where(s => s.Value is not null)] })
            .Where(h => h.Sensors.Count > 0).ToList();
        _chosen = current is null ? [.. _steps.SelectMany(h => h.Sensors.Where(s => IsDefault(h.Kind, s)).Select(s => s.Id))] : [.. current.Ids];

        _names = new(current?.Names ?? []);
        Size = new Size(1120, 640);

        // Los títulos y los pasos comparten el mismo margen izquierdo (16 px), así la columna queda alineada.
        _stepper.Controls.Add(new Label { Text = "Elegí tus sensores", Font = Look.Face(13f, FontStyle.Bold), Location = new Point(16, 18), AutoSize = true });
        _stepper.Controls.Add(new Label { Text = "Tocá un componente para elegir sus sensores.", ForeColor = Look.Muted, Location = new Point(16, 48), Size = new Size(208, 36) });
        for (var i = 0; i < _steps.Count; i++)
        {
            var index = i;
            var l = new Label { Location = new Point(8, 96 + i * 48), Size = new Size(224, 42), Font = Look.Face(9.5f), Padding = new Padding(8, 2, 0, 0), Cursor = Cursors.Hand };
            l.Click += (_, _) => { _i = index; Show_(); };
            _stepLabels.Add(l); _stepper.Controls.Add(l);
        }
        _list.Columns.Add("Nombre de sensor"); _list.Columns.Add("Tipo"); _list.Columns.Add("Valor");
        _list.ItemChecked += (_, e) =>
        {
            if (_refreshing) return;
            var id = (string)e.Item.Tag!;
            if (e.Item.Checked) _chosen.Add(id); else _chosen.Remove(id);
            UpdateStepper();
        };
        // Clic en la fila (fuera de la casilla) también tilda, como antes.
        _list.MouseClick += (_, e) =>
        {
            var hit = _list.HitTest(e.Location);
            if (e.Button == MouseButtons.Left && hit.Item is not null && hit.Location != ListViewHitTestLocations.StateImage) hit.Item.Checked = !hit.Item.Checked;
        };
        // Clic derecho sobre un sensor: renombrarlo. El nombre nuevo sale en la lista y en el celular.
        _list.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            if (_list.GetItemAt(e.X, e.Y) is { } item && _sensors.TryGetValue((string)item.Tag!, out var s)) Rename(s);
        };
        _all.Click += (_, _) => SetAll(true);
        _none.Click += (_, _) => SetAll(false);
        _finish.Click += (_, _) => { Save(); Finished?.Invoke(this, EventArgs.Empty); };
        Controls.AddRange([_stepper, _title, _hint, _list, _all, _none, _finish]);
        Look.Apply(this);
        Look.Primary(_finish);
        _list.Font = Look.Mono;
        Resize += (_, _) => Fit();
        Fit();
        _hint.ForeColor = Look.Muted;
        Show_();
        // Los valores se actualizan en vivo, una vez por segundo.
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => RefreshValues();
        timer.Start();
        Disposed += (_, _) => timer.Dispose();
    }

    /// <summary>Acomoda la lista y los botones al tamaño que tenga la página (no a un ancho fijo, que se cortaba).</summary>
    void Fit()
    {
        const int left = 264, right = 24;
        _stepper.Height = Height;
        _title.Width = _hint.Width = _list.Width = Math.Max(300, Width - left - right);
        _list.Height = Math.Max(160, Height - 100 - 76);
        _list.FitColumns();
        _all.Location = new Point(left, Height - 56);
        _none.Location = new Point(left + _all.Width + 10, Height - 56);
        _finish.Location = new Point(Width - right - _finish.Width, Height - 56);
    }

    string NameOf(SensorDto s) => _names.TryGetValue(s.Id, out var alias) && alias.Length > 0 ? alias : SensorNames.Es(s.Name);

    static string ValueText(SensorDto s) => s.Value is { } v ? $"{v:0.#} {s.Unit}".Trim() : "sin dato";

    void Rename(SensorDto s)
    {
        var text = AskText("Renombrar sensor", "Nombre en la lista y en el celular (vacío = el original):", NameOf(s));
        if (text is null) return;
        if (text.Length == 0) _names.Remove(s.Id); else _names[s.Id] = text;
        Show_();
    }

    /// <summary>Cuadro chico para escribir un nombre. Devuelve null si se cancela.</summary>
    static string? AskText(string title, string label, string text)
    {
        using var dlg = new Form { Text = title, Size = new Size(440, 180), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false };
        var box = new TextBox { Text = text, Location = new Point(16, 46), Size = new Size(392, 26), BorderStyle = BorderStyle.FixedSingle };
        var ok = new Button { Text = "Guardar", DialogResult = DialogResult.OK, Location = new Point(228, 96), Size = new Size(90, 32) };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Location = new Point(324, 96), Size = new Size(90, 32) };
        dlg.Controls.AddRange([new Label { Text = label, Location = new Point(16, 16), AutoSize = true }, box, ok, cancel]);
        dlg.AcceptButton = ok; dlg.CancelButton = cancel;
        Look.Apply(dlg);
        return dlg.ShowDialog() == DialogResult.OK ? box.Text.Trim() : null;
    }

    /// <summary>Cambia solo las celdas de valor que cambiaron: ni se redibuja toda la lista ni se toca lo tildado.</summary>
    void RefreshValues()
    {
        // Un mismo id puede venir dos veces (la GPU aparece en dos grupos): se toma el último, sin romper el diccionario.
        var latest = new Dictionary<string, SensorDto>();
        foreach (var s in _read().SelectMany(h => h.Sensors)) latest[s.Id] = s;
        foreach (ListViewItem item in _list.Items)
        {
            if (!latest.TryGetValue((string)item.Tag!, out var s)) continue;
            var value = ValueText(s);
            if (item.SubItems[2].Text != value) item.SubItems[2].Text = value;
        }
    }

    /// <summary>Lo que eligió el usuario, para guardarlo en sensors.json.</summary>
    public SensorSelection Result => new() { Ids = [.. _chosen], Names = new(_names) };

    /// <summary>Lo que vale la pena tener a mano en un monitor: carga, temperatura y potencia del procesador y la placa de video, memoria usada, actividad y temperatura del disco, ventiladores.</summary>
    static bool IsDefault(string hwKind, SensorDto s) => hwKind switch
    {
        "cpu" => s.Name is "CPU Total" or "Package" || (s.Kind == "temperature" && (s.Name.Contains("Tctl") || s.Name.Contains("Package"))),
        "memory" => s.Name is "Memory" or "Memory Used",
        "gpu" => s.Name is "GPU Core" or "GPU Memory Used" or "GPU Package" && s.Kind is not "clock" and not "voltage",
        "storage" => s.Name is "Used Space" or "Total Activity" || (s.Kind == "temperature" && !s.Name.Contains("Warning") && !s.Name.Contains("Critical")),
        "motherboard" => s.Kind == "fan",
        _ => false,
    };

    void Show_()
    {
        var h = _steps[_i];
        _title.Text = h.Name;
        _hint.Text = $"{(KindNames.TryGetValue(h.Kind, out var k) ? k : h.Kind)}. Tildá los sensores que querés ver en el celular.";
        _refreshing = true;
        _list.BeginUpdate();
        _list.Items.Clear(); _sensors.Clear();
        foreach (var s in h.Sensors.OrderBy(s => s.Kind).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            _sensors[s.Id] = s;
            var item = new ListViewItem(NameOf(s)) { Tag = s.Id, Checked = _chosen.Contains(s.Id) };
            item.SubItems.Add(TypeNames.TryGetValue(s.Kind, out var t) ? t : s.Kind);
            item.SubItems.Add(ValueText(s));
            _list.Items.Add(item);
        }
        _list.EndUpdate();
        _list.FitColumns(); // la cantidad de filas puede sumar o quitar la barra de desplazamiento
        _refreshing = false;
        UpdateStepper();
    }

    void UpdateStepper()
    {
        for (var i = 0; i < _steps.Count; i++)
        {
            var n = _steps[i].Sensors.Count(s => _chosen.Contains(s.Id));
            _stepLabels[i].Text = $"{i + 1}   {_steps[i].Name}\r\n      {n} de {_steps[i].Sensors.Count} elegidos";
            _stepLabels[i].ForeColor = i == _i ? Look.Cool : Look.Muted;
            _stepLabels[i].BackColor = i == _i ? Look.Paper2 : Look.Paper3;
        }
    }

    void Save()
    {
        foreach (ListViewItem item in _list.Items)
            if (item.Checked) _chosen.Add((string)item.Tag!); else _chosen.Remove((string)item.Tag!);
    }

    void SetAll(bool on) { foreach (ListViewItem item in _list.Items) item.Checked = on; }
}
