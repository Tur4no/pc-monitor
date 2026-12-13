package io.github.tur4no.pcmonitor

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.util.concurrent.ConcurrentHashMap

/**
 * Mantiene la conexión con la PC: hello con código la primera vez, resume con token después,
 * y reconecta solo si se corta. Los callbacks llegan desde un hilo de fondo.
 *
 * Nada de la sesión (IP, token, Wi-Fi, diseño) se escribe en disco: vive solo en memoria,
 * así cerrar la app (aunque el sistema la mate) deja al celular sin clave. En disco quedan solo la preferencia de pantalla completa y el JSON de los instrumentos.
 */
class PcLink(
    ctx: Context,
    private val onState: (String) -> Unit,
    private val onSensors: (JSONObject) -> Unit,
    private val onFatal: () -> Unit, // hay que volver al formulario: código malo, token revocado, etc.
    private val onLayout: (JSONObject) -> Unit = {}, // diseño de pantalla que manda la PC
    private val onBusy: () -> Unit = {}, // está llegando un mensaje pesado
) {
    private val prefs = ctx.getSharedPreferences("pcmonitor", Context.MODE_PRIVATE)
    private val session = ConcurrentHashMap<String, Any>() // solo en memoria
    private val models = ctx.getSharedPreferences("instrumentos", Context.MODE_PRIVATE) // huella → JSON del instrumento
    @Volatile private var running = false
    @Volatile private var ws: WsClient? = null
    private var thread: Thread? = null
    @Volatile private var pairSsid: String? = null

    init {
        // Versiones anteriores guardaban la sesión en disco: se borra lo que quedó.
        prefs.edit().remove("host").remove("port").remove("token").remove("ssid").remove("layout").apply()
    }

    private fun put(key: String, value: Any?) { if (value == null) session.remove(key) else session[key] = value }

    val savedHost: String get() = session["host"] as? String ?: ""
    val hasToken: Boolean get() = session["token"] != null
    /** Último diseño recibido: se dibuja al abrir la app, antes de que llegue el de la PC. */
    val savedLayout: String? get() = session["layout"] as? String
    /** Wi-Fi donde se emparejó; si cambia, la app avisa antes de reconectar. */
    val savedSsid: String? get() = session["ssid"] as? String
    val savedPort: Int get() = session["port"] as? Int ?: 8787
    /** Huella del certificado de la PC emparejada. */
    val savedPin: String? get() = session["pin"] as? String

    /** Con [code] empareja; sin código usa el token guardado. */
    fun start(host: String, port: Int, code: String?, pin: String, ssid: String? = null) {
        stop()
        put("host", host); put("port", port); put("pin", pin)
        pairSsid = ssid
        running = true
        // El hilo se guarda antes de arrancar: así mine() lo reconoce desde la primera vuelta.
        Thread { loop(host, port, code, pin) }.also { thread = it; it.isDaemon = true; it.start() }
    }

    /** Falso para un hilo viejo que siguió vivo: si no, se reconecta y le pisa la conexión al nuevo. */
    private fun mine() = running && thread === Thread.currentThread()

    fun stop() {
        running = false
        ws?.close()
        thread?.let { it.interrupt(); it.join(2000) } // despierta al que espera para reintentar
    }


    /** Al cerrar la app se borra toda la sesión de memoria. Solo sobrevive la preferencia de pantalla completa. */
    fun wipe() { stop(); session.clear() }

    /** Además de la sesión, borra la preferencia guardada: el celular queda como recién instalado. */
    fun eraseAll() { wipe(); prefs.edit().clear().commit(); models.edit().clear().commit() }

    var fullscreen: Boolean
        get() = prefs.getBoolean("fullscreen", true)
        set(on) { prefs.edit().putBoolean("fullscreen", on).apply() }

    // shortcut: hello tiene tope de 4 KB; con más de 100 instrumentos guardados habría que mandar la lista aparte.
    private fun have() = JSONArray(models.all.keys.take(100))

    /** La PC manda solo los instrumentos nuevos: se guardan y el resto se completa con los que ya están. */
    private fun restoreModels(layout: JSONObject) {
        val ids = layout.optJSONObject("modelIds") ?: return
        val got = layout.optJSONObject("models")
        val full = JSONObject()
        val edit = models.edit()
        val used = HashSet<String>()
        for (name in ids.keys()) {
            val id = ids.getString(name); used.add(id)
            val model = got?.optJSONObject(name)?.also { edit.putString(id, it.toString()) }
                ?: models.getString(id, null)?.let { JSONObject(it) }
            if (model != null) full.put(name, model)
        }
        if (models.all.size + used.size > 100) models.all.keys.filter { it !in used }.forEach { edit.remove(it) }
        edit.apply()
        layout.put("models", full)
    }

    private fun loop(host: String, port: Int, firstCode: String?, pin: String) {
        var code = firstCode
        var wait = 2000L
        while (mine()) {
            val token = session["token"] as? String
            if (token == null && code == null) { onState("Falta el código de emparejamiento"); onFatal(); return }
            onState(if (wait == 2000L && code != null) "Conectando…" else "Reconectando…")
            val c = WsClient(host, port, pin)
            ws = c
            c.onBig = onBusy
            try {
                c.connect()
                // Un código recién ingresado gana sobre un token guardado que puede estar viejo.
                if (token != null && code == null) c.send(JSONObject().put("v", 1).put("type", "resume").put("token", token).put("have", have()).toString())
                else c.send(JSONObject().put("v", 1).put("type", "hello").put("code", code)
                    .put("deviceName", android.os.Build.MODEL).put("have", have()).apply { pairSsid?.let { put("ssid", it) } }.toString())
                code = null // el código es de un solo uso: nunca se reenvía
                wait = 2000L
                while (mine()) {
                    val msg = JSONObject(c.receive() ?: break)
                    when (msg.optString("type")) {
                        "welcome" -> { msg.optString("token").takeIf { it.isNotEmpty() }
                            ?.let { put("token", it); put("ssid", pairSsid) }
                            onState("Conectado a ${msg.optString("pcName")}") }
                        "sensors" -> onSensors(msg)
                        "layout" -> { restoreModels(msg); put("layout", msg.toString()); onLayout(msg) }
                        "error" -> { if (fatal(msg)) return }
                    }
                }
            } catch (e: Exception) {
                android.util.Log.w("PcMonitor", "conexión cortada: ${e.javaClass.simpleName} ${e.message}")
                // Otro certificado: la PC se reinició (su clave es nueva cada vez) o alguien se puso en el medio. No se reintenta.
                if (mine() && generateSequence<Throwable>(e) { it.cause }.any { it is java.security.cert.CertificateException }) {
                    put("token", null); put("layout", null); put("pin", null)
                    onState("La PC cambió desde que la emparejaste: escaneá el QR de nuevo")
                    running = false; onFatal(); return
                }
                if (mine()) onState("Sin conexión (${e.javaClass.simpleName}). Reintentando…")
            } finally { c.close() }
            if (mine()) { try { Thread.sleep(wait) } catch (_: InterruptedException) { return } }
            wait = minOf(wait * 2, 10000L)
        }
    }

    /** true si no tiene sentido reintentar sin que el usuario haga algo. */
    private fun fatal(e: JSONObject): Boolean {
        val code = e.optString("code")
        if (code == "token_invalid" || code == "server_closed") put("token", null)
        if (code == "server_closed") put("layout", null)
        onState(if (code == "server_closed") e.optString("message") else "${e.optString("message")} (${code})")
        if (code != "rate_limited") running = false // el resto exige código nuevo o arreglar la red
        if (mine()) try { Thread.sleep(30000) } catch (_: InterruptedException) {}
        if (!mine()) onFatal()
        return !mine()
    }
}
