using PcMonitor.Protocol;
using QRCoder;

namespace PcMonitor.App;

/// <summary>
/// La pestaña "Conectar". Arranca con un QR de relleno ilegible: el botón "Generar código QR" abre el puerto del servidor y muestra el QR.
/// El código vence a los 120 s: entonces vuelve el de relleno, sin IP ni código, y aparece "QR vencido".
/// </summary>
sealed class QrPanel : UserControl
{
    readonly Func<string> _newCode;
    readonly Action _openPort; // abre el puerto 8787 del servidor: hasta entonces el celular no puede conectarse
    readonly string _host, _fingerprint, _verification;
    readonly Button _reveal = new() { Text = "Mostrar IP y código", Location = new Point(370, 110), Size = new Size(170, 30), Visible = false };
    string _code = "";
    readonly PictureBox _qr = new() { Size = new Size(320, 320), SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(20, 20), BackColor = Color.White };
    readonly Label _info = new() { AutoSize = false, Size = new Size(380, 120), Location = new Point(370, 20), Text = "Todavía no hay código. Tocá \"Generar código QR\"." };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 120_000 }; // el código vence a los 120 s

    public QrPanel(string host, string fingerprint, string verification, Func<string> newCode, Action openPort, Action closePort, Action usbConnect, Action<Button> installApk)
    {
        _host = host; _fingerprint = fingerprint; _verification = verification; _newCode = newCode; _openPort = openPort;
        var make = new Button { Text = "Generar código QR", Location = new Point(370, 150), Size = new Size(170, 30) };
        make.Click += (_, _) => { _openPort(); Show(_newCode()); };
        var usb = new Button { Text = "Conexión por USB", Location = new Point(550, 150), Size = new Size(170, 30) };
        usb.Click += (_, _) => usbConnect(); // abre el puerto y manda la app al celular por cable
        _timer.Tick += (_, _) => Expire();
        Disposed += (_, _) => _timer.Dispose();
        var how = new Label
        {
            Location = new Point(370, 210), Size = new Size(460, 130), ForeColor = Look.Muted,
            Text = "Por Wi-Fi: tocá \"Generar código QR\" y escaneá el QR con la app del celular. Los dos tienen que estar en la misma red.\r\n\r\nPor cable: enchufá el celular con depuración USB y tocá \"Conexión por USB\".",
        };
        // Abajo, a la altura de las luces de "Servidor" y "Puerto" de la barra lateral.
        var close = new Button { Text = "Cerrar servidor", Location = new Point(20, 18), Size = new Size(320, 36) };
        close.Click += (_, _) => { closePort(); Clear("Servidor cerrado.\r\n\r\nPara conectar, generá un QR o usá la conexión por USB."); };
        // Del otro lado: instalar por cable y, encima, el lugar del QR para bajar la app.
        var install = new Button { Text = "Instalar APK por USB", Size = new Size(260, 36), Top = 18 };
        install.Click += (_, _) => installApk(install);
        // shortcut: QR de relleno tachado con "Próximamente"; el real va acá cuando la app esté publicada en Play Store.
        var store = new Label { Text = "Descargar APK · Play Store", Size = new Size(260, 280), TextAlign = ContentAlignment.TopCenter, Padding = new Padding(0, 14, 0, 0) };
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 92 };
        foot.Controls.Add(close);
        foot.Controls.Add(install);
        var help = new Button { Text = "Cómo usar", Location = new Point(20, 352), Size = new Size(320, 36) };
        help.Click += (_, _) => Textos.Show(FindForm()!, "Cómo usar", "ComoUsar.txt");
        // Escribir a mano es lo menos seguro: los datos quedan ocultos hasta que alguien frente a la PC los pide.
        _reveal.Click += (_, _) => { _reveal.Visible = false; _info.Text = $"IP {_host}\r\nCódigo {_code}\r\n\r\nEl celular te va a pedir que compares:\r\n{_verification}"; };
        Controls.AddRange([_reveal, _qr, _info, make, usb, how, help, store, foot]);
        void Place() { install.Left = store.Left = Width - 280; store.Top = Height - 92 - store.Height; }
        Resize += (_, _) => Place(); Place();
        Look.Apply(this);
        close.FlatStyle = FlatStyle.Flat; close.FlatAppearance.BorderSize = 0;
        close.BackColor = Color.FromArgb(0xE5, 0x48, 0x4D); close.ForeColor = Color.White; close.Font = Look.Face(10f, FontStyle.Bold);
        Look.Primary(make);
        Look.Primary(usb);
        Look.Primary(install);
        store.BackColor = Color.White; store.ForeColor = Color.Black; store.Font = Look.Face(10f, FontStyle.Bold);
        var soon = FakeQr(200);
        store.Disposed += (_, _) => soon.Dispose();
        store.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.DrawImage(soon, 30, 52);
            var state = g.Save();
            g.TranslateTransform(130, 152); g.RotateTransform(-35);
            using var band = new SolidBrush(Color.FromArgb(0xE5, 0x48, 0x4D));
            using var font = Look.Face(16f, FontStyle.Bold);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.FillRectangle(band, -135, -22, 270, 44);
            g.DrawString("PRÓXIMAMENTE", font, Brushes.White, new RectangleF(-135, -22, 270, 44), center);
            g.Restore(state);
            Look.Frame(g, store, Look.Rule);
        };
        _qr.Image = FakeQr(320);
        _info.Font = Look.Mono;
    }

    /// <summary>Dibujo con aspecto de QR: cuadros al azar (siempre los mismos) sin datos, ningún lector puede leer nada.</summary>
    static Bitmap FakeQr(int size)
    {
        const int cells = 25;
        var cell = size / (cells + 2);
        var margin = (size - cell * cells) / 2;
        var image = new Bitmap(size, size);
        using var g = Graphics.FromImage(image);
        g.Clear(Color.White);
        var random = new Random(7);
        void Box(Brush brush, int x, int y, int side) => g.FillRectangle(brush, margin + x * cell, margin + y * cell, side * cell, side * cell);
        for (var y = 0; y < cells; y++)
            for (var x = 0; x < cells; x++)
                if (random.Next(2) == 0) Box(Brushes.Gray, x, y, 1);
        foreach (var (x, y) in new[] { (0, 0), (cells - 7, 0), (0, cells - 7) }) // las tres esquinas
        {
            Box(Brushes.White, x - 1, y - 1, 9);
            Box(Brushes.Gray, x, y, 7); Box(Brushes.White, x + 1, y + 1, 5); Box(Brushes.Gray, x + 2, y + 2, 3);
        }
        return image;
    }

    void Show(string code)
    {
        var url = $"pcmonitor://pair?v={Wire.Version}&host={_host}&port={Wire.Port}&code={code}&fp={_fingerprint}";
        var png = new PngByteQRCode(new QRCodeGenerator().CreateQrCode(url, QRCodeGenerator.ECCLevel.M)).GetGraphic(10);
        _qr.Image?.Dispose();
        _qr.Image = Image.FromStream(new MemoryStream(png));
        _code = code;
        _info.Text = "Escaneá este QR con la app del celular.\r\nVence en 120 s.";
        _reveal.Visible = true;
        _timer.Stop(); _timer.Start();
    }

    /// <summary>Al vencer, el QR vuelve a ser el de relleno y se ocultan la IP y el código: no queda nada usable en pantalla.</summary>
    void Expire() => Clear("QR vencido.\r\n\r\nCódigo vencido. Tocá \"Generar código QR\" para uno nuevo.");

    void Clear(string message)
    {
        _timer.Stop();
        _code = ""; _reveal.Visible = false;
        _qr.Image?.Dispose();
        _qr.Image = FakeQr(320);
        _info.Text = message;
    }
}
