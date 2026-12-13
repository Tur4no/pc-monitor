using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using PcMonitor.Protocol;

namespace PcMonitor.App;

// Instrumentos personalizados (carpeta Instrumentos, junto al programa), fondo de pantalla (background.jpg), importar y enviar (parte de EditorPanel).
sealed partial class EditorPanel
{
    const int MaxBackgroundBytes = 450_000; // el celular corta los mensajes de más de 1 MB

    readonly Dictionary<string, InstrumentModel> _models = [];
    Image? _background;
    string _modelSig = "?";

    string DataDir => Path.GetDirectoryName(_layoutPath)!;
    static string ModelsDir => EditorPalette.Dir;
    string BackgroundPath => Path.Combine(DataDir, "background.jpg");

    InstrumentModel? ModelFor(WidgetSpec w) => w.Type != "custom" || w.Style is not { } name ? null
        : _models.GetValueOrDefault(name) ?? _doc.Models?.GetValueOrDefault(name);

    /// <summary>Los grupos de la paleta: los propios van en la sección de su `tipo`.</summary>
    IEnumerable<(string Group, PaletteItem[] Items)> Groups() => EditorPalette.Groups.Select(g => (g.Group, g.Items.Concat(_models
        .Where(m => m.Value.Group == g.Group).OrderBy(m => m.Key).Select(m => new PaletteItem(m.Key, "custom", m.Key, m.Value.W, m.Value.H))).ToArray()));

    /// <summary>Relee la carpeta models si algo cambió: al editar un archivo, la vista previa se actualiza sola.</summary>
    void ReloadModels()
    {
        try
        {
            Directory.CreateDirectory(ModelsDir);
            MoveOldModels();
            var files = Directory.GetFiles(ModelsDir, "*.json");
            var sig = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
            if (sig == _modelSig) return;
            _modelSig = sig;
            _models.Clear();
            EditorPalette.Reload();
            foreach (var f in files)
            {
                if (EditorPalette.Card(f) is not null) continue;
                if (InstrumentModel.Parse(File.ReadAllText(f), out var error) is { } m) _models[Path.GetFileNameWithoutExtension(f)] = m;
                else _status.Text = $"Modelo {Path.GetFileName(f)}: {error}.";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _modelSig = "?"; return; }
        var keep = _section.SelectedItem as string;
        var was = _loading; _loading = true;
        _section.Items.Clear(); _section.Items.Add("Todos");
        _section.Items.AddRange(Groups().Select(g => (object)g.Group).ToArray());
        _section.SelectedIndex = Math.Max(0, _section.Items.IndexOf(keep ?? "Relojes"));
        _loading = was;
        BuildPalette(); _paletteBar.Invalidate(); _canvas.Invalidate();
    }

    /// <summary>Los de versiones anteriores estaban en la carpeta de datos (models): pasan a Instrumentos.</summary>
    void MoveOldModels()
    {
        var old = Path.Combine(DataDir, "models");
        if (!Directory.Exists(old)) return;
        foreach (var f in Directory.GetFiles(old, "*.json"))
            if (Path.Combine(ModelsDir, Path.GetFileName(f)) is var to && !File.Exists(to)) File.Move(f, to);
    }

    void LoadBackground()
    {
        _background?.Dispose(); _background = null;
        try { if (File.Exists(BackgroundPath)) _background = Image.FromStream(new MemoryStream(File.ReadAllBytes(BackgroundPath))); }
        catch (Exception e) when (e is IOException or ArgumentException) { _status.Text = "No pude abrir el fondo."; }
        _canvas.Invalidate();
    }

    void RemoveBackground()
    {
        File.Delete(BackgroundPath);
        LoadBackground();
    }

    /// <summary>Los modelos que usan los cuadros de este diseño, para que viajen dentro del archivo.</summary>
    Dictionary<string, InstrumentModel>? UsedModels()
    {
        var used = new Dictionary<string, InstrumentModel>();
        foreach (var w in _doc.Widgets)
            if (ModelFor(w) is { } m) used[w.Style!] = m;
        return used.Count == 0 ? null : used;
    }

    /// <summary>Escribe a un temporal y lo mueve encima: el servidor nunca lee un archivo a medio escribir.</summary>
    void Send()
    {
        ReloadModels();
        var missing = _doc.Widgets.Where(w => w.Type == "custom" && ModelFor(w) is null).Select(w => w.Style).Distinct().ToList();
        if (missing.Count > 0) { _status.Text = $"No envié: falta el modelo {string.Join(", ", missing)}. Importalo en Ajustes."; return; }
        _doc.Cols = Cols;
        _doc.Models = UsedModels();
        var rows = _doc.Mode == "rows";
        _doc.Skin = rows ? Look.ForPhone() : null;
        _doc.Names = rows ? _live.SelectMany(h => h.Sensors).DistinctBy(s => s.Id).ToDictionary(s => s.Id, s => SensorNames.Es(s.Name)) : null;
        var tmp = _layoutPath + ".tmp";
        _doc.Images = UsedImages();
        _doc.Background = (!rows || _doc.RowsBackground == true) && File.Exists(BackgroundPath) ? Convert.ToBase64String(File.ReadAllBytes(BackgroundPath)) : null;
        var json = _doc.ToJson();
        _doc.Background = null; _doc.Images = null;
        // El celular corta los mensajes de más de 4 MB (WsClient.kt).
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 3_500_000) { _status.Text = "No envié: hay demasiadas imágenes. Quitá alguna."; return; }
        File.WriteAllText(tmp, json);
        File.Move(tmp, _layoutPath, true);
        _status.Text = $"Enviado a las {DateTime.Now:HH:mm:ss}. Si el celular está conectado, lo muestra en 1 segundo.";
    }

    /// <summary>Importa instrumentos (modelos .json) . Devuelve qué pasó con cada archivo.</summary>
    public string Import(string[] files)
    {
        var report = new List<string>();
        Directory.CreateDirectory(ModelsDir);
        foreach (var f in files)
        {
            var name = Path.GetFileNameWithoutExtension(f);
            try
            {
                if (!f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { report.Add($"{Path.GetFileName(f)}: no es un instrumento (.json)."); continue; }
                var json = File.ReadAllText(f);
                using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (InstrumentModel.Parse(json, out var error) is not null)
                {
                    File.WriteAllText(Path.Combine(ModelsDir, name + ".json"), json);
                    report.Add($"{name}: instrumento.");
                }
                else report.Add($"{name}: no se importó, {error}.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                report.Add($"{Path.GetFileName(f)}: no se pudo leer.");
            }
        }
        ReloadModels();
        return string.Join("\r\n", report);
    }

    /// <summary>La imagen como JPEG de lado y peso acotados, para que entre en un mensaje al celular.</summary>
    static byte[] Shrink(string path, int maxSide, int maxBytes)
    {
        using var source = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
        // Las fotos de celular guardan el giro aparte (etiqueta EXIF 0x0112).
        if (source.PropertyIdList.Contains(0x0112))
            source.RotateFlip(source.GetPropertyItem(0x0112)!.Value![0] switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone });
        var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        for (var side = maxSide; ; side = side * 3 / 4)
        {
            var k = Math.Min(1f, side / (float)Math.Max(source.Width, source.Height));
            using var small = new Bitmap(Math.Max(1, (int)(source.Width * k)), Math.Max(1, (int)(source.Height * k)));
            using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(source, 0, 0, small.Width, small.Height); }
            using var quality = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(Encoder.Quality, 78L) } };
            using var bytes = new MemoryStream();
            small.Save(bytes, jpeg, quality);
            if (bytes.Length > maxBytes) continue;
            return bytes.ToArray();
        }
    }

    /// <summary>El fondo recortado al centro para llenar la pantalla del celular, como lo muestra la app.</summary>
    void DrawBackground(Graphics g, Rectangle screen)
    {
        if (_background is not { } img) return;
        var k = Math.Max(screen.Width / (float)img.Width, screen.Height / (float)img.Height) * (float)Math.Clamp(_doc.BackgroundZoom ?? 1, 0.2, 5);
        float w = img.Width * k, h = img.Height * k;
        var state = g.Save();
        g.SetClip(screen, System.Drawing.Drawing2D.CombineMode.Intersect);
        g.DrawImage(img, screen.X + (screen.Width - w) / 2 + (float)(_doc.BackgroundX ?? 0) * screen.Width, screen.Y + (screen.Height - h) / 2 + (float)(_doc.BackgroundY ?? 0) * screen.Height, w, h);
        g.Restore(state);
    }
}
