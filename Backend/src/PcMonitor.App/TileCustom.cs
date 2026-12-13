using System.Drawing.Drawing2D;
using System.Globalization;
using PcMonitor.Protocol;

namespace PcMonitor.App;

// Dibuja un instrumento definido por archivo. Mismo criterio que custom() de Tiles.kt en el celular.
static partial class TilePainter
{
    static void Custom(Graphics g, InstrumentModel m, WidgetSpec w, RectangleF r, Sample s, float frac, Func<string, Color> theme, Color accent, Color ink)
    {
        float u = Math.Min(r.Width, r.Height) / 100f;
        var red = Color.FromArgb(0xE5, 0x48, 0x4D);
        Color Of(string? name, string fallback)
        {
            var c = name ?? fallback;
            if (c.StartsWith('#'))
            {
                var argb = uint.Parse(c.AsSpan(1), NumberStyles.HexNumber);
                return Color.FromArgb(unchecked((int)(c.Length == 7 ? argb | 0xFF000000 : argb)));
            }
            return c switch
            {
                "accent" => accent, "red" => red, "ink" => ink,
                "track" => Color.FromArgb(34, theme("text")), "well" => Well,
                "value" => frac >= (float)((w.WarnAt ?? 85) / 100) ? theme("warn") : accent,
                "zone" => frac < 0.6f ? accent : frac < (float)((w.WarnAt ?? 85) / 100) ? theme("warn") : red,
                _ => theme(c),
            };
        }
        var shown = s.Value is double v ? v.ToString("0.0", CultureInfo.InvariantCulture) : "--";
        foreach (var p in m.Shapes)
        {
            float x = r.X + (float)p.X / 100f * r.Width, y = r.Y + (float)p.Y / 100f * r.Height;
            float pw = (float)p.W / 100f * r.Width, ph = (float)p.H / 100f * r.Height;
            float rad = (float)p.R * u, width = (float)p.Width * u;
            switch (p.T)
            {
                case "arc" when rad > 0:
                    Arc(g, new RectangleF(x - rad, y - rad, 2 * rad, 2 * rad), (float)p.Start, (float)p.Sweep * (p.Bind is null ? 1 : frac), Of(p.Color, "track"), width > 0 ? width : 6 * u); break;
                case "circle" when rad > 0:
                    if (width > 0) { using var pen = new Pen(Of(p.Color, "muted"), width); g.DrawEllipse(pen, x - rad, y - rad, 2 * rad, 2 * rad); }
                    else { using var b = new SolidBrush(Of(p.Color, "muted")); g.FillEllipse(b, x - rad, y - rad, 2 * rad, 2 * rad); }
                    break;
                case "rect":
                    var box = p.Bind == "x" ? new RectangleF(x, y, pw * frac, ph) : p.Bind == "y" ? new RectangleF(x, y + ph * (1 - frac), pw, ph * frac) : new RectangleF(x, y, pw, ph);
                    if (box.Width >= 1 && box.Height >= 1) Fill(g, Of(p.Color, "track"), box, Math.Min((float)p.Radius * u, Math.Min(box.Width, box.Height) / 2));
                    break;
                case "line":
                    using (var pen = new Pen(Of(p.Color, "muted"), Math.Max(1f, width)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, x, y, r.X + (float)p.X2 / 100f * r.Width, r.Y + (float)p.Y2 / 100f * r.Height);
                    break;
                case "needle":
                    var now = DateTime.Now;
                    double? time = p.Bind switch { "hour" => (now.Hour % 12 + now.Minute / 60.0) / 12, "minute" => (now.Minute + now.Second / 60.0) / 60, "second" => now.Second / 60.0, _ => null };
                    var a = (p.Start + p.Sweep * (time ?? frac)) * Math.PI / 180;
                    using (var pen = new Pen(Of(p.Color, time is null ? "value" : "text"), Math.Max(1f, width)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, x, y, x + (float)Math.Cos(a) * rad, y + (float)Math.Sin(a) * rad);
                    break;
                case "ticks" when p.Count > 1:
                    using (var pen = new Pen(Of(p.Color, "muted"), Math.Max(1f, width)))
                        for (var k = 0; k < p.Count; k++)
                        {
                            var t = (p.Start + p.Sweep * k / (p.Count - 1)) * Math.PI / 180;
                            float cos = (float)Math.Cos(t), sin = (float)Math.Sin(t), inner = (float)p.R2 * u;
                            g.DrawLine(pen, x + cos * inner, y + sin * inner, x + cos * rad, y + sin * rad);
                        }
                    break;
                case "graph" when pw > 1 && ph > 1:
                    Chart(g, w, s.Series, new RectangleF(x, y, pw, ph), accent); break;
                case "text":
                    var text = (p.Text ?? "").Replace("{value}", shown).Replace("{unit}", s.Unit).Replace("{label}", w.Label ?? "").Replace("{time}", DateTime.Now.ToString("HH:mm")).Replace("{date}", DateTime.Now.ToString("ddd d MMM", CultureInfo.CurrentCulture))
                        .Replace("{max}", (w.Max ?? 100).ToString("0.##", CultureInfo.InvariantCulture)).Replace("{percent}", Math.Round(frac * 100).ToString(CultureInfo.InvariantCulture));
                    var align = p.Align == "left" ? StringAlignment.Near : p.Align == "right" ? StringAlignment.Far : StringAlignment.Center;
                    Txt(g, text, Of(p.Color, "text"), x, y, x + pw, y + ph, (float)p.Size * u, align, p.Text?.Contains("{label}") == true ? Sans : Mono); break;
            }
        }
    }
}
