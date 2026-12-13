namespace PcMonitor.App;

// Barra y segmentos verticales del editor (type "bar", styles "vbar" y "vsegments"). Mismo diseño que Tiles.kt en el celular.
static partial class TilePainter
{
    static void VerticalBar(Graphics g, bool segments, RectangleF r, float frac, float limit, Color accent, Color warn, Color track, Color muted, Color ink, string label, string shown)
    {
        float W = r.Width, H = r.Height, x = r.X, y = r.Y, pad = Math.Min(W, H) * 0.1f;
        Txt(g, label, muted, x + pad, y + pad * 0.5f, x + W - pad, y + H * 0.16f, H * 0.1f, StringAlignment.Near, Sans);
        Txt(g, shown, ink, x + pad, y + H * 0.15f, x + W - pad, y + H * 0.3f, H * 0.12f, StringAlignment.Near, Mono);
        var t = W * 0.22f; var cx = x + W / 2; var top = y + H * 0.36f; var bottom = y + H - pad;
        if (segments)
        {
            const int n = 12; var gap = (bottom - top) * 0.02f; var sh = (bottom - top - gap * (n - 1)) / n; var lit = (int)Math.Round(frac * n);
            for (var i = 0; i < n; i++)
                using (var b = new SolidBrush(i < lit ? accent : track)) g.FillRectangle(b, cx - t / 2, bottom - (i + 1) * sh - i * gap, t, sh);
            return;
        }
        Fill(g, track, new RectangleF(cx - t / 2, top, t, bottom - top), t / 2);
        if (frac > 0) { var fh = (bottom - top) * frac; Fill(g, frac >= limit ? warn : accent, new RectangleF(cx - t / 2, bottom - fh, t, fh), t / 2); }
    }
}
