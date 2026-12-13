package io.github.tur4no.pcmonitor

import android.graphics.Color
import org.json.JSONObject
import java.util.Locale

/** Búsqueda, texto y colores de los sensores que manda la PC. Lo usan la lista, las filas y los cuadros. */
object Sensors {
    /** El sensor de un widget: por `id`, o por `hw` (tipo de hardware) + `name` (+ `kind` si el nombre se repite). */
    fun find(m: JSONObject, w: JSONObject): JSONObject? {
        val id = w.optString("id"); val kind = w.optString("kind")
        val hs = m.getJSONArray("hardware")
        for (a in 0 until hs.length()) {
            val h = hs.getJSONObject(a)
            if (id.isEmpty() && h.getString("kind") != w.optString("hw")) continue
            val ss = h.getJSONArray("sensors")
            for (b in 0 until ss.length()) {
                val s = ss.getJSONObject(b)
                val hit = if (id.isNotEmpty()) s.getString("id") == id
                    else s.getString("name") == w.optString("name") && (kind.isEmpty() || s.getString("kind") == kind)
                if (hit) return s
            }
        }
        return null
    }

    /** Los sensores extra de un gráfico (campo `ids`), cada uno buscado por su id. */
    fun extras(m: JSONObject, w: JSONObject): List<JSONObject?> {
        val ids = w.optJSONArray("ids") ?: return emptyList()
        return List(ids.length()) { find(m, JSONObject().put("id", ids.getString(it))) }
    }

    /** "42.5 °C": manda la unidad del sensor; [unit] solo si el sensor no trae. Sin lectura, "sin dato". */
    fun text(s: JSONObject?, unit: String = ""): String =
        if (s == null || s.isNull("value")) "sin dato"
        else String.format(Locale.US, "%.1f %s", s.getDouble("value"), s.optString("unit").ifEmpty { unit })

    fun isTemp(s: JSONObject?) = s?.optString("kind") == "temperature"

    /** Nombres que se repiten dentro de un componente: a esos se les agrega el tipo. */
    fun repeatedNames(sensors: List<JSONObject>): Set<String> =
        sensors.groupingBy { it.getString("name") }.eachCount().filterValues { it > 1 }.keys

    /** Nombre para mostrar: "GPU Power" y "GPU Board Power" son % del límite, y un nombre repetido lleva su tipo. */
    fun title(s: JSONObject, repeated: Set<String>): String {
        val n = s.getString("name")
        if (s.getString("kind") == "load" && (n == "GPU Power" || n == "GPU Board Power")) return "$n (% del límite)"
        if (n !in repeated) return n
        return when (s.getString("kind")) { "temperature" -> "$n (temp.)"; "load" -> "$n (carga)"; "clock" -> "$n (reloj)"; "power" -> "$n (potencia)"; else -> n }
    }

    /** Color de cada tipo de componente en el modo simplificado. */
    fun rowColor(kind: String): Int = Color.parseColor(when (kind) {
        "gpu" -> "#5CCB7E"; "memory" -> "#F5B93C"; "storage" -> "#B59CF0"; "motherboard" -> "#F0905F"; else -> "#6AB0F0"
    })
}
