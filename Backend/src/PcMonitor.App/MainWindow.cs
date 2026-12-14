using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// La app de escritorio en una sola ventana: la pestaña "Conectar" (QR de emparejamiento) y la pestaña "Pantalla"
/// (editor de lo que muestra el celular). Cerrar la ventana la manda a la bandeja y el servidor sigue andando;
/// "Salir" del menú de la bandeja cierra todo. La primera vez abre el asistente de sensores.
/// </summary>
sealed class MainWindow : Form
{
    readonly NotifyIcon _tray;
    readonly EditorPanel _editor;
    readonly Func<IReadOnlyList<HardwareDto>> _readAll;
    readonly string _selectionPath;
    readonly Action _exit;
    bool _closing, _startHidden;
    DeskView? _desk;
    static Func<MainWindow> _make = null!;
    static ApplicationContext _context = null!;
    readonly Panel _wizardHost = new() { Dock = DockStyle.Fill };
    Action<int> _go = _ => { };

    public MainWindow(string host, string fingerprint, string verification, Func<string> newCode, string dataDir, Func<IReadOnlyList<HardwareDto>> readAll, Action exit, Func<string, Task<int>> pairCable, Action openPort, Action closePort, Func<bool> portOpen, Func<Task<string>> installApk, Func<bool> hasAdb)
    {
        _readAll = readAll; _exit = exit;
        _selectionPath = Path.Combine(dataDir, "sensors.json");
        var filter = SensorSelection.Watch(_selectionPath);

        Text = "PC Monitor";
        ClientSize = new Size(1280, 820);
        MinimumSize = new Size(1280, 800);
        StartPosition = FormStartPosition.CenterScreen;

        _editor = new EditorPanel(Path.Combine(dataDir, "layout.json"), () => filter(readAll()), ChooseSensors, RenameSensor) { Dock = DockStyle.Fill };
        _editor.ViewOnPc = ShowDesk;
        var connect = new Panel { Dock = DockStyle.Fill };
        connect.Controls.Add(new QrPanel(host, fingerprint, verification, newCode, openPort, closePort, PairUsb, InstallApk) { Dock = DockStyle.Fill });
        var settings = Settings(host, dataDir);
        AddDownloadLinks(settings, hasAdb);
        Control[] pages = [connect, _editor, settings, _wizardHost];

        // Barra lateral: Conectar, Pantalla, Sensores (abre el asistente) y Ajustes.
        var rail = new Panel { Dock = DockStyle.Left, Width = 170, BackColor = Look.Paper3 };
        var nav = new List<(Button Button, int Page)>();
        void Go(int page)
        {
            for (var i = 0; i < pages.Length; i++) pages[i].Visible = i == page;
            foreach (var (b, p) in nav) { b.ForeColor = p == page ? Look.Cool : Look.Muted; b.BackColor = p == page ? Look.Paper2 : Look.Paper3; }
        }
        // Conexión por cable: abre el puerto y manda la app a los celulares conectados por USB.
        bool NeedAdb(string title) => hasAdb() ||
            MessageBox.Show(this, "No encontré adb.exe (viene en Android Platform Tools). ¿Querés elegirlo ahora?", title, MessageBoxButtons.YesNo) == DialogResult.Yes && ChooseAdb(this) && hasAdb();
        async void PairUsb()
        {
            if (!NeedAdb("Conexión por USB")) return;
            openPort();
            var n = await pairCable(newCode());
            MessageBox.Show(this, n == 0 ? "No veo ningún celular conectado por cable. Activá la depuración USB y aceptá el permiso." : n == 1 ? "Aplicación abierta en el celular." : $"Aplicación abierta en {n} celulares.", "Conexión por USB");
        }
        async void InstallApk(Button b)
        {
            const string title = "Instalar APK por USB";
            if (!NeedAdb(title)) return;
            b.Enabled = false; b.Text = "Instalando…";
            try { MessageBox.Show(this, await installApk(), title); }
            finally { b.Enabled = true; b.Text = title; }
        }
        // Página -1 no cambia de pestaña: abre el asistente de sensores.
        var items = new (string Text, int Page)[] { ("Conectar", 0), ("Pantalla", 1), ("Sensores", -1), ("Ajustes", 2) };
        rail.Controls.Add(new Label { Text = "PC Monitor", Font = Look.Face(14f, FontStyle.Bold), Location = new Point(20, 20), AutoSize = true });
        for (var i = 0; i < items.Length; i++)
        {
            var (text, page) = items[i];
            var b = new Button { Text = "  " + text, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(10, 76 + i * 44), Size = new Size(150, 38), Cursor = Cursors.Hand };
            b.Click += (_, _) => { if (page < 0) ChooseSensors(); else Go(page); };
            nav.Add((b, page)); rail.Controls.Add(b);
        }
        // Pie de la barra: servidor y puerto en verde cuando están abiertos, en rojo cuando no.
        var status = new Panel { Dock = DockStyle.Bottom, Height = 92, BackColor = Look.Paper3 };
        var serverLbl = new Label { Location = new Point(20, 10), AutoSize = true, Font = Look.Face(9f, FontStyle.Bold) };
        var portLbl = new Label { Location = new Point(20, 32), AutoSize = true, Font = Look.Face(9f, FontStyle.Bold) };
        var local = new Label { Text = "Solo red local", ForeColor = Look.Muted, Location = new Point(20, 58), AutoSize = true, Font = Look.Face(9f) };
        status.Controls.AddRange([serverLbl, portLbl, local]);
        var lights = new System.Windows.Forms.Timer { Interval = 500 };
        lights.Tick += (_, _) =>
        {
            var on = portOpen();
            var color = StateColor(on);
            serverLbl.Text = $"Servidor {(on ? "encendido" : "apagado")}"; serverLbl.ForeColor = color;
            portLbl.Text = $"Puerto {Wire.Port} {(on ? "abierto" : "cerrado")}"; portLbl.ForeColor = color;
        };
        lights.Start();
        Disposed += (_, _) => lights.Dispose();
        rail.Controls.Add(status);
        Controls.AddRange([.. pages, rail]);
        Look.Apply(this);
        foreach (var (b, _) in nav) { b.FlatAppearance.BorderSize = 0; b.Font = Look.Face(10f); }
        _go = Go;
        Go(0);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir PC Monitor", null, (_, _) => Reveal());
        menu.Items.Add("Salir", null, (_, _) => Quit());
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); // el mismo del .exe
        _tray = new NotifyIcon { Icon = Icon, Text = "PC Monitor", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => Reveal();

        // La primera vez (sin sensors.json) el asistente se abre solo apenas se ve la ventana.
        Shown += (_, _) => { if (!File.Exists(_selectionPath)) ChooseSensors(); };
    }

    Panel Settings(string host, string dataDir)
    {
        var p = new Panel { Dock = DockStyle.Fill };
        var open = new Button { Text = "Abrir la carpeta del programa", Location = new Point(40, 190), Size = new Size(220, 32) };
        var folder = AppFolders.Root; // sin barra final: con ella, explorer lee mal las comillas
        open.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        var import = new Button { Text = "Importar instrumento", Location = new Point(40, 236), Size = new Size(220, 32) };
        var result = new Label { Location = new Point(40, 326), Size = new Size(700, 260) };
        import.Click += (_, _) =>
        {
            using var pick = new OpenFileDialog { Multiselect = true, Title = "Importar instrumento", Filter = "Instrumentos (*.json)|*.json" };
            if (pick.ShowDialog(this) == DialogResult.OK) result.Text = _editor.Import(pick.FileNames) + "\r\nLos instrumentos aparecen en Pantalla, en la sección de su tipo.";
        };
        var auto = new CheckBox { Text = "Abrir con Windows (escondido junto al reloj)", Location = new Point(280, 195), AutoSize = true, Checked = Autostart.IsOn };
        auto.Click += (_, _) =>
        {
            if (Autostart.Set(auto.Checked)) return;
            auto.Checked = !auto.Checked;
            MessageBox.Show(this, "Windows no dejó cambiar el inicio automático.", "Abrir con Windows");
        };
        p.Controls.AddRange([
            auto, import, result,
            new Label { Text = "Importar instrumentos personalizados (.json). El fondo se elige en Pantalla.",Location = new Point(40, 276), Size = new Size(700, 40), ForeColor = Look.Muted },
            new Label { Text = "Ajustes", Font = Look.Face(14f, FontStyle.Bold), Location = new Point(40, 30), AutoSize = true },
            new Label { Text = $"Dirección de esta PC: {host}\r\nPuerto: {Wire.Port}\r\nProtocolo: v{Wire.Version}\r\nDatos: {dataDir}\r\n\r\nSolo se aceptan celulares de la misma red local.", Location = new Point(40, 76), Size = new Size(700, 100), ForeColor = Look.Muted },
            open,
        ]);
        AddSkinPicker(p);
        return p;
    }

    /// <summary>Pie de Ajustes, a la altura del estado del servidor: dónde bajar lo que falta. Verde instalado, rojo no.
    /// Se revisa cada vez que se entra a Ajustes.</summary>
    /// <summary>Elegir adb.exe a mano, para cuando no está en ANDROID_HOME ni en PATH. Queda guardado.</summary>
    static bool ChooseAdb(IWin32Window owner)
    {
        using var pick = new OpenFileDialog { Title = "Elegir adb.exe (carpeta platform-tools)", Filter = "adb.exe|adb.exe" };
        if (pick.ShowDialog(owner) != DialogResult.OK) return false;
        try { Directory.CreateDirectory(Path.GetDirectoryName(AdbUsb.SavedPath)!); File.WriteAllText(AdbUsb.SavedPath, pick.FileName); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(owner, "No pude guardar la elección.", "Elegir adb.exe"); return false; }
    }

    static void AddDownloadLinks(Panel settings, Func<bool> hasAdb)
    {
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 92 };
        (string Name, string Url, Func<bool> Installed)[] items =
        [
            ("PawnIO (sensores)", "https://pawnio.eu/", HasPawnIo),
            ("Android Platform Tools (ADB)", "https://developer.android.com/tools/releases/platform-tools", hasAdb),
        ];
        var links = items.Select((item, i) =>
        {
            var link = new LinkLabel { Location = new Point(40, 10 + i * 24), AutoSize = true, Font = Look.Face(9f, FontStyle.Bold), LinkBehavior = LinkBehavior.HoverUnderline };
            link.LinkClicked += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", item.Url) { UseShellExecute = true }); // explorer: el navegador no hereda el modo administrador
            foot.Controls.Add(link);
            return link;
        }).ToArray();
        void Check()
        {
            for (var i = 0; i < items.Length; i++)
            {
                var ok = items[i].Installed();
                links[i].Text = $"{items[i].Name}: {(ok ? "instalado" : "falta")}";
                links[i].LinkColor = links[i].ActiveLinkColor = links[i].VisitedLinkColor = StateColor(ok);
            }
        }
        var choose = new Button { Text = "Elegir adb.exe", Location = new Point(340, 30), Size = new Size(130, 26) };
        choose.Click += (_, _) => { if (ChooseAdb(settings.FindForm()!)) Check(); };
        foot.Controls.Add(choose);
        // Del otro lado del pie: los textos que vienen con el programa.
        var licenses = new Button { Text = "Licencias y créditos", Size = new Size(200, 32), Top = 8 };
        licenses.Click += (_, _) => Textos.Show(settings.FindForm()!, "Licencias y créditos", "LICENSE.txt", "THIRD-PARTY-NOTICES.md", "LicenciasCompletas.txt");
        var privacy = new Button { Text = "Privacidad", Size = new Size(200, 32), Top = 48 };
        privacy.Click += (_, _) => Textos.Show(settings.FindForm()!, "Privacidad", "Privacidad.txt");
        foot.Controls.AddRange([licenses, privacy]);
        foot.Resize += (_, _) => licenses.Left = privacy.Left = foot.Width - 220;
        settings.VisibleChanged += (_, _) => { if (settings.Visible) Check(); };
        Check();
        settings.Controls.Add(foot);
    }

    static Color StateColor(bool ok) => Color.FromArgb(unchecked((int)(ok
        ? (Look.IsDark ? 0xFF5CCB7E : 0xFF1B7A3C)
        : (Look.IsDark ? 0xFFE5484D : 0xFFB4232A))));

    static bool HasPawnIo()
    {
        using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
        using var key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO")
            ?? hklm.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
        return key is not null;
    }

    /// <summary>La primera vez que se abre en una PC, el diseño de fábrica que viene con el programa pasa a la carpeta de datos.
    /// Después no se toca: lo que cada uno arma queda guardado.</summary>
    public static void SeedFactoryLayout(string dataDir)
    {
        var target = Path.Combine(dataDir, "layout.json");
        var factory = Path.Combine(AppContext.BaseDirectory, "Predeterminado", "layout.json");
        if (File.Exists(target) || !File.Exists(factory)) return;
        Directory.CreateDirectory(dataDir);
        File.Copy(factory, target);
    }

    /// <summary>Abre la ventana. Al cambiar de skin se arma otra y recién después se cierra la anterior (ver <see cref="Restyle"/>).</summary>
    public static void Run(string dataDir, bool hidden, EventWaitHandle show, Func<MainWindow> make)
    {
        SeedFactoryLayout(dataDir);
        var chosen = Path.Combine(dataDir, "skin.txt");
        if (File.Exists(chosen)) Look.Load(File.ReadAllText(chosen).Trim());
        _make = make;
        var window = make();
        window._startHidden = hidden;
        _context = new ApplicationContext(window);
        // Otra copia avisa que la abrieron de nuevo: se muestra esta.
        _ = window.Handle;
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => { if (_context.MainForm is MainWindow { IsHandleCreated: true } w) w.BeginInvoke(w.Reveal); }, null, Timeout.Infinite, false);
        Application.Run(_context);
    }

    /// <summary>Fundido entre skins: una foto de la ventana tapa el cambio; la nueva se dibuja debajo y la foto se desvanece.
    /// El servidor no se toca: el celular sigue conectado.</summary>
    void Restyle()
    {
        var cover = new Cover(Bounds); // la foto, antes de que nada se repinte
        Look.NoAnimation(this);
        var next = _make();
        next.StartPosition = FormStartPosition.Manual;
        next.Bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        next.WindowState = WindowState;
        next._editor.Doc = _editor.Doc;
        next._go(1); // la skin se elige en Pantalla
        _context.MainForm = next; // antes de cerrar esta: si no, cerrarla termina el programa
        Look.NoAnimation(next);
        next.Show();
        Application.DoEvents(); // que arme y pinte sus controles debajo de la foto
        if (!next.IsDisposed) { next.Activate(); Look.PaintNow(next); }
        _closing = true;
        Close();
        cover.FadeOut();
    }

    /// <summary>La foto de la ventana en una capa de Windows: aparece entera de una vez (nunca en blanco ni a medio pintar),
    /// queda siempre arriba, no toma el foco y deja pasar los clics.</summary>
    sealed class Cover : NativeWindow
    {
        Point _at, _origin; Size _size;
        readonly nint _memory, _bitmap, _previous;

        public Cover(Rectangle area)
        {
            _at = area.Location; _size = area.Size;
            using var shot = new Bitmap(area.Width, area.Height);
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            _memory = CreateCompatibleDC(0); _bitmap = shot.GetHbitmap(); _previous = SelectObject(_memory, _bitmap);
            // ventana emergente, en capa, arriba de todo, fuera de la barra de tareas, sin foco y sin capturar el mouse
            CreateHandle(new CreateParams { X = area.X, Y = area.Y, Width = area.Width, Height = area.Height, Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000 | 0x20 });
            Show(255);
            ShowWindow(Handle, 4); // sin activarla
            DwmFlush();
        }

        void Show(byte alpha)
        {
            var blend = new Blend { Alpha = alpha };
            UpdateLayeredWindow(Handle, 0, ref _at, ref _size, _memory, ref _origin, 0, ref blend, 2);
        }

        /// <summary>Espera un momento a que lo de abajo termine de acomodarse y se desvanece en un cuarto de segundo.</summary>
        public void FadeOut()
        {
            int ticks = 0, alpha = 255;
            var timer = new System.Windows.Forms.Timer { Interval = 15 };
            timer.Tick += (_, _) =>
            {
                if (++ticks <= 10) return;
                if ((alpha -= 18) > 0) { Show((byte)alpha); return; }
                timer.Dispose(); DestroyHandle();
                SelectObject(_memory, _previous); DeleteObject(_bitmap); DeleteDC(_memory);
            };
            timer.Start();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
        struct Blend { public byte Op, Flags, Alpha, Format; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint window, nint screen, ref Point at, ref Size size, nint source, ref Point origin, int key, ref Blend blend, int flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(nint window, int command);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmFlush();
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint item);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(nint item);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    }

    void AddSkinPicker(Panel p)
    {
        var skin = new FlatCombo { Location = new Point(396, 14), Size = new Size(130, 26) };
        var note = new Label { Location = new Point(500, 236), Size = new Size(300, 60), ForeColor = Look.Muted };
        Directory.CreateDirectory(Look.SkinsDir);
        var names = Directory.GetFiles(Look.SkinsDir, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).ToList();
        if (!names.Contains(Look.Default)) names.Insert(0, Look.Default);
        foreach (var n in names) skin.Items.Add(n);
        skin.Text = Look.Name;
        skin.Picked += (_, _) => UseSkin(skin.Text);
        var import = new Button { Text = "Importar skin", Location = new Point(270, 236), Size = new Size(220, 32) };
        import.Click += (_, _) =>
        {
            using var pick = new OpenFileDialog { Title = "Importar skin de la app", Filter = "Skins (*.json)|*.json" };
            if (pick.ShowDialog(this) != DialogResult.OK) return;
            var name = Path.GetFileNameWithoutExtension(pick.FileName);
            var to = Path.Combine(Look.SkinsDir, name + ".json");
            try { if (!Path.GetFullPath(pick.FileName).Equals(Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) File.Copy(pick.FileName, to, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { note.Text = "No pude copiar la skin."; return; }
            UseSkin(name);
        };
        p.Controls.AddRange([import, note]);
        _editor.AddToBar(new Label { Text = "Skin de la app", Location = new Point(300, 18), AutoSize = true, ForeColor = Look.Muted }, skin);
    }

    void UseSkin(string name)
    {
        var current = Look.Name;
        if (!Look.Load(name)) { Look.Load(current); MessageBox.Show(this, $"No pude leer la skin \"{name}\".", "Skin de la app"); return; }
        try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(_selectionPath)!, "skin.txt"), name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(this, "No pude guardar la elección.", "Skin de la app"); }
        BeginInvoke(Restyle); // después del clic: cerrar la ventana borra el control que lo disparó
    }

    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden) { _startHidden = value = false; } // --tray: arranca solo con el ícono junto al reloj
        base.SetVisibleCore(value);
    }

    /// <summary>Esconde la ventana y deja la pantalla del celular en el escritorio.</summary>
    void ShowDesk()
    {
        if (_editor.IsRows) { MessageBox.Show(this, "La vista en la PC muestra el modo Instrumentos.", "Ver en PC"); return; }
        _desk = new DeskView(_editor, Path.Combine(Path.GetDirectoryName(_selectionPath)!, "vista.txt"), Quit);
        _desk.FormClosed += (_, _) => { _desk = null; _editor.PreviewOpen = false; if (!_closing) Reveal(); };
        _editor.PreviewOpen = true;
        Hide();
        _desk.Show();
    }

    void Reveal() { if (_desk is { } desk) { desk.Close(); return; } Show(); WindowState = FormWindowState.Normal; Activate(); }

    void Quit() { _closing = true; _desk?.Close(); _tray.Visible = false; _exit(); Close(); }

    /// <summary>Cambia el nombre de un sensor desde el editor: se guarda en sensors.json y el celular lo recibe enseguida.</summary>
    void RenameSensor(string id, string text)
    {
        if (SensorSelection.Load(_selectionPath) is not { } sel) return; // sin sensors.json no hay nada que renombrar
        if (text.Length == 0) sel.Names.Remove(id); else sel.Names[id] = text;
        sel.Save(_selectionPath);
        _editor.ReloadSensors();
    }

    /// <summary>El asistente va dentro de la ventana, en su propia página: no abre otra ventana.</summary>
    void ChooseSensors()
    {
        if (!Visible) Reveal();
        var wizard = new SensorWizard(_readAll, SensorSelection.Load(_selectionPath)) { Dock = DockStyle.Fill };
        wizard.Finished += (_, _) =>
        {
            wizard.Result.Save(_selectionPath);
            _editor.ReloadSensors();
            _wizardHost.Controls.Clear();
            _go(1);
        };
        _wizardHost.Controls.Clear();
        _wizardHost.Controls.Add(wizard);
        _go(3);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // La X cierra del todo (servidor incluido). Minimizar sigue dejándola abierta en la barra de tareas.
        if (!_closing && e.CloseReason == CloseReason.UserClosing) { _closing = true; _exit(); }
        _tray.Visible = false; _tray.Dispose();
        base.OnFormClosing(e);
    }
}
