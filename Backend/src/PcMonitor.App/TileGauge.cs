using System.Drawing.Drawing2D;
using System.Globalization;
using PcMonitor.Protocol;

namespace PcMonitor.App;

// Medidores del editor (type "gauge": styles dial, zones, half, thermo). Mismo diseño que Tiles.kt en el celular.
// Sin aguja: la punta del arco es el puntero. Pozo oscuro debajo de cada arco, marcas cada 10 %, números en 0, 50 y 100 %.
static partial class TilePainter
{
    static readonly Color Red = Color.FromArgb(0xE5, 0x48, 0x4D);
    static readonly Color Well = Color.FromArgb(0x10, 0x13, 0x15);

    static void Gauge(Graphics g, WidgetSpec w, RectangleF r, Sample s, float frac, Color accent, Color warn, Color fg, Color muted, Color ink, string shown, string label, Color track)
    {
        float W = r.Width, H = r.Height, x = r.X, y = r.Y, pad = Math.Min(W, H) * 0.1f;
        var limit = (float)((w.WarnAt ?? 85) / 100);
        var tipColor = s.Value is null ? muted : frac >= limit ? warn : accent;
        var max = (float)(w.Max ?? 100);
        switch (w.Style)
        {
            case "hthermo":
                HorizontalThermo(g, r, frac, limit, accent, warn, muted, ink, track, max, shown, label); break;
            case "thermo":
                Txt(g, label, muted, x + pad, y + pad * 0.5f, x + W - pad, y + H * 0.12f, H * 0.07f, StringAlignment.Center, Sans);
                Txt(g, shown, ink, x + pad * 0.5f, y + H * 0.11f, x + W - pad * 0.5f, y + H * 0.22f, H * 0.09f, StringAlignment.Center, Mono);
                var bulb = Math.Min(W * 0.16f, H * 0.075f); var cx = x + W / 2; var bulbY = y + H - pad - bulb;
                var tubeW = bulb * 0.7f; var top = y + H * 0.27f;
                using (var wl = new SolidBrush(Well))
                {
                    g.FillRectangle(wl, cx - tubeW / 2 - 1f, top - 1f, tubeW + 2f, bulbY - top + 1f);
                    g.FillEllipse(wl, cx - bulb - 1f, bulbY - bulb - 1f, 2 * bulb + 2f, 2 * bulb + 2f);
                }
                using (var t = new SolidBrush(track))
                {
                    g.FillRectangle(t, cx - tubeW / 2, top, tubeW, bulbY - top);
                    g.FillEllipse(t, cx - bulb, bulbY - bulb, 2 * bulb, 2 * bulb);
                }
                var zone = frac < 0.6f ? accent : frac < limit ? warn : Red;
                using (var f = new SolidBrush(zone))
                {
                    g.FillEllipse(f, cx - bulb * 0.75f, bulbY - bulb * 0.75f, bulb * 1.5f, bulb * 1.5f);
                    var fill = (bulbY - top) * frac;
                    if (fill > 0) g.FillRectangle(f, cx - tubeW * 0.25f, bulbY - fill, tubeW * 0.5f, fill);
                }
                for (var k = 0; k <= 4; k++)
                {
                    var ty = top + (bulbY - bulb - top) * k / 4;
                    using (var tick = new Pen(Color.FromArgb(110, muted), 1.2f)) g.DrawLine(tick, cx + tubeW * 0.8f, ty, cx + tubeW * 1.2f, ty);
                    if (k % 2 == 0)
                        Txt(g, (max * (100 - 25 * k) / 100.0).ToString("0", CultureInfo.InvariantCulture), muted, cx + tubeW * 1.4f, ty - H * 0.025f, x + W, ty + H * 0.025f, H * 0.05f, StringAlignment.Near, Mono);
                }
                break;
            case "half":
                var rowH = H * 0.24f;
                var outer = Math.Min((W - 2 * pad) / 2, H - rowH - 2 * pad); var stroke = outer * 0.12f; var rad = outer - stroke / 2;
                float hx = x + W / 2, hy = y + pad + outer;
                var box = new RectangleF(hx - rad, hy - rad, 2 * rad, 2 * rad);
                Arc(g, box, 180, 180, Well, stroke * 1.3f);
                Arc(g, box, 180, 180, track, stroke);
                Arc(g, box, 180, 180 * frac, tipColor, stroke);
                Scale(g, hx, hy, rad, stroke, 180, 180, max, muted, outer * 0.1f, outside: false);
                Tip(g, hx, hy, rad, 180 + 180 * frac, stroke * 0.55f, tipColor);
                Txt(g, shown, ink, x + pad, hy + pad * 0.2f, x + W - pad, hy + pad * 0.2f + rowH * 0.6f, rowH * 0.6f, StringAlignment.Center, Mono);
                Txt(g, label, muted, x + pad, y + H - rowH * 0.6f, x + W - pad, y + H - pad * 0.3f, rowH * 0.5f, StringAlignment.Center, Sans);
                break;
            default:
                var labelH = label.Length == 0 ? 0f : H * 0.12f;
                var full = Math.Min(W - 2 * pad, H - labelH - 2 * pad);
                var d = full * 0.86f; // deja sitio para el número de arriba (50)
                var sk = d * 0.07f;
                float dx = x + W / 2, dy = y + pad + full / 2, dr = d / 2 - sk / 2;
                var arc = new RectangleF(dx - dr, dy - dr, 2 * dr, 2 * dr);
                Arc(g, arc, 135, 270, Well, sk * 1.3f);
                if (w.Style == "zones")
                {
                    Arc(g, arc, 135, 162, accent, sk);
                    Arc(g, arc, 297, 67.5f, warn, sk);
                    Arc(g, arc, 364.5f, 40.5f, Red, sk);
                }
                else
                {
                    Arc(g, arc, 135, 270, track, sk);
                    Arc(g, arc, 135, 270 * frac, tipColor, sk);
                }
                Scale(g, dx, dy, dr, sk, 135, 270, max, muted, d * 0.07f, outside: true);
                if (w.Style != "zones") Tip(g, dx, dy, dr, 135 + 270 * frac, sk * 0.55f, tipColor);
                Txt(g, shown, ink, dx - dr * 0.6f, dy + dr * 0.35f, dx + dr * 0.6f, dy + dr * 0.85f, d * 0.13f, StringAlignment.Center, Mono);
                Txt(g, label, muted, x + pad, y + H - labelH - pad * 0.3f, x + W - pad, y + H - pad * 0.3f, labelH * 0.8f, StringAlignment.Center, Sans);
                break;
        }
    }

    /// <summary>Escala: 11 marcas (cada 10 %), más marcadas en 0, 50 y 100 %, con su número en las marcadas.</summary>
    static void Scale(Graphics g, float cx, float cy, float rad, float sk, float start, float sweep, float max, Color muted, float fs, bool outside)
    {
        for (var k = 0; k <= 10; k++)
        {
            var major = k % 5 == 0;
            var a = (start + sweep * k / 10.0) * Math.PI / 180;
            var ca = (float)Math.Cos(a); var sa = (float)Math.Sin(a);
            var r1 = rad + sk * 0.9f; var r2 = rad + sk * (major ? 2.0f : 1.4f);
            using (var pen = new Pen(Color.FromArgb(major ? 200 : 90, muted), major ? Math.Max(1.5f, sk * 0.22f) : Math.Max(1f, sk * 0.14f)))
                g.DrawLine(pen, cx + ca * r1, cy + sa * r1, cx + ca * r2, cy + sa * r2);
            if (!major) continue;
            var lr = outside ? rad + sk * 2.8f : rad - sk * 2.6f;
            var lx = cx + ca * lr; var ly = cy + sa * lr;
            Txt(g, (max * k / 10.0).ToString("0", CultureInfo.InvariantCulture), muted, lx - fs * 1.6f, ly - fs * 0.5f, lx + fs * 1.6f, ly + fs * 0.5f, fs, StringAlignment.Center, Mono);
        }
    }

    /// <summary>Un arco con las puntas redondas (inicio en [start] grados, 0° = las 3 y sentido horario).</summary>
    static void Arc(Graphics g, RectangleF box, float start, float sweep, Color c, float width)
    {
        if (sweep <= 0.5f) return;
        using var p = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(p, box, start, sweep);
    }

    /// <summary>El punto de la punta del arco: es el único "puntero" del medidor. Lleva un borde oscuro para separarse del arco.</summary>
    static void Tip(Graphics g, float cx, float cy, float rad, float deg, float size, Color c)
    {
        var a = deg * Math.PI / 180;
        var px = cx + (float)Math.Cos(a) * rad; var py = cy + (float)Math.Sin(a) * rad;
        using var halo = new SolidBrush(Color.FromArgb(150, 0, 0, 0));
        g.FillEllipse(halo, px - size * 1.7f, py - size * 1.7f, 2 * size * 1.7f, 2 * size * 1.7f);
        using var b = new SolidBrush(c);
        g.FillEllipse(b, px - size, py - size, 2 * size, 2 * size);
    }
}
