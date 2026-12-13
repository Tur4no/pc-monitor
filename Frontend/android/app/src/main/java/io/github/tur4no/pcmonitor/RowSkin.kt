package io.github.tur4no.pcmonitor

import android.graphics.Color
import android.graphics.Typeface
import org.json.JSONObject
import java.text.DecimalFormat
import java.text.DecimalFormatSymbols
import java.util.Locale

/** El aspecto del modo simplificado: la skin de la app de PC que viene en el diseño. Sin skin, queda como Grafito. */
class RowSkin(layout: JSONObject) {
    private val skin = layout.optJSONObject("skin") ?: JSONObject()
    private val names = layout.optJSONObject("names")
    private val groups = layout.optJSONObject("rowColors")

    val bg = color("bg", "#0F1214")
    /** La PC pidió la imagen de fondo de Instrumentos y la mandó. */
    val photo = layout.optBoolean("rowsBackground") && layout.optString("background").isNotEmpty()
    /** Con imagen, la tarjeta la deja ver (mismo valor que en la PC). */
    val card = color("card", "#1B1F23").let { if (photo) (it and 0x00FFFFFF) or (200 shl 24) else it }
    val ink = color("ink", "#EEF0F2")
    val muted = color("muted", "#A3A9B0")
    val track = color("track", "#343A40")
    val scale = skin.optString("scale").toFloatOrNull()?.coerceIn(0.85f, 1.15f) ?: 1f
    val font = face("font", "sans-serif", Typeface.NORMAL)
    val heading = face("font", "sans-serif", Typeface.BOLD)
    val title = face("title", "sans-serif", Typeface.NORMAL)
    val mono = face("mono", "monospace", Typeface.NORMAL)

    /** El color que se le puso al grupo en la PC; si no, el de su tipo de componente. */
    fun group(id: String, kind: String): Int =
        try { Color.parseColor(groups?.optString(id).orEmpty().ifEmpty { "-" }) } catch (_: IllegalArgumentException) { Sensors.rowColor(kind) }

    fun name(id: String): String? = names?.optString(id)?.ifEmpty { null }

    /** El número como lo escribe el editor: hasta un decimal y con el separador de la PC. */
    private val number = DecimalFormat("0.#", DecimalFormatSymbols(Locale.US).apply { decimalSeparator = skin.optString("dec").firstOrNull() ?: '.' })
    fun text(s: JSONObject) = "${number.format(s.getDouble("value"))} ${s.optString("unit")}".trim()

    private fun color(key: String, default: String) =
        try { Color.parseColor(skin.optString(key, default)) } catch (_: IllegalArgumentException) { Color.parseColor(default) }
    private fun face(key: String, default: String, style: Int) = Typeface.create(skin.optString(key, default), style)
}
