package io.github.tur4no.pcmonitor

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.graphics.Typeface
import android.view.View
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Locale
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.sin

/** Colores del tema que usan los cuadros. */
class Palette(val card: Int, val accent: Int, val warn: Int, val fg: Int, val muted: Int, val bg: Int) {
    /** La paleta de un cuadro: sus colores propios (`card`, `warn`, `textColor`) pisan los del tema; la transparencia de la tarjeta se respeta. */
    fun over(w: JSONObject): Palette {
        fun own(key: String) = w.optString(key).takeIf { it.isNotEmpty() }?.let { try { if (it == "transparent") Color.TRANSPARENT else Color.parseColor(it) } catch (e: IllegalArgumentException) { null } }
        val face = own("card")?.let { if (it == Color.TRANSPARENT) it else (it and 0x00FFFFFF) or (card and 0xFF000000.toInt()) }
        return Palette(face ?: card, accent, own("warn") ?: warn, own("textColor") ?: fg, own("textColor") ?: muted, bg)
    }
}

/**
 * Un cuadro de la grilla: según `type` y `style` dibuja cifra, barra, anillo, gráfico, reloj o título.
 * Todo con Canvas, sin librerías, para que ande igual en Android 5. Mismo diseño que TilePainter.cs de la PC.
 * Reglas: el acento es el valor, el ámbar y el rojo solo avisan; trazos finos con punta redonda; los números van en monoespaciado.
 */
class Tile(ctx: Context, private val w: JSONObject, theme: Palette, private val model: JSONObject? = null, private val picture: Bitmap? = null) : View(ctx) {
    private val p = theme.over(w)
    private val type = w.optString("type")
    private val style = w.optString("style")
    private val label = w.optString("label")
    private val max = w.optDouble("max", Double.NaN)
    private val keep = w.optInt("points", 60).coerceAtLeast(2)
    // Historia de cada sensor del gráfico (el principal primero, luego los extra del campo "ids"): vive en el celular, no viaja por la red.
    private val series = List(1 + (w.optJSONArray("ids")?.length() ?: 0)) { ArrayDeque<Double>() }
    private var value: Double? = null
    private var unit = ""
    private var hot = false
    /** Sin conexión los valores quedan en gris, para que no se confundan con datos en vivo. */
    var stale = true
        set(v) { field = v; invalidate() }
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val box = RectF()
    private val path = Path()
    private val dateFormat = SimpleDateFormat("EEE d MMM", Locale.getDefault())
    private val timeFormat = SimpleDateFormat("HH:mm", Locale.getDefault())
    private val redraw = Runnable { invalidate() }
    private val track = 0x22FFFFFF
    private val well = 0xFF101315.toInt() // pozo oscuro debajo de cada arco: da profundidad
    private val red = 0xFFE5484D.toInt()
    /** Color propio del cuadro (campo `color` del diseño); si falta o está mal escrito, el acento del tema. */
    private val custom: Int? = w.optString("color").takeIf { it.isNotEmpty() }?.let { try { Color.parseColor(it) } catch (e: IllegalArgumentException) { null } }
    // Con porcentaje de aviso (`warnAt`), al llegar ahí todo el cuadro pasa al color de aviso.
    private val warnAt = w.optDouble("warnAt", Double.NaN)
    private val alert get() = !warnAt.isNaN() && !stale && value != null && frac() >= limit
    private val limit get() = if (warnAt.isNaN()) 0.85f else (warnAt / 100).toFloat()
    private val accent get() = if (alert) p.warn else custom ?: p.accent

    fun update(s: JSONObject?, more: List<JSONObject?> = emptyList()) {
        value = if (s == null || s.isNull("value")) null else s.getDouble("value")
        unit = s?.optString("unit").orEmpty().ifEmpty { w.optString("unit") } // manda el sensor: un `unit` fijo quedaba viejo al cambiarlo
        hot = s?.optString("kind") == "temperature"
        if (type == "chart" || type == "custom") (listOf(s) + more).forEachIndexed { i, x ->
            val v = x?.takeIf { !it.isNull("value") }?.getDouble("value") ?: return@forEachIndexed
            if (i < series.size) { series[i].addLast(v); while (series[i].size > keep) series[i].removeFirst() }
        }
        stale = false
    }

    private val ink get() = if (stale || value == null) p.muted else if (alert) p.warn else if (w.has("textColor")) p.fg else if (custom != null) accent else if (hot) p.warn else p.fg
    /** Verde (o el color propio) hasta 60 %, ámbar hasta 85 %, rojo después: lo usan las zonas y el termómetro. */
    private fun zone(f: Float) = if (f < 0.6f) accent else if (f < limit) p.warn else red
    /** Color del valor en arcos y barras: el acento, y ámbar solo cuando ya está casi al máximo. */
    private fun tipColor(f: Float) = if (stale || value == null) p.muted else if (f >= limit) p.warn else accent
    private fun shown() = value?.let { String.format(Locale.US, "%.1f %s", it, unit).trim() } ?: "sin dato"
    private fun frac() = ((value ?: 0.0) / (if (max.isNaN()) 100.0 else max)).coerceIn(0.0, 1.0).toFloat()
    /** Rótulo de escala: [pct] va de 0 a 100 y se pasa a la unidad máxima del cuadro. */
    private fun scaleLabel(pct: Double) = String.format(Locale.US, "%.0f", (if (max.isNaN()) 100.0 else max) * pct / 100.0)
    private fun alpha(color: Int, a: Int) = Color.argb(a, Color.red(color), Color.green(color), Color.blue(color))

    /** Escribe [s] centrado en vertical dentro del rectángulo; si no entra, achica la letra. Los números van en monoespaciado. */
    private fun text(c: Canvas, s: String, color: Int, l: Float, t: Float, r: Float, b: Float, size: Float, align: Paint.Align, mono: Boolean = false) {
        if (s.isEmpty() || r - l < 1f) return
        paint.style = Paint.Style.FILL; paint.color = color; paint.textAlign = align; paint.textSize = size
        paint.typeface = if (mono) Typeface.MONOSPACE else Typeface.DEFAULT
        val m = paint.measureText(s)
        if (m > r - l) paint.textSize = size * (r - l) / m
        val fm = paint.fontMetrics
        val x = when (align) { Paint.Align.LEFT -> l; Paint.Align.RIGHT -> r; else -> (l + r) / 2 }
        c.drawText(s, x, (t + b) / 2 - (fm.ascent + fm.descent) / 2, paint)
    }

    /** Un arco con puntas redondas: empieza en [start] grados (0° = las 3, sentido horario). */
    private fun arc(c: Canvas, start: Float, sweep: Float, color: Int, width: Float) {
        if (sweep <= 0.5f) return
        paint.style = Paint.Style.STROKE; paint.strokeWidth = width; paint.strokeCap = Paint.Cap.ROUND; paint.color = color
        c.drawArc(box, start, sweep, false, paint)
        paint.strokeCap = Paint.Cap.BUTT
    }

    /** La punta del arco: es el único puntero del medidor. Lleva un borde del color de la tarjeta para separarse del arco. */
    private fun tip(c: Canvas, cx: Float, cy: Float, rad: Float, deg: Float, size: Float, color: Int) {
        val a = Math.toRadians(deg.toDouble())
        val x = cx + cos(a).toFloat() * rad; val y = cy + sin(a).toFloat() * rad
        paint.style = Paint.Style.FILL; paint.color = p.card
        c.drawCircle(x, y, size * 1.7f, paint)
        paint.color = color
        c.drawCircle(x, y, size, paint)
    }

    /**
     * Escala de un medidor: 11 marcas (cada 10 %), más marcadas en 0, 50 y 100 %, con su número.
     * [outside] pone los números fuera del arco (velocímetro); si no, dentro (medio reloj).
     */
    private fun scale(c: Canvas, cx: Float, cy: Float, rad: Float, stroke: Float, start: Float, sweep: Float, fs: Float, outside: Boolean) {
        paint.style = Paint.Style.STROKE; paint.strokeCap = Paint.Cap.BUTT
        for (k in 0..10) {
            val major = k % 5 == 0
            val a = Math.toRadians((start + sweep * k / 10f).toDouble())
            val ca = cos(a).toFloat(); val sa = sin(a).toFloat()
            paint.strokeWidth = if (major) maxOf(1.5f, stroke * 0.22f) else maxOf(1f, stroke * 0.14f)
            paint.color = alpha(p.muted, if (major) 200 else 90)
            val r1 = rad + stroke * 0.9f; val r2 = rad + stroke * (if (major) 2.0f else 1.4f)
            c.drawLine(cx + ca * r1, cy + sa * r1, cx + ca * r2, cy + sa * r2, paint)
            if (major) {
                val lr = if (outside) rad + stroke * 2.8f else rad - stroke * 2.6f
                val lx = cx + ca * lr; val ly = cy + sa * lr
                text(c, scaleLabel(k * 10.0), p.muted, lx - fs * 1.6f, ly - fs * 0.5f, lx + fs * 1.6f, ly + fs * 0.5f, fs, Paint.Align.CENTER, mono = true)
            }
        }
    }

    /** La imagen de la tarjeta recortada al centro, con las mismas esquinas. */
    private fun drawPicture(c: Canvas, img: Bitmap, ww: Float, h: Float, radius: Float) {
        val k = maxOf(ww / img.width, h / img.height) * w.optDouble("imageZoom", 1.0).toFloat().coerceIn(0.2f, 5f)
        val iw = img.width * k; val ih = img.height * k
        box.set(0f, 0f, ww, h); path.reset(); path.addRoundRect(box, radius, radius, Path.Direction.CW)
        c.save(); c.clipPath(path)
        val left = (ww - iw) / 2 + w.optDouble("imageX", 0.0).toFloat() * ww
        val top = (h - ih) / 2 + w.optDouble("imageY", 0.0).toFloat() * h
        box.set(left, top, left + iw, top + ih)
        paint.alpha = 255; paint.isFilterBitmap = true
        c.drawBitmap(img, null, box, paint)
        c.restore()
    }

    override fun onDraw(c: Canvas) {
        val ww = width.toFloat(); val h = height.toFloat(); val u = min(ww, h); val pad = u * 0.1f
        if (type != "title") {
            paint.style = Paint.Style.FILL; paint.color = p.card
            c.drawRoundRect(0f, 0f, ww, h, u * 0.08f, u * 0.08f, paint)
            picture?.let { drawPicture(c, it, ww, h, u * 0.08f) }
        }
        when (type) {
            "title" -> text(c, w.optString("text"), accent, 0f, 0f, ww, h, h * 0.5f, Paint.Align.LEFT)
            "value" ->
                if (style == "compact") {
                    text(c, label, p.muted, pad, 0f, ww * 0.5f, h, h * 0.3f, Paint.Align.LEFT)
                    text(c, shown(), ink, ww * 0.5f, 0f, ww - pad, h, h * 0.36f, Paint.Align.RIGHT, mono = true)
                } else {
                    text(c, label, p.muted, pad, pad * 0.6f, ww - pad, h * 0.32f, h * 0.18f, Paint.Align.LEFT)
                    text(c, shown(), ink, pad, h * 0.3f, ww - pad, h - pad * 0.6f, h * 0.42f, Paint.Align.LEFT, mono = true)
                }
            "bar" -> if (style == "vbar" || style == "vsegments") vbar(c, ww, h, pad) else {
                text(c, label, p.muted, pad, pad * 0.6f, ww * 0.55f, h * 0.55f, h * 0.22f, Paint.Align.LEFT)
                text(c, shown(), ink, ww * 0.45f, pad * 0.6f, ww - pad, h * 0.55f, h * 0.26f, Paint.Align.RIGHT, mono = true)
                val t = h * 0.09f; val top = h - pad - t
                paint.style = Paint.Style.FILL
                if (style == "segments") {
                    val n = 12; val gap = (ww - 2 * pad) * 0.02f; val sw = (ww - 2 * pad - gap * (n - 1)) / n
                    val lit = Math.round(frac() * n)
                    for (i in 0 until n) { paint.color = if (i < lit) accent else track; c.drawRect(pad + i * (sw + gap), top, pad + i * (sw + gap) + sw, top + t, paint) }
                } else {
                    paint.color = track; c.drawRoundRect(pad, top, ww - pad, top + t, t / 2, t / 2, paint)
                    if (frac() > 0f) { paint.color = tipColor(frac()); c.drawRoundRect(pad, top, pad + maxOf(t, (ww - 2 * pad) * frac()), top + t, t / 2, t / 2, paint) }
                }
            }
            "gauge" -> when (style) { "thermo" -> thermo(c, ww, h, pad); "hthermo" -> hthermo(c, ww, h, pad); "half" -> half(c, ww, h, pad); else -> dial(c, ww, h, pad, style == "zones") }
            "ring" -> {
                val labelH = if (label.isEmpty()) 0f else h * 0.18f
                val d = min(ww - 2 * pad, h - labelH - 2 * pad)
                val stroke = d * 0.08f
                val cx = ww / 2; val cy = (h - labelH) / 2
                box.set(cx - d / 2 + stroke / 2, cy - d / 2 + stroke / 2, cx + d / 2 - stroke / 2, cy + d / 2 - stroke / 2)
                // Marcas por fuera del anillo, una cada 10 grados.
                paint.style = Paint.Style.STROKE; paint.strokeWidth = maxOf(1f, d * 0.008f); paint.color = alpha(p.muted, 90)
                for (k in 0 until 36) {
                    val a = Math.toRadians(k * 10.0)
                    val r1 = d / 2 + stroke * 0.5f; val r2 = d / 2 + stroke * (if (k % 9 == 0) 1.2f else 0.9f)
                    c.drawLine(cx + cos(a).toFloat() * r1, cy + sin(a).toFloat() * r1, cx + cos(a).toFloat() * r2, cy + sin(a).toFloat() * r2, paint)
                }
                arc(c, 135f, 270f, well, stroke * 1.3f)
                arc(c, 135f, 270f, track, stroke)
                arc(c, 135f, 270f * frac(), tipColor(frac()), stroke)
                tip(c, cx, cy, (d - stroke) / 2, 135f + 270f * frac(), stroke * 0.55f, tipColor(frac()))
                text(c, shown(), ink, cx - d * 0.35f, cy - d * 0.2f, cx + d * 0.35f, cy + d * 0.2f, d * 0.2f, Paint.Align.CENTER, mono = true)
                text(c, label, p.muted, pad, h - labelH - pad * 0.3f, ww - pad, h - pad * 0.3f, labelH * 0.8f, Paint.Align.CENTER)
            }
            "chart" -> {
                if (style == "mini") drawChart(c, pad, pad, ww - pad, h - pad) else {
                    text(c, label, p.muted, pad, pad * 0.6f, ww * 0.5f, h * 0.3f, h * 0.15f, Paint.Align.LEFT)
                    text(c, shown(), ink, ww * 0.4f, pad * 0.6f, ww - pad, h * 0.3f, h * 0.17f, Paint.Align.RIGHT, mono = true)
                    drawChart(c, pad, h * 0.34f, ww - pad, h - pad)
                }
            }
            "clock" -> drawClock(c, ww, h, u, pad)
            "custom" -> custom(c, ww, h)
        }
        if (type == "clock" || model?.optString("tipo").equals("reloj", true)) { removeCallbacks(redraw); postDelayed(redraw, 1000 - System.currentTimeMillis() % 1000) } // un solo pendiente, al segundo justo
    }

    /** Color de una pieza de un modelo: un nombre del tema o #RRGGBB / #AARRGGBB. */
    private fun named(name: String, f: Float) = when (name) {
        "accent" -> accent; "warn" -> p.warn; "red" -> red; "ink" -> ink
        "text" -> p.fg; "muted" -> p.muted; "card" -> p.card; "bg" -> p.bg
        "track" -> alpha(p.fg, 34); "well" -> well
        "value" -> tipColor(f)
        "zone" -> if (stale || value == null) p.muted else zone(f)
        else -> try { Color.parseColor(name) } catch (e: IllegalArgumentException) { p.muted }
    }

    /** Instrumento definido por archivo en la PC (Docs/Modelos.md). Mismo criterio que TileCustom.cs. */
    private fun custom(c: Canvas, ww: Float, h: Float) {
        val shapes = model?.optJSONArray("shapes") ?: return
        val u = min(ww, h) / 100f
        val f = frac()
        val number = value?.let { String.format(Locale.US, "%.1f", it) } ?: "--"
        for (i in 0 until shapes.length()) {
            val s = shapes.optJSONObject(i) ?: continue
            fun n(key: String) = s.optDouble(key, 0.0).toFloat()
            val x = n("x") / 100f * ww; val y = n("y") / 100f * h
            val sw = n("w") / 100f * ww; val sh = n("h") / 100f * h
            val rad = n("r") * u; val width = n("width") * u
            fun color(fallback: String) = named(s.optString("color", fallback), f)
            paint.style = Paint.Style.STROKE; paint.strokeCap = Paint.Cap.ROUND
            when (s.optString("t")) {
                "arc" -> if (rad > 0) { box.set(x - rad, y - rad, x + rad, y + rad); arc(c, n("start"), n("sweep") * (if (s.has("bind")) f else 1f), color("track"), if (width > 0) width else 6 * u) }
                "circle" -> if (rad > 0) { paint.color = color("muted"); paint.style = if (width > 0) Paint.Style.STROKE else Paint.Style.FILL; paint.strokeWidth = width; c.drawCircle(x, y, rad, paint) }
                "rect" -> {
                    val bind = s.optString("bind")
                    val bw = if (bind == "x") sw * f else sw
                    val bh = if (bind == "y") sh * f else sh
                    val top = if (bind == "y") y + sh - bh else y
                    if (bw >= 1 && bh >= 1) { val r = min(n("radius") * u, min(bw, bh) / 2); paint.style = Paint.Style.FILL; paint.color = color("track"); c.drawRoundRect(x, top, x + bw, top + bh, r, r, paint) }
                }
                "line" -> { paint.color = color("muted"); paint.strokeWidth = maxOf(1f, width); c.drawLine(x, y, n("x2") / 100f * ww, n("y2") / 100f * h, paint) }
                "needle" -> {
                    val now = Calendar.getInstance()
                    val time = when (s.optString("bind")) {
                        "hour" -> (now.get(Calendar.HOUR) + now.get(Calendar.MINUTE) / 60f) / 12f
                        "minute" -> (now.get(Calendar.MINUTE) + now.get(Calendar.SECOND) / 60f) / 60f
                        "second" -> now.get(Calendar.SECOND) / 60f
                        else -> null
                    }
                    val a = Math.toRadians((n("start") + n("sweep") * (time ?: f)).toDouble())
                    paint.color = color(if (time == null) "value" else "text"); paint.strokeWidth = maxOf(1f, width)
                    c.drawLine(x, y, x + cos(a).toFloat() * rad, y + sin(a).toFloat() * rad, paint)
                }
                "ticks" -> {
                    val count = s.optInt("count").coerceAtMost(200)
                    val inner = n("r2") * u
                    paint.strokeCap = Paint.Cap.BUTT; paint.color = color("muted"); paint.strokeWidth = maxOf(1f, width)
                    if (count > 1) for (k in 0 until count) {
                        val a = Math.toRadians((n("start") + n("sweep") * k / (count - 1)).toDouble())
                        val ca = cos(a).toFloat(); val sa = sin(a).toFloat()
                        c.drawLine(x + ca * inner, y + sa * inner, x + ca * rad, y + sa * rad, paint)
                    }
                }
                "graph" -> if (sw > 1 && sh > 1) { drawChart(c, x, y, x + sw, y + sh); paint.strokeCap = Paint.Cap.ROUND }
                "text" -> {
                    val raw = s.optString("text")
                    val t = raw.replace("{value}", number).replace("{unit}", unit).replace("{label}", label).replace("{time}", timeFormat.format(Calendar.getInstance().time)).replace("{date}", dateFormat.format(Calendar.getInstance().time))
                        .replace("{max}", java.text.DecimalFormat("0.##", java.text.DecimalFormatSymbols(Locale.US)).format(if (max.isNaN()) 100.0 else max))
                        .replace("{percent}", Math.round(f * 100).toString())
                    val align = when (s.optString("align")) { "left" -> Paint.Align.LEFT; "right" -> Paint.Align.RIGHT; else -> Paint.Align.CENTER }
                    text(c, t, color("text"), x, y, x + sw, y + sh, n("size") * u, align, mono = !raw.contains("{label}"))
                }
            }
        }
        paint.strokeCap = Paint.Cap.BUTT
    }

    /** Colores de los sensores extra de un gráfico (el primero es el acento del cuadro). Los mismos que en la PC. */
    private val seriesColors = intArrayOf(0xFF5CCB7E.toInt(), 0xFFB59CF0.toInt(), 0xFFF0905F.toInt(), 0xFFF5B93C.toInt(), 0xFFE5484D.toInt())

    private fun drawChart(c: Canvas, l: Float, t: Float, r: Float, b: Float) {
        if (series.all { it.size < 2 }) return
        val top = if (max.isNaN()) maxOf(series.maxOf { s -> s.maxOrNull() ?: 0.0 }, 1.0) else max
        // Líneas de referencia al 25, 50 y 75 %, finas y apenas visibles.
        paint.style = Paint.Style.STROKE; paint.strokeWidth = 1f; paint.color = alpha(p.muted, 50)
        for (k in 1..3) { val gy = b - (b - t) * k / 4f; c.drawLine(l, gy, r, gy, paint) }
        series.forEachIndexed { si, data -> drawSeries(c, data, if (si == 0) accent else seriesColors[(si - 1) % seriesColors.size], series.size == 1, l, t, r, b, top) }
        paint.strokeCap = Paint.Cap.BUTT; paint.strokeJoin = Paint.Join.MITER
    }

    /** Una línea (o barras y área, si es un solo sensor): [data] es la historia de ese sensor. */
    private fun drawSeries(c: Canvas, data: ArrayDeque<Double>, color: Int, single: Boolean, l: Float, t: Float, r: Float, b: Float, top: Double) {
        if (data.size < 2) return
        fun y(v: Double) = b - (b - t) * (v / top).coerceIn(0.0, 1.0).toFloat()
        paint.color = color
        if (single && style == "bars") {
            paint.style = Paint.Style.FILL
            val slot = (r - l) / keep
            data.forEachIndexed { i, v -> c.drawRect(l + i * slot, y(v), l + i * slot + maxOf(1f, slot * 0.7f), b, paint) }
            return
        }
        path.reset()
        var prev = 0f
        data.forEachIndexed { i, v ->
            val x = l + (r - l) * i / (keep - 1f)
            if (i == 0) path.moveTo(x, y(v)) else { if (style == "steps") path.lineTo(x, prev); path.lineTo(x, y(v)) }
            prev = y(v)
        }
        if (single && style == "area") {
            path.lineTo(l + (r - l) * (data.size - 1) / (keep - 1f), b); path.lineTo(l, b); path.close()
            paint.style = Paint.Style.FILL; paint.color = (accent and 0x00FFFFFF) or (36 shl 24)
            c.drawPath(path, paint)
            path.reset()
            data.forEachIndexed { i, v -> val x = l + (r - l) * i / (keep - 1f); if (i == 0) path.moveTo(x, y(v)) else { if (style == "steps") path.lineTo(x, prev); path.lineTo(x, y(v)) }; prev = y(v) }
        }
        paint.style = Paint.Style.STROKE; paint.color = color
        paint.strokeWidth = min(r - l, b - t) * 0.02f + 1.5f; paint.strokeCap = Paint.Cap.ROUND; paint.strokeJoin = Paint.Join.ROUND
        c.drawPath(path, paint)
        paint.strokeCap = Paint.Cap.BUTT; paint.strokeJoin = Paint.Join.MITER
    }

    /** Velocímetro (270°) o medidor de zonas: pozo oscuro, marcas cada 10 %, números en 0, 50 y 100 % y la punta como puntero. */
    private fun dial(c: Canvas, ww: Float, h: Float, pad: Float, zones: Boolean) {
        val labelH = if (label.isEmpty()) 0f else h * 0.12f
        val full = min(ww - 2 * pad, h - labelH - 2 * pad)
        val d = full * 0.86f // deja sitio para el número de arriba (50)
        val stroke = d * 0.07f; val cx = ww / 2; val cy = pad + full / 2; val rad = d / 2 - stroke / 2
        box.set(cx - rad, cy - rad, cx + rad, cy + rad)
        arc(c, 135f, 270f, well, stroke * 1.3f)
        if (zones) {
            arc(c, 135f, 162f, accent, stroke)
            arc(c, 297f, 67.5f, p.warn, stroke)
            arc(c, 364.5f, 40.5f, red, stroke)
        } else {
            arc(c, 135f, 270f, track, stroke)
            arc(c, 135f, 270f * frac(), tipColor(frac()), stroke)
        }
        scale(c, cx, cy, rad, stroke, 135f, 270f, d * 0.07f, outside = true)
        if (!zones) tip(c, cx, cy, rad, 135f + 270f * frac(), stroke * 0.55f, tipColor(frac()))
        text(c, shown(), ink, cx - rad * 0.6f, cy + rad * 0.35f, cx + rad * 0.6f, cy + rad * 0.85f, d * 0.13f, Paint.Align.CENTER, mono = true)
        text(c, label, p.muted, pad, h - labelH - pad * 0.3f, ww - pad, h - pad * 0.3f, labelH * 0.8f, Paint.Align.CENTER)
    }

    /** Medio reloj (180°): pozo, escala dentro del arco, el valor debajo del eje y el nombre abajo. */
    private fun half(c: Canvas, ww: Float, h: Float, pad: Float) {
        val rowH = h * 0.24f
        val outer = min((ww - 2 * pad) / 2, h - rowH - 2 * pad); val stroke = outer * 0.12f; val rad = outer - stroke / 2
        val cx = ww / 2; val cy = pad + outer
        box.set(cx - rad, cy - rad, cx + rad, cy + rad)
        arc(c, 180f, 180f, well, stroke * 1.3f)
        arc(c, 180f, 180f, track, stroke)
        arc(c, 180f, 180f * frac(), tipColor(frac()), stroke)
        scale(c, cx, cy, rad, stroke, 180f, 180f, outer * 0.1f, outside = false)
        tip(c, cx, cy, rad, 180f + 180f * frac(), stroke * 0.55f, tipColor(frac()))
        text(c, shown(), ink, pad, cy + pad * 0.2f, ww - pad, cy + pad * 0.2f + rowH * 0.6f, rowH * 0.6f, Paint.Align.CENTER, mono = true)
        text(c, label, p.muted, pad, h - rowH * 0.6f, ww - pad, h - pad * 0.3f, rowH * 0.5f, Paint.Align.CENTER)
    }

    /** Termómetro vertical: el nombre y el valor arriba, el tubo se llena de abajo hacia arriba y cambia de color con el calor. */
    private fun vbar(c: Canvas, ww: Float, h: Float, pad: Float) {
        text(c, label, p.muted, pad, pad * 0.5f, ww - pad, h * 0.16f, h * 0.1f, Paint.Align.LEFT)
        text(c, shown(), ink, pad, h * 0.15f, ww - pad, h * 0.3f, h * 0.12f, Paint.Align.LEFT, mono = true)
        val t = ww * 0.22f; val cx = ww / 2; val top = h * 0.36f; val bottom = h - pad
        paint.style = Paint.Style.FILL
        if (style == "vsegments") {
            val n = 12; val gap = (bottom - top) * 0.02f; val sh = (bottom - top - gap * (n - 1)) / n
            val lit = Math.round(frac() * n)
            for (i in 0 until n) { paint.color = if (i < lit) accent else track; c.drawRect(cx - t / 2, bottom - (i + 1) * sh - i * gap, cx + t / 2, bottom - i * sh - i * gap, paint) }
            return
        }
        paint.color = track; c.drawRoundRect(cx - t / 2, top, cx + t / 2, bottom, t / 2, t / 2, paint)
        if (frac() > 0f) { val fh = (bottom - top) * frac(); paint.color = tipColor(frac()); c.drawRoundRect(cx - t / 2, bottom - fh, cx + t / 2, bottom, t / 2, t / 2, paint) }
    }

    private fun hthermo(c: Canvas, ww: Float, h: Float, pad: Float) {
        text(c, label, p.muted, pad, pad * 0.5f, ww * 0.6f, h * 0.3f, h * 0.14f, Paint.Align.LEFT)
        text(c, shown(), ink, ww * 0.5f, pad * 0.5f, ww - pad, h * 0.3f, h * 0.16f, Paint.Align.RIGHT, mono = true)
        val bulb = min(h * 0.2f, ww * 0.075f); val cy = h * 0.62f; val left = pad + bulb; val right = ww - pad
        val tubeH = bulb * 0.7f; val len = right - left
        paint.style = Paint.Style.FILL; paint.color = well
        c.drawRoundRect(left, cy - tubeH / 2 - 1f, right + 1f, cy + tubeH / 2 + 1f, tubeH / 2, tubeH / 2, paint); c.drawCircle(left, cy, bulb + 1f, paint)
        paint.color = track
        c.drawRoundRect(left, cy - tubeH / 2, right, cy + tubeH / 2, tubeH / 2, tubeH / 2, paint); c.drawCircle(left, cy, bulb, paint)
        paint.color = zone(frac()); c.drawCircle(left, cy, bulb * 0.75f, paint)
        val fill = len * frac()
        if (fill > 0f) c.drawRoundRect(left, cy - tubeH * 0.25f, left + fill, cy + tubeH * 0.25f, tubeH * 0.25f, tubeH * 0.25f, paint)
        paint.style = Paint.Style.STROKE; paint.strokeWidth = 1.2f; paint.color = alpha(p.muted, 110)
        for (k in 0..4) {
            val x = left + len * k / 4
            c.drawLine(x, cy + tubeH * 0.8f, x, cy + tubeH * 1.2f, paint)
            if (k % 2 == 0) text(c, scaleLabel(25.0 * k), p.muted, x - ww * 0.1f, cy + tubeH * 1.3f, x + ww * 0.1f, h - pad * 0.3f, h * 0.07f, Paint.Align.CENTER, mono = true)
        }
    }

    private fun thermo(c: Canvas, ww: Float, h: Float, pad: Float) {
        text(c, label, p.muted, pad, pad * 0.5f, ww - pad, h * 0.12f, h * 0.07f, Paint.Align.CENTER)
        text(c, shown(), ink, pad * 0.5f, h * 0.11f, ww - pad * 0.5f, h * 0.22f, h * 0.09f, Paint.Align.CENTER, mono = true)
        val bulb = min(ww * 0.16f, h * 0.075f); val cx = ww / 2; val bulbY = h - pad - bulb
        val tubeW = bulb * 0.7f; val top = h * 0.27f
        paint.style = Paint.Style.FILL; paint.color = well
        c.drawRoundRect(cx - tubeW / 2 - 1f, top - 1f, cx + tubeW / 2 + 1f, bulbY, tubeW / 2 + 1f, tubeW / 2 + 1f, paint); c.drawCircle(cx, bulbY, bulb + 1f, paint)
        paint.color = track
        c.drawRoundRect(cx - tubeW / 2, top, cx + tubeW / 2, bulbY, tubeW / 2, tubeW / 2, paint); c.drawCircle(cx, bulbY, bulb, paint)
        paint.color = zone(frac()); c.drawCircle(cx, bulbY, bulb * 0.75f, paint)
        val fill = (bulbY - top) * frac()
        if (fill > 0f) c.drawRoundRect(cx - tubeW * 0.25f, bulbY - fill, cx + tubeW * 0.25f, bulbY, tubeW * 0.25f, tubeW * 0.25f, paint)
        paint.style = Paint.Style.STROKE; paint.strokeWidth = 1.2f; paint.color = alpha(p.muted, 110)
        for (k in 0..4) {
            val y = top + (bulbY - bulb - top) * k / 4
            c.drawLine(cx + tubeW * 0.8f, y, cx + tubeW * 1.2f, y, paint)
            if (k % 2 == 0) text(c, scaleLabel(100.0 - 25.0 * k), p.muted, cx + tubeW * 1.4f, y - h * 0.025f, ww, y + h * 0.025f, h * 0.05f, Paint.Align.LEFT, mono = true)
        }
    }

    private fun drawClock(c: Canvas, ww: Float, h: Float, u: Float, pad: Float) {
        val now = Calendar.getInstance()
        val hh = now.get(Calendar.HOUR_OF_DAY); val mm = now.get(Calendar.MINUTE); val ss = now.get(Calendar.SECOND)
        when (style) {
            "analog" -> {
                val cx = ww / 2; val cy = h / 2; val rad = u / 2 - pad
                paint.style = Paint.Style.FILL; paint.color = well; c.drawCircle(cx, cy, rad, paint)
                paint.style = Paint.Style.STROKE; paint.color = alpha(p.fg, 60); paint.strokeWidth = u * 0.012f
                c.drawCircle(cx, cy, rad, paint)
                // 60 marcas por minuto; las de las horas son más largas y claras.
                for (k in 0 until 60) {
                    val a = k * Math.PI / 30; val major = k % 5 == 0
                    paint.color = alpha(if (major) p.fg else p.muted, if (major) 220 else 80)
                    paint.strokeWidth = if (major) u * 0.012f else u * 0.005f
                    val r1 = rad * (if (major) 0.84f else 0.92f); val r2 = rad * 0.97f
                    c.drawLine(cx + sin(a).toFloat() * r1, cy - cos(a).toFloat() * r1, cx + sin(a).toFloat() * r2, cy - cos(a).toFloat() * r2, paint)
                }
                for (k in 0 until 12 step 3) {
                    val a = k * Math.PI / 6; val nr = rad * 0.72f
                    val nx = cx + sin(a).toFloat() * nr; val ny = cy - cos(a).toFloat() * nr
                    text(c, (if (k == 0) 12 else k).toString(), p.muted, nx - u * 0.06f, ny - u * 0.05f, nx + u * 0.06f, ny + u * 0.05f, u * 0.075f, Paint.Align.CENTER, mono = true)
                }
                fun hand(deg: Float, len: Float, width: Float, color: Int) {
                    val a = Math.toRadians(deg.toDouble())
                    paint.style = Paint.Style.STROKE; paint.color = color; paint.strokeWidth = width; paint.strokeCap = Paint.Cap.ROUND
                    c.drawLine(cx, cy, cx + sin(a).toFloat() * rad * len, cy - cos(a).toFloat() * rad * len, paint)
                    paint.strokeCap = Paint.Cap.BUTT
                }
                hand((hh % 12 + mm / 60f) * 30f, 0.5f, u * 0.04f, p.fg)
                hand((mm + ss / 60f) * 6f, 0.78f, u * 0.025f, p.fg)
                hand(ss * 6f, 0.86f, u * 0.01f, accent)
            }
            "date" -> {
                text(c, String.format(Locale.US, "%02d:%02d", hh, mm), p.fg, pad, h * 0.05f, ww - pad, h * 0.65f, h * 0.45f, Paint.Align.CENTER, mono = true)
                text(c, dateFormat.format(now.time), p.muted, pad, h * 0.62f, ww - pad, h * 0.95f, h * 0.17f, Paint.Align.CENTER)
            }
            "seconds" -> text(c, String.format(Locale.US, "%02d:%02d:%02d", hh, mm, ss), p.fg, pad, 0f, ww - pad, h, h * 0.6f, Paint.Align.CENTER, mono = true)
            else -> text(c, String.format(Locale.US, "%02d:%02d", hh, mm), p.fg, pad, 0f, ww - pad, h, h * 0.6f, Paint.Align.CENTER, mono = true)
        }
    }
}

