using System.Drawing.Drawing2D;
using System.Globalization;
using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// Dibuja un cuadro de la pantalla del celular en el editor (grilla y paleta). Mismo diseño que Tiles.kt en la app Android,
/// así que la vista previa se ve igual que lo que muestra el celular.
/// Reglas: el acento es el valor, el ámbar y el rojo solo avisan; trazos finos con punta redonda; los números van en monoespaciado.
/// </summary>
static partial class TilePainter
{
    const string Sans = "Segoe UI", Mono = "Consolas";

    /// <summary>Lo que muestra el cuadro: el valor del sensor, o una marca si todavía no tiene sensor.</summary>
    public sealed record Sample(double? Value, string Unit, bool Hot, bool NoSensor, IReadOnlyCollection<double> History, IReadOnlyList<IReadOnlyCollection<double>>? Extra = null)
    {
        /// <summary>La historia del sensor principal y la de cada sensor extra, en orden.</summary>
        public IReadOnlyList<IReadOnlyCollection<double>> Series => [History, .. Extra ?? Array.Empty<IReadOnlyCollection<double>>()];
    }

    public static void Paint(Graphics g, WidgetSpec w, RectangleF r, Sample s, IReadOnlyDictionary<string, string> theme, InstrumentModel? model = null, bool translucent = false, Image? cardImage = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        // Cada cuadro puede pisar tarjeta, aviso y letra del tema (el acento es w.Color).
        Color C(string key)
        {
            var own = key switch { "card" => w.Card, "warn" => w.Warn, "text" or "muted" => w.TextColor, _ => null };
            if (!string.IsNullOrEmpty(own)) try { return ColorTranslator.FromHtml(own); } catch (Exception) { }
            return ColorTranslator.FromHtml(theme[key]);
        }
        Color card = C("card"), accent = C("accent"), warn = C("warn"), fg = C("text"), muted = C("muted");
        var custom = false;
        if (!string.IsNullOrEmpty(w.Color)) try { accent = ColorTranslator.FromHtml(w.Color); custom = true; } catch (Exception) { }
        float W = r.Width, H = r.Height, u = Math.Min(W, H), pad = u * 0.1f, x = r.X, y = r.Y;
        if (w.Type != "title")
        {
            Fill(g, translucent && card.A == 255 ? Color.FromArgb(180, card) : card, r, u * 0.08f);
            if (cardImage is not null) CardPicture(g, cardImage, r, u * 0.08f, w);
        }

        var ink = s.Value is null ? muted : !string.IsNullOrEmpty(w.TextColor) ? fg : custom ? accent : s.Hot ? warn : fg;
        var shown = s.Value is double v ? $"{v.ToString("0.0", CultureInfo.InvariantCulture)} {s.Unit}".Trim() : s.NoSensor ? "sin sensor" : "sin dato";
        var label = w.Label ?? "";
        var frac = (float)Math.Clamp((s.Value ?? 0) / (w.Max ?? 100), 0, 1);
        // Con porcentaje de aviso, al llegar ahí todo el cuadro (cifra, arco, aguja) pasa al color de aviso.
        var limit = (float)((w.WarnAt ?? 85) / 100);
        if (w.WarnAt is not null && s.Value is not null && frac >= limit) (accent, ink) = (warn, warn);
        var track = Color.FromArgb(34, fg);

        switch (w.Type)
        {
            case "title":
                Txt(g, w.Text ?? "", accent, x, y, x + W, y + H, H * 0.5f, StringAlignment.Near, Sans); break;
            case "value" when w.Style == "compact":
                Txt(g, label, muted, x + pad, y, x + W * 0.5f, y + H, H * 0.3f, StringAlignment.Near, Sans);
                Txt(g, shown, ink, x + W * 0.5f, y, x + W - pad, y + H, H * 0.36f, StringAlignment.Far, Mono); break;
            case "value":
                Txt(g, label, muted, x + pad, y + pad * 0.6f, x + W - pad, y + H * 0.32f, H * 0.18f, StringAlignment.Near, Sans);
                Txt(g, shown, ink, x + pad, y + H * 0.3f, x + W - pad, y + H - pad * 0.6f, H * 0.42f, StringAlignment.Near, Mono); break;
            case "bar" when w.Style is "vbar" or "vsegments":
                VerticalBar(g, w.Style == "vsegments", r, frac, limit, accent, warn, track, muted, ink, label, shown); break;
            case "bar":
                Txt(g, label, muted, x + pad, y + pad * 0.6f, x + W * 0.55f, y + H * 0.55f, H * 0.22f, StringAlignment.Near, Sans);
                Txt(g, shown, ink, x + W * 0.45f, y + pad * 0.6f, x + W - pad, y + H * 0.55f, H * 0.26f, StringAlignment.Far, Mono);
                var t = H * 0.09f; var top = y + H - pad - t;
                if (w.Style == "segments")
                {
                    const int n = 12; var gap = (W - 2 * pad) * 0.02f; var sw = (W - 2 * pad - gap * (n - 1)) / n; var lit = (int)Math.Round(frac * n);
                    for (var i = 0; i < n; i++) using (var b = new SolidBrush(i < lit ? accent : track)) g.FillRectangle(b, x + pad + i * (sw + gap), top, sw, t);
                    break;
                }
                Fill(g, track, new RectangleF(x + pad, top, W - 2 * pad, t), t / 2);
                if (frac > 0) Fill(g, frac >= limit ? warn : accent, new RectangleF(x + pad, top, Math.Max(t, (W - 2 * pad) * frac), t), t / 2);
                break;
            case "gauge":
                Gauge(g, w, r, s, frac, accent, warn, fg, muted, ink, shown, label, track); break;
            case "ring":
                var labelH = label.Length == 0 ? 0f : H * 0.18f;
                var d = Math.Min(W - 2 * pad, H - labelH - 2 * pad);
                var stroke = d * 0.08f;
                float cx = x + W / 2, cy = y + (H - labelH) / 2;
                var arc = new RectangleF(cx - d / 2 + stroke / 2, cy - d / 2 + stroke / 2, d - stroke, d - stroke);
                using (var tk = new Pen(Color.FromArgb(90, muted), Math.Max(1f, d * 0.008f)))
                    for (var k = 0; k < 36; k++)
                    {
                        var a = k * Math.PI / 18; var r1 = d / 2 + stroke * 0.5f; var r2 = d / 2 + stroke * (k % 9 == 0 ? 1.2f : 0.9f);
                        g.DrawLine(tk, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
                    }
                Arc(g, arc, 135, 270, Well, stroke * 1.3f);
                Arc(g, arc, 135, 270, track, stroke);
                Arc(g, arc, 135, 270 * frac, frac >= limit ? warn : accent, stroke);
                Tip(g, cx, cy, (d - stroke) / 2, 135 + 270 * frac, stroke * 0.55f, frac >= limit ? warn : accent);
                Txt(g, shown, ink, cx - d * 0.35f, cy - d * 0.2f, cx + d * 0.35f, cy + d * 0.2f, d * 0.2f, StringAlignment.Center, Mono);
                Txt(g, label, muted, x + pad, y + H - labelH - pad * 0.3f, x + W - pad, y + H - pad * 0.3f, labelH * 0.8f, StringAlignment.Center, Sans); break;
            case "chart" when w.Style == "mini":
                Chart(g, w, s.Series, new RectangleF(x + pad, y + pad, W - 2 * pad, H - 2 * pad), accent); break;
            case "chart":
                Txt(g, label, muted, x + pad, y + pad * 0.6f, x + W * 0.5f, y + H * 0.3f, H * 0.15f, StringAlignment.Near, Sans);
                Txt(g, shown, ink, x + W * 0.4f, y + pad * 0.6f, x + W - pad, y + H * 0.3f, H * 0.17f, StringAlignment.Far, Mono);
                Chart(g, w, s.Series, new RectangleF(x + pad, y + H * 0.34f, W - 2 * pad, H * 0.66f - pad), accent); break;
            case "clock":
                Clock(g, w, r, u, pad, accent, fg, muted); break;
            case "custom" when model is not null:
                Custom(g, model, w, r, s, frac, C, accent, ink); break;
            case "custom":
                Txt(g, $"falta el modelo {w.Style}", muted, x + pad, y, x + W - pad, y + H, H * 0.14f, StringAlignment.Center, Sans); break;
        }
    }

    /// <summary>Colores de los sensores extra de un gráfico (el primero es el acento del cuadro). Los mismos que en el celular.</summary>
    static readonly Color[] SeriesColors = [Color.FromArgb(0x5C, 0xCB, 0x7E), Color.FromArgb(0xB5, 0x9C, 0xF0), Color.FromArgb(0xF0, 0x90, 0x5F), Color.FromArgb(0xF5, 0xB9, 0x3C), Color.FromArgb(0xE5, 0x48, 0x4D)];

    static void Chart(Graphics g, WidgetSpec w, IReadOnlyList<IReadOnlyCollection<double>> series, RectangleF p, Color accent)
    {
        var keep = Math.Max(2, w.Points ?? 60);
        var top = w.Max ?? Math.Max(series.SelectMany(h => h).DefaultIfEmpty(1).Max(), 1);
        // Líneas de referencia al 25, 50 y 75 %: finas y apenas visibles.
        using (var grid = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
            foreach (var k in new[] { 0.25f, 0.5f, 0.75f }) g.DrawLine(grid, p.X, p.Bottom - p.Height * k, p.Right, p.Bottom - p.Height * k);
        for (var si = 0; si < series.Count; si++)
            ChartLine(g, w, series[si], p, si == 0 ? accent : SeriesColors[(si - 1) % SeriesColors.Length], series.Count == 1, keep, top);
    }

    static void ChartLine(Graphics g, WidgetSpec w, IReadOnlyCollection<double> history, RectangleF p, Color accent, bool single, int keep, double top)
    {
        if (history.Count < 2) return;
        float Y(double v) => p.Bottom - p.Height * (float)Math.Clamp(v / top, 0, 1);
        if (single && w.Style == "bars")
        {
            var slot = p.Width / keep; var i = 0;
            using var b = new SolidBrush(accent);
            foreach (var v in history) { g.FillRectangle(b, p.X + i * slot, Y(v), Math.Max(1f, slot * 0.7f), p.Bottom - Y(v)); i++; }
            return;
        }
        var pts = history.Select((v, i) => new PointF(p.X + p.Width * i / (keep - 1f), Y(v))).ToArray();
        if (w.Style == "steps") pts = pts.SelectMany((q, i) => i == 0 ? new[] { q } : new[] { new PointF(q.X, pts[i - 1].Y), q }).ToArray();
        if (single && w.Style == "area")
        {
            using var fill = new SolidBrush(Color.FromArgb(36, accent));
            g.FillPolygon(fill, [.. pts, new PointF(pts[^1].X, p.Bottom), new PointF(p.X, p.Bottom)]);
        }
        using var pen = new Pen(accent, Math.Min(p.Width, p.Height) * 0.02f + 1.5f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, pts);
    }

    static void Clock(Graphics g, WidgetSpec w, RectangleF r, float u, float pad, Color accent, Color fg, Color muted)
    {
        float W = r.Width, H = r.Height, x = r.X, y = r.Y;
        var now = DateTime.Now;
        switch (w.Style)
        {
            case "analog":
                float cx = x + W / 2, cy = y + H / 2, rad = u / 2 - pad;
                using (var face = new SolidBrush(Well)) g.FillEllipse(face, cx - rad, cy - rad, 2 * rad, 2 * rad);
                using (var ring = new Pen(Color.FromArgb(60, fg), u * 0.012f)) g.DrawEllipse(ring, cx - rad, cy - rad, 2 * rad, 2 * rad);
                for (var k = 0; k < 60; k++)
                {
                    var a = k * Math.PI / 30; var major = k % 5 == 0;
                    using var tk = new Pen(major ? Color.FromArgb(220, fg) : Color.FromArgb(80, muted), major ? u * 0.012f : u * 0.005f);
                    var r1 = rad * (major ? 0.84f : 0.92f); var r2 = rad * 0.97f;
                    g.DrawLine(tk, cx + (float)Math.Sin(a) * r1, cy - (float)Math.Cos(a) * r1, cx + (float)Math.Sin(a) * r2, cy - (float)Math.Cos(a) * r2);
                }
                for (var k = 0; k < 12; k += 3)
                {
                    var a = k * Math.PI / 6; var nr = rad * 0.72f;
                    var nx = cx + (float)Math.Sin(a) * nr; var ny = cy - (float)Math.Cos(a) * nr;
                    Txt(g, (k == 0 ? 12 : k).ToString(CultureInfo.InvariantCulture), muted, nx - u * 0.06f, ny - u * 0.05f, nx + u * 0.06f, ny + u * 0.05f, u * 0.075f, StringAlignment.Center, Mono);
                }
                void Hand(double deg, float len, float width, Color c)
                {
                    var a = deg * Math.PI / 180;
                    using var p = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(p, cx, cy, cx + (float)Math.Sin(a) * rad * len, cy - (float)Math.Cos(a) * rad * len);
                }
                Hand((now.Hour % 12 + now.Minute / 60.0) * 30, 0.5f, u * 0.04f, fg);
                Hand((now.Minute + now.Second / 60.0) * 6, 0.78f, u * 0.025f, fg);
                Hand(now.Second * 6, 0.86f, u * 0.01f, accent); break;
            case "date":
                Txt(g, now.ToString("HH:mm"), fg, x + pad, y + H * 0.05f, x + W - pad, y + H * 0.65f, H * 0.45f, StringAlignment.Center, Mono);
                Txt(g, now.ToString("ddd d MMM", CultureInfo.CurrentCulture), muted, x + pad, y + H * 0.62f, x + W - pad, y + H * 0.95f, H * 0.17f, StringAlignment.Center, Sans); break;
            case "seconds":
                Txt(g, now.ToString("HH:mm:ss"), fg, x + pad, y, x + W - pad, y + H, H * 0.6f, StringAlignment.Center, Mono); break;
            default:
                Txt(g, now.ToString("HH:mm"), fg, x + pad, y, x + W - pad, y + H, H * 0.6f, StringAlignment.Center, Mono); break;
        }
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(0.5f, radius * 2);
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>La imagen llena la tarjeta desde el centro, con el aumento y el corrimiento del cuadro. Igual que en el celular.</summary>
    static void CardPicture(Graphics g, Image img, RectangleF r, float radius, WidgetSpec w)
    {
        var k = Math.Max(r.Width / img.Width, r.Height / img.Height) * (float)Math.Clamp(w.ImageZoom ?? 1, 0.2, 5);
        float iw = img.Width * k, ih = img.Height * k;
        using var path = Rounded(r, radius);
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        g.DrawImage(img, r.X + (r.Width - iw) / 2 + (float)(w.ImageX ?? 0) * r.Width, r.Y + (r.Height - ih) / 2 + (float)(w.ImageY ?? 0) * r.Height, iw, ih);
        g.Restore(state);
    }

    static void Fill(Graphics g, Color c, RectangleF r, float radius)
    {
        using var path = Rounded(r, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    /// <summary>Texto centrado en vertical dentro del rectángulo; si no entra, achica la letra.</summary>
    static void Txt(Graphics g, string s, Color c, float l, float t, float r, float b, float size, StringAlignment h, string face)
    {
        if (s.Length == 0 || r - l < 1 || size < 1) return;
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = h, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var probe = new Font(face, size, FontStyle.Regular, GraphicsUnit.Pixel);
        var m = g.MeasureString(s, probe, 10000, fmt).Width;
        using var font = new Font(face, Math.Max(1f, m > r - l ? size * (r - l) / m : size), FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(c);
        g.DrawString(s, font, brush, new RectangleF(l, t, r - l, b - t), fmt);
    }
}
