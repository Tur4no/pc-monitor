package io.github.tur4no.pcmonitor

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.view.View

/** Barra de carga: el relleno ocupa [frac] (0 a 1) del ancho. Se dibuja a mano para andar igual en Android 5. */
class BarView(ctx: Context, private val fill: Int, private val track: Int) : View(ctx) {
    var frac = 0f
        set(v) { field = v.coerceIn(0f, 1f); invalidate() }
    private val paint = Paint()

    override fun onDraw(c: Canvas) {
        paint.color = track; c.drawRect(0f, 0f, width.toFloat(), height.toFloat(), paint)
        paint.color = fill; c.drawRect(0f, 0f, width * frac, height.toFloat(), paint)
    }
}

/** Gráfico de línea con las últimas [keep] muestras; la historia vive en el celular y no se manda por la red. */
class ChartView(ctx: Context, color: Int, private val max: Double?, private val keep: Int) : View(ctx) {
    private val data = ArrayDeque<Double>()
    private val path = Path()
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        this.color = color; style = Paint.Style.STROKE; strokeWidth = 3f * resources.displayMetrics.density
    }

    fun add(v: Double) {
        data.addLast(v)
        while (data.size > keep) data.removeFirst()
        invalidate()
    }

    override fun onDraw(c: Canvas) {
        if (data.size < 2) return
        val top = max ?: maxOf(data.max(), 1.0)
        path.reset()
        data.forEachIndexed { i, v ->
            val x = width * i / (keep - 1f)
            val y = height - (height * (v / top).coerceIn(0.0, 1.0)).toFloat()
            if (i == 0) path.moveTo(x, y) else path.lineTo(x, y)
        }
        c.drawPath(path, paint)
    }
}
