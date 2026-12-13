using System.Globalization;

namespace PcMonitor.App;

// Termómetro horizontal del editor (type "gauge", style "hthermo"). Mismo diseño que Tiles.kt en el celular.
static partial class TilePainter
{
    static void HorizontalThermo(Graphics g, RectangleF r, float frac, float limit, Color accent, Color warn, Color muted, Color ink, Color track, float max, string shown, string label)
    {
        float W = r.Width, H = r.Height, x = r.X, y = r.Y, pad = Math.Min(W, H) * 0.1f;
        Txt(g, label, muted, x + pad, y + pad * 0.5f, x + W * 0.6f, y + H * 0.3f, H * 0.14f, StringAlignment.Near, Sans);
        Txt(g, shown, ink, x + W * 0.5f, y + pad * 0.5f, x + W - pad, y + H * 0.3f, H * 0.16f, StringAlignment.Far, Mono);
        var bulb = Math.Min(H * 0.2f, W * 0.075f); var cy = y + H * 0.62f; var left = x + pad + bulb; var right = x + W - pad;
        var tubeH = bulb * 0.7f; var len = right - left;
        using (var wl = new SolidBrush(Well))
        {
            g.FillRectangle(wl, left, cy - tubeH / 2 - 1f, len + 1f, tubeH + 2f);
            g.FillEllipse(wl, left - bulb - 1f, cy - bulb - 1f, 2 * bulb + 2f, 2 * bulb + 2f);
        }
        using (var t = new SolidBrush(track))
        {
            g.FillRectangle(t, left, cy - tubeH / 2, len, tubeH);
            g.FillEllipse(t, left - bulb, cy - bulb, 2 * bulb, 2 * bulb);
        }
        var zone = frac < 0.6f ? accent : frac < limit ? warn : Red;
        using (var f = new SolidBrush(zone))
        {
            g.FillEllipse(f, left - bulb * 0.75f, cy - bulb * 0.75f, bulb * 1.5f, bulb * 1.5f);
            var fill = len * frac;
            if (fill > 0) g.FillRectangle(f, left, cy - tubeH * 0.25f, fill, tubeH * 0.5f);
        }
        for (var k = 0; k <= 4; k++)
        {
            var tx = left + len * k / 4;
            using (var tick = new Pen(Color.FromArgb(110, muted), 1.2f)) g.DrawLine(tick, tx, cy + tubeH * 0.8f, tx, cy + tubeH * 1.2f);
            if (k % 2 == 0)
                Txt(g, (max * 25 * k / 100.0).ToString("0", CultureInfo.InvariantCulture), muted, tx - W * 0.1f, cy + tubeH * 1.3f, tx + W * 0.1f, y + H - pad * 0.3f, H * 0.07f, StringAlignment.Center, Mono);
        }
    }
}
