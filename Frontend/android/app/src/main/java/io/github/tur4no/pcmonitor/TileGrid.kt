package io.github.tur4no.pcmonitor

import android.content.Context
import android.view.View
import android.view.ViewGroup

/** Grilla de [cols] columnas de celdas cuadradas. Cada hijo trae en `tag` un IntArray(col, row, ancho, alto) en celdas. */
class TileGrid(ctx: Context, private val cols: Int, private val sides: Boolean = false) : ViewGroup(ctx) {
    private val gap = (4 * resources.displayMetrics.density).toInt()
    private fun spec(v: View) = v.tag as IntArray
    // Con laterales, la primera y la última columna miden la mitad. Mismo cálculo que el editor de la PC.
    private fun cellOf(width: Int) = width / (if (sides) cols - 1 else cols)
    private fun x(col: Int, cell: Int) = if (!sides) col * cell else if (col <= 0) 0 else if (col >= cols) (cols - 1) * cell else col * cell - cell / 2

    override fun onMeasure(widthSpec: Int, heightSpec: Int) {
        val total = MeasureSpec.getSize(widthSpec)
        val cell = cellOf(total)
        var rows = 0
        for (i in 0 until childCount) {
            val v = getChildAt(i); val s = spec(v)
            rows = maxOf(rows, s[1] + s[3])
            v.measure(MeasureSpec.makeMeasureSpec(x(s[0] + s[2], cell) - x(s[0], cell) - 2 * gap, MeasureSpec.EXACTLY), MeasureSpec.makeMeasureSpec(s[3] * cell - 2 * gap, MeasureSpec.EXACTLY))
        }
        setMeasuredDimension(total, rows * cell)
    }

    override fun onLayout(changed: Boolean, l: Int, t: Int, r: Int, b: Int) {
        val cell = cellOf(r - l)
        for (i in 0 until childCount) {
            val v = getChildAt(i); val s = spec(v)
            v.layout(x(s[0], cell) + gap, s[1] * cell + gap, x(s[0] + s[2], cell) - gap, (s[1] + s[3]) * cell - gap)
        }
    }
}
