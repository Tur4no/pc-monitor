package io.github.tur4no.pcmonitor

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.ColorFilter
import android.graphics.Paint
import android.graphics.PixelFormat
import android.graphics.RectF
import android.graphics.Typeface
import android.graphics.drawable.Drawable
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.inputmethod.InputMethodManager
import android.view.MotionEvent
import android.widget.CheckBox
import com.google.zxing.integration.android.IntentIntegrator
import android.text.InputType
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.ScrollView
import android.widget.TextView
import android.content.pm.ActivityInfo
import org.json.JSONArray
import org.json.JSONObject

private const val GRACE_MS = 15_000L // corte tolerado con los gráficos pausados, antes de volver al inicio
private const val OLD_PC = "Actualizá PC Monitor en la PC: esta versión pide conexión cifrada"
private const val BARS_SHOWN_MS = 3_000L // al tocar la pantalla, las barras del sistema quedan visibles este tiempo

/** Skin v1: una pantalla oscura con tarjetas de CPU, RAM, GPU y discos. Todo en código, sin XML. */
class MainActivity : Activity() {
    // Colores de la skin por defecto; el `theme` del diseño de la PC los reemplaza.
    private var bg = Color.parseColor("#0F1216")
    private var card = Color.parseColor("#181D23")
    private var accent = Color.parseColor("#4DD6B0")
    private var amber = Color.parseColor("#F2B84B")
    private var fg = Color.parseColor("#E6EAEE")
    private var muted = Color.parseColor("#8A94A0")

    private lateinit var link: PcLink
    private lateinit var status: TextView
    private lateinit var busy: LinearLayout // "Recibiendo datos", encima de todo
    private lateinit var form: LinearLayout
    private lateinit var cards: LinearLayout
    private lateinit var ip: EditText
    private lateinit var code: EditText
    private lateinit var root: LinearLayout
    private lateinit var header: LinearLayout // título de la pantalla de inicio
    private lateinit var middle: LinearLayout // spinner y estado
    private lateinit var spinner: ProgressBar
    private lateinit var manual: LinearLayout // el código a mano: escondido, lo principal es el QR
    private val home = Handler(Looper.getMainLooper())
    private var waiting = false // hay un corte en curso, todavía sin volver al inicio
    private var lastStatus = ""
    private val goHome = Runnable { showHome(); status.text = lastStatus; spinner.visibility = View.VISIBLE }
    private val values = HashMap<String, TextView>()
    private val rowBars = HashMap<String, BarView>()
    private var rowOrder: List<String>? = null // el orden de las filas que eligió la PC; null = todos los sensores
    private val tiles = ArrayList<Tile>() // cuadros del diseño en grilla
    private var layout: JSONObject? = null // diseño de la PC; sin él se muestra la lista de tarjetas
    private val bound = ArrayList<(JSONObject) -> Unit>() // un actualizador por widget, se llama con cada mensaje `sensors`

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        link = PcLink(this, { s -> runOnUiThread { busy.visibility = View.GONE; onState(s) } },
            { m -> runOnUiThread { render(m) } },
            { runOnUiThread { code.setText(""); cards.removeAllViews(); values.clear(); bound.clear(); tiles.clear(); layout = null; cards.tag = null; root.setBackgroundColor(bg); showHome() } },
            { l -> runOnUiThread { receiveLayout(l) } },
            { runOnUiThread { busy.visibility = View.VISIBLE } })

        root = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(bg); setPadding(dp(16), dp(24), dp(16), dp(16)) }
        status = label("Sin conectar", muted, 14f).apply { gravity = Gravity.CENTER }
        spinner = ProgressBar(this).apply { visibility = View.GONE }
        middle = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            addView(spinner, LinearLayout.LayoutParams(dp(48), dp(48)).apply { gravity = Gravity.CENTER; bottomMargin = dp(12) }); addView(status) }

        // Pantalla de inicio: título arriba, estado en el medio y botones abajo. El código a mano queda escondido tras un enlace.
        header = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(0, dp(24), 0, 0) }
        form = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        val title = label("PC Monitor", fg, 28f).apply { typeface = Typeface.DEFAULT_BOLD; gravity = Gravity.CENTER }
        val hint = label("Mirá los datos de tu PC en este celular. Las dos deben estar en la misma red Wi-Fi, o conectadas con cable USB.", muted, 14f).apply { gravity = Gravity.CENTER; setPadding(0, dp(8), 0, dp(24)) }
        val scan = Button(this).apply { text = "Escanear QR"; textSize = 18f; setTextColor(bg); setBackgroundColor(accent); setOnClickListener { withLocation { scanQr() } } }
        val toggle = label("Ingresar el código a mano", accent, 14f).apply { gravity = Gravity.CENTER; setPadding(0, dp(20), 0, 0); setOnClickListener { manual.visibility = if (manual.visibility == View.VISIBLE) View.GONE else View.VISIBLE; applyBars(link.fullscreen) } }
        ip = field("IP de la PC (ej. 192.168.1.5)", InputType.TYPE_CLASS_TEXT).also { it.setText(link.savedHost) }
        code = field("Código de 6 dígitos", InputType.TYPE_CLASS_NUMBER)
        val go = Button(this).apply { this.text = "Conectar"; setOnClickListener { connect() } }
        manual = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE; addView(ip); addView(code); addView(go) }
        val full = CheckBox(this).apply { text = "Pantalla completa"; setTextColor(fg); isChecked = link.fullscreen
            setOnCheckedChangeListener { _, on -> link.fullscreen = on; applyBars(on) } }
        // Con pantalla completa, Atrás puede quedar bloqueado: este botón es la forma segura de cerrar y borrar todo.
        val close = Button(this).apply { text = "Cerrar y borrar datos"; setOnClickListener {
            askClose(card, fg, onClose = { link.wipe(); finish() }, onErase = {
                link.eraseAll()
                cacheDir.deleteRecursively()
                finishAndRemoveTask()
                android.os.Process.killProcess(android.os.Process.myPid()) // instrumentos y fondos viven en memoria
            })
        } }
        header.addView(title); header.addView(hint)
        form.addView(full); form.addView(scan); form.addView(toggle); form.addView(manual)
        form.addView(close, LinearLayout.LayoutParams(-1, -2).apply { topMargin = dp(32) })
        form.addView(Button(this).apply { text = "Licencias y créditos"; setOnClickListener { showLicenses() } })

        cards = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE }
        // Una sola columna con scroll: en horizontal o con el teclado abierto no se corta nada.
        val column = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL
            addView(header); addView(middle, LinearLayout.LayoutParams(-1, 0, 1f)); addView(form); addView(cards) }
        root.addView(ScrollView(this).apply { isFillViewport = true; addView(column) }, LinearLayout.LayoutParams(-1, -1))
        setContentView(root)
        // Android 15+ dibuja de borde a borde y ya no achica la ventana con el teclado: se le hace lugar a mano.
        if (android.os.Build.VERSION.SDK_INT >= 35) root.setOnApplyWindowInsetsListener { v, insets ->
            v.setPadding(dp(16), dp(24), dp(16), maxOf(dp(16), insets.getInsets(android.view.WindowInsets.Type.ime()).bottom))
            insets
        }
        busy = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER; setBackgroundColor(0xCC000000.toInt()); isClickable = true; visibility = View.GONE
            addView(ProgressBar(this@MainActivity), LinearLayout.LayoutParams(dp(56), dp(56)).apply { bottomMargin = dp(16) })
            addView(label("Recibiendo datos…", Color.WHITE, 18f).apply { gravity = Gravity.CENTER }) }
        addContentView(busy, android.view.ViewGroup.LayoutParams(-1, -1))
        applyBars(link.fullscreen)
        link.savedLayout?.let { try { applyLayout(JSONObject(it)) } catch (_: Exception) {} }

        if (usbIntent(intent)) return
        if (link.hasToken && link.savedHost.isNotEmpty()) withLocation {
            val now = ssid(); val was = link.savedSsid
            if (was != null && now != was) { status.text = "Cambió el Wi-Fi (era $was, ahora ${now ?: "desconocido"}). Tocá Conectar para seguir." }
            else { link.savedPin?.let { link.start(link.savedHost, link.savedPort, null, it) } }
        }
    }

    override fun onDestroy() {
        link.stop(); home.removeCallbacks(goHome)
        if (isFinishing) link.wipe() // cerrar la app borra la clave; girar la pantalla no la recrea (ver configChanges)
        super.onDestroy()
    }

    // Pantalla completa: se ocultan la barra de estado y la de botones. Al tocar la pantalla vuelven unos segundos.
    private val hideBars = Runnable { applyBars(link.fullscreen) }
    @Suppress("DEPRECATION")
    private fun applyBars(hidden: Boolean) {
        // Con los campos para escribir a la vista no se ocultan las barras: en pantalla completa Android no achica la ventana y el teclado los tapa.
        window.decorView.systemUiVisibility = if (!hidden || manual.isShown) View.SYSTEM_UI_FLAG_VISIBLE else
            View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or
                View.SYSTEM_UI_FLAG_LAYOUT_STABLE or View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
    }
    override fun dispatchTouchEvent(ev: MotionEvent): Boolean {
        if (ev.actionMasked == MotionEvent.ACTION_DOWN && link.fullscreen) {
            applyBars(false); window.decorView.removeCallbacks(hideBars); window.decorView.postDelayed(hideBars, BARS_SHOWN_MS)
        }
        return super.dispatchTouchEvent(ev)
    }
    override fun onWindowFocusChanged(hasFocus: Boolean) { super.onWindowFocusChanged(hasFocus); if (hasFocus) applyBars(link.fullscreen) }

    // Conectado: se ven los datos. Si no, la pantalla de inicio, con el estado (y el spinner) en el medio.
    // Un corte corto (Wi-Fi flojo) no se ve: los gráficos quedan quietos GRACE_MS mientras se reconecta por detrás.
    private fun onState(s: String) {
        if (s.endsWith("…") && cards.visibility == View.VISIBLE) {
            lastStatus = s
            status.text = "Reconectando…" // arriba, sin spinner: los gráficos siguen a la vista
            if (!waiting) { waiting = true; home.postDelayed(goHome, GRACE_MS) }
            return
        }
        home.removeCallbacks(goHome); waiting = false
        status.text = s
        spinner.visibility = if (s.endsWith("…")) View.VISIBLE else View.GONE // "Conectando…", "Reintentando…"
        if (s.startsWith("Conectado")) { showForm(false); showData(true); applyBars(link.fullscreen) } else showHome()
    }

    private fun showHome() { home.removeCallbacks(goHome); waiting = false; showData(false); showForm(true) }

    private fun showForm(on: Boolean) { val v = if (on) View.VISIBLE else View.GONE; header.visibility = v; form.visibility = v }

    // Sin datos, el estado ocupa el medio de la pantalla; con datos, queda arriba.
    private fun showData(on: Boolean) {
        cards.visibility = if (on) View.VISIBLE else View.GONE
        middle.layoutParams = if (on) LinearLayout.LayoutParams(-1, -2) else LinearLayout.LayoutParams(-1, 0, 1f)
    }

    // USB: la PC abre la app con `adb shell am start --es host 127.0.0.1 --ei port 8787 --es code NNNNNN --es fp HUELLA`. Sin SSID ni ubicación.
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); setIntent(i); usbIntent(i) }
    private fun usbIntent(i: Intent?): Boolean {
        val host = i?.getStringExtra("host") ?: return false
        val c = i.getStringExtra("code") ?: return false
        // La actividad es pública (es el lanzador): otra app no puede mandarnos a un servidor de afuera.
        if (host != "127.0.0.1") return false
        val fp = i.getStringExtra("fp") ?: run { status.text = OLD_PC; return false }
        ip.setText(host)
        startLink(host, i.getIntExtra("port", 8787), c, fp)
        return true
    }

    // Android exige el permiso de ubicación para leer el nombre del Wi-Fi (SSID).
    private var afterPermission: (() -> Unit)? = null
    private fun withLocation(action: () -> Unit) {
        if (Build.VERSION.SDK_INT < 23 || checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED) action()
        else { afterPermission = action; requestPermissions(arrayOf(Manifest.permission.ACCESS_FINE_LOCATION), 1) }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        val ok = grantResults.firstOrNull() == PackageManager.PERMISSION_GRANTED
        if (ok) afterPermission?.invoke() else status.text = "Hace falta el permiso de ubicación: Android lo pide para leer el nombre del Wi-Fi."
        afterPermission = null
    }

    @Suppress("DEPRECATION")
    private fun ssid(): String? {
        val s = (applicationContext.getSystemService(Context.WIFI_SERVICE) as WifiManager).connectionInfo?.ssid?.trim('"')
        return s?.takeIf { it.isNotEmpty() && it != "<unknown ssid>" }
    }

    private fun scanQr() = IntentIntegrator(this).setDesiredBarcodeFormats(IntentIntegrator.QR_CODE)
        .setPrompt("Apuntá al QR de la ventana de la PC").setBeepEnabled(false).setOrientationLocked(false).initiateScan()

    @Suppress("OVERRIDE_DEPRECATION")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        val text = IntentIntegrator.parseActivityResult(requestCode, resultCode, data)?.contents
            ?: return super.onActivityResult(requestCode, resultCode, data)
        val u = Uri.parse(text)
        val host = u.getQueryParameter("host"); val c = u.getQueryParameter("code")
        if (u.scheme != "pcmonitor" || host == null || c == null) { status.text = "Ese QR no es de PC Monitor"; return }
        val fp = u.getQueryParameter("fp") ?: run { status.text = OLD_PC; return }
        ip.setText(host)
        startLink(host, u.getQueryParameter("port")?.toIntOrNull() ?: 8787, c, fp)
    }

    /** Solo direcciones de la red local (IP escrita con números): la app no habla con internet. */
    private fun isLocal(host: String) = Regex("""\d{1,3}(\.\d{1,3}){3}""").matches(host) &&
        try { java.net.InetAddress.getByName(host).run { isSiteLocalAddress || isLoopbackAddress || isLinkLocalAddress } } catch (_: java.net.UnknownHostException) { false }

    private fun startLink(host: String, port: Int, c: String?, pin: String) {
        if (!isLocal(host)) { status.text = "Esa IP no es de tu red local"; return }
        link.start(host, port, c, pin, ssid())
        (getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).hideSoftInputFromWindow(ip.windowToken, 0)
    }

    private fun connect() {
        val host = ip.text.toString().trim()
        val c = code.text.toString().trim()
        if (host.isEmpty() || (c.length != 6 && !link.hasToken)) { status.text = "Falta la IP o el código de 6 dígitos"; return }
        withLocation {
            val pin = link.savedPin
            if (c.isEmpty() && pin != null) startLink(host, 8787, null, pin) else compareAndPair(host, c)
        }
    }

    /** A mano no hay QR que traiga la huella de la PC: se la muestra para compararla antes de mandar el código. */
    private fun compareAndPair(host: String, c: String) {
        if (!isLocal(host)) { status.text = "Esa IP no es de tu red local"; return }
        status.text = "Conectando…"
        Thread {
            val fp = try { WsClient.secure(host, 8787, 5000, null).let { (socket, seen) -> socket.close(); seen } } catch (_: Exception) { null }
            runOnUiThread {
                if (isFinishing) return@runOnUiThread
                if (fp == null) { status.text = "No pude conectar con esa IP. ¿Está abierto el servidor en la PC?"; return@runOnUiThread }
                status.text = "Sin conectar"
                android.app.AlertDialog.Builder(this)
                    .setTitle("Compará con la PC")
                    .setMessage("En la PC, en \"Mostrar IP y código\", tiene que decir:\n\n${fp.take(16).chunked(4).joinToString(" ")}\n\nSi es distinto, no conectes.")
                    .setPositiveButton("Coincide") { _, _ -> startLink(host, 8787, c, fp) }
                    .setNegativeButton("Cancelar", null)
                    .show()
            }
        }.start()
    }

    private fun render(msg: JSONObject) {
        if (layout == null) renderList(msg, cards, null) else bound.forEach { it(msg) }
    }

    /** Si el diseño llegó pesado, deja ver el aviso mientras se arma y un momento más. */
    private fun receiveLayout(l: JSONObject) {
        if (busy.visibility != View.VISIBLE) { applyLayout(l); return }
        busy.postDelayed({ applyLayout(l); busy.postDelayed({ busy.visibility = View.GONE }, 1200) }, 100)
    }

    /** Diseño que manda la PC: colores del tema y una vista por widget. Un widget desconocido se ignora. */
    private fun applyLayout(l: JSONObject) {
        if (l.toString() == layout?.toString()) return // al reconectar llega el mismo: no se rearma ni se pierde el historial
        fun color(key: String, default: Int) = try { Color.parseColor(l.optJSONObject("theme")?.optString(key)) } catch (_: Exception) { default }
        bg = color("bg", bg); card = color("card", card); accent = color("accent", accent)
        amber = color("warn", amber); fg = color("text", fg); muted = color("muted", muted)
        root.setBackgroundColor(bg)
        wallpaper(l.optString("background"), l)
        layout = l
        values.clear(); bound.clear(); tiles.clear(); cards.removeAllViews(); cards.tag = null
        // La PC elige vertical u horizontal; con configChanges la pantalla gira sin recrear la actividad ni cortar la conexión.
        requestedOrientation = if (l.optString("orientation") == "landscape") ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
            else ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT
        rowOrder = l.optJSONArray("rows")?.let { a -> List(a.length()) { a.getString(it) } }
        if (l.optString("mode") == "rows") { val skin = RowSkin(l); if (!skin.photo) root.setBackgroundColor(skin.bg); bound.add { m -> renderRows(m, skin) }; return }
        val ws = l.optJSONArray("widgets") ?: return
        if ((0 until ws.length()).any { ws.getJSONObject(it).has("col") }) { buildGrid(l, ws); return }
        for (i in 0 until ws.length()) buildWidget(ws.getJSONObject(i), i)?.let { cards.addView(it) }
    }

    /** Fondo de pantalla que manda la PC (JPEG en base64), recortado al centro para llenar la pantalla. */
    private fun wallpaper(data: String, place: JSONObject) {
        if (data.isEmpty()) return
        val image = try { android.util.Base64.decode(data, android.util.Base64.DEFAULT).let { BitmapFactory.decodeByteArray(it, 0, it.size) } } catch (_: IllegalArgumentException) { null } ?: return
        root.background = object : Drawable() {
            private val paint = Paint(Paint.FILTER_BITMAP_FLAG)
            override fun draw(c: Canvas) {
                val k = maxOf(bounds.width() / image.width.toFloat(), bounds.height() / image.height.toFloat()) * place.optDouble("backgroundZoom", 1.0).toFloat().coerceIn(0.2f, 5f)
                val w = image.width * k; val h = image.height * k
                val left = (bounds.width() - w) / 2 + place.optDouble("backgroundX", 0.0).toFloat() * bounds.width()
                val top = (bounds.height() - h) / 2 + place.optDouble("backgroundY", 0.0).toFloat() * bounds.height()
                c.drawBitmap(image, null, RectF(left, top, left + w, top + h), paint)
            }
            override fun setAlpha(alpha: Int) {}
            override fun setColorFilter(filter: ColorFilter?) {}
            @Deprecated("Deprecated in Java")
            override fun getOpacity() = PixelFormat.OPAQUE
        }
    }

    /** Diseño en grilla: cada widget trae col, row, w y h (en celdas) y se dibuja como un cuadro. Lo desconocido se ignora. */
    private fun buildGrid(l: JSONObject, ws: JSONArray) {
        val cols = l.optInt("cols", 4).coerceIn(1, 32)
        // Con fondo de pantalla las tarjetas quedan algo transparentes, para que se vea.
        val face = if (l.has("background")) (card and 0x00FFFFFF) or (180 shl 24) else card
        val pal = Palette(face, accent, amber, fg, muted, bg)
        val models = l.optJSONObject("models")
        // Imágenes de tarjeta: cada una se decodifica una sola vez, aunque la usen varios cuadros.
        val images = l.optJSONObject("images")
        val pictures = HashMap<String, Bitmap>()
        fun picture(name: String) = pictures[name] ?: images?.optString(name)?.takeIf { it.isNotEmpty() }?.let { data ->
            try { android.util.Base64.decode(data, android.util.Base64.DEFAULT).let { BitmapFactory.decodeByteArray(it, 0, it.size) } } catch (_: IllegalArgumentException) { null }
        }?.also { pictures[name] = it }
        val grid = TileGrid(this, cols, l.optBoolean("sides"))
        for (i in 0 until ws.length()) {
            val w = ws.getJSONObject(i)
            val type = w.optString("type")
            if (type !in setOf("title", "clock", "value", "bar", "ring", "chart", "gauge", "custom")) continue
            val col = w.optInt("col").coerceIn(0, cols - 1)
            val tile = Tile(this, w, pal, models?.optJSONObject(w.optString("style")), picture(w.optString("cardImage"))).apply { tag = intArrayOf(col, w.optInt("row").coerceAtLeast(0), w.optInt("w", 1).coerceIn(1, cols - col), w.optInt("h", 1).coerceIn(1, 24)) }
            tiles.add(tile)
            if (type != "title" && type != "clock") bound.add { m -> tile.update(Sensors.find(m, w), if (type == "chart") Sensors.extras(m, w) else emptyList()) }
            grid.addView(tile)
        }
        cards.addView(grid, LinearLayout.LayoutParams(-1, -2))
    }

    private fun buildWidget(w: JSONObject, i: Int): View? {
        val unit = w.optString("unit")
        fun text(s: JSONObject?) = Sensors.text(s, unit)
        fun tint(s: JSONObject?) = if (Sensors.isTemp(s)) amber else fg
        fun box(vararg v: View) = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; setBackgroundColor(card); setPadding(dp(14), dp(12), dp(14), dp(12)); v.forEach { addView(it) }
        }
        fun gap(v: View) = LinearLayout(this).apply { setPadding(0, dp(12), 0, 0); addView(v, LinearLayout.LayoutParams(-1, -2)) }
        fun head(): Pair<LinearLayout, TextView> {
            val value = label("", fg, 16f).apply { gravity = Gravity.END }
            values["w$i"] = value
            val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
            row.addView(label(w.optString("label"), muted, 14f), LinearLayout.LayoutParams(0, -2, 1f)); row.addView(value)
            return row to value
        }
        return when (w.optString("type")) {
            "title" -> gap(label(w.optString("text"), accent, 16f))
            "clock" -> gap(android.widget.TextClock(this).apply { format24Hour = "HH:mm"; format12Hour = "HH:mm"; setTextColor(fg); textSize = 48f; gravity = Gravity.CENTER })
            "value" -> {
                val big = label("", fg, 32f); values["w$i"] = big
                bound.add { m -> val s = Sensors.find(m, w); big.text = text(s); big.setTextColor(tint(s)) }
                gap(box(label(w.optString("label"), muted, 14f), big))
            }
            "bar" -> {
                val (row, value) = head()
                val bar = BarView(this, accent, Color.argb(60, 255, 255, 255))
                bound.add { m ->
                    val s = Sensors.find(m, w); value.text = text(s); value.setTextColor(tint(s))
                    if (s != null && !s.isNull("value")) bar.frac = (s.getDouble("value") / w.optDouble("max", 100.0)).toFloat()
                }
                gap(box(row, bar.also { it.layoutParams = LinearLayout.LayoutParams(-1, dp(8)).apply { topMargin = dp(8) } }))
            }
            "chart" -> {
                val (row, value) = head()
                val chart = ChartView(this, accent, w.optDouble("max", Double.NaN).takeIf { !it.isNaN() }, w.optInt("points", 60).coerceAtLeast(2))
                bound.add { m ->
                    val s = Sensors.find(m, w); value.text = text(s); value.setTextColor(tint(s))
                    if (s != null && !s.isNull("value")) chart.add(s.getDouble("value"))
                }
                gap(box(row, chart.also { it.layoutParams = LinearLayout.LayoutParams(-1, dp(80)).apply { topMargin = dp(8) } }))
            }
            "list" -> {
                val only = w.optString("hw").takeIf { it.isNotEmpty() }
                val inner = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
                bound.add { m -> renderList(m, inner, only) }
                inner
            }
            else -> null
        }
    }

    /** La lista de tarjetas de siempre; [only] la limita a un tipo de hardware (cpu, gpu, storage, memory). */
    private fun renderList(msg: JSONObject, target: LinearLayout, only: String?) {
        val hw = msg.getJSONArray("hardware")
        val show = ArrayList<Pair<JSONObject, List<JSONObject>>>()
        for (i in 0 until hw.length()) {
            val h = hw.getJSONObject(i)
            val kind = h.getString("kind")
            if (only != null && kind != only) continue
            if (kind == "motherboard" || (kind == "memory" && h.getString("name") != "Total Memory")) continue
            val keep = ArrayList<JSONObject>()
            val ss = h.getJSONArray("sensors")
            for (j in 0 until ss.length()) {
                val s = ss.getJSONObject(j)
                val k = s.getString("kind")
                val ok = k == "load" || k == "temperature" || k == "power" || (k == "data" && (kind == "memory" || kind == "gpu"))
                val n = s.getString("name")
                // Fuera: núcleos sueltos, ruido de D3D, el bus que no devuelve dato y los umbrales fijos del disco.
                val noise = n.contains("#") || n == "GPU Bus" || n.endsWith("Warning Temperature") || n.endsWith("Critical Temperature") ||
                    (n.startsWith("D3D ") && n != "D3D Dedicated Memory Used")
                if (ok && !noise) keep.add(s)
            }
            if (keep.isNotEmpty()) show.add(h to keep)
        }
        val sig = show.joinToString("|") { (h, l) -> h.getString("id") + l.joinToString(",") { it.getString("id") } }
        if (sig != target.tag) { target.tag = sig; target.removeAllViews(); show.forEach { (h, l) -> target.addView(buildCard(h, l)) } }
        for ((_, l) in show) for (s in l) values[s.getString("id")]?.apply {
            text = Sensors.text(s); setTextColor(if (s.isNull("value")) muted else if (Sensors.isTemp(s)) amber else fg)
        }
    }

    /** Modo simplificado: una fila por sensor elegido (la PC ya filtra), agrupadas por componente y con el color de cada uno. */
    private fun renderRows(m: JSONObject, skin: RowSkin) {
        val hw = m.getJSONArray("hardware")
        // Sensor por id, y el orden: el de la lista de la PC, o el de los componentes si no hay lista.
        val byId = HashMap<String, Pair<JSONObject, JSONObject>>()
        for (i in 0 until hw.length()) { val h = hw.getJSONObject(i); val ss = h.getJSONArray("sensors"); for (j in 0 until ss.length()) { val s = ss.getJSONObject(j); byId[s.getString("id")] = h to s } }
        val order = rowOrder ?: (0 until hw.length()).flatMap { i -> val ss = hw.getJSONObject(i).getJSONArray("sensors"); (0 until ss.length()).map { ss.getJSONObject(it).getString("id") } }
        // Agrupado por componente, en el orden en que aparece cada uno.
        val groups = LinkedHashMap<String, Pair<JSONObject, MutableList<JSONObject>>>()
        for (id in order) { val (h, s) = byId[id] ?: continue; groups.getOrPut(h.getString("id")) { h to mutableListOf() }.second.add(s) }
        val sig = groups.values.joinToString("|") { (h, ss) -> h.getString("id") + ":" + ss.joinToString(",") { it.getString("id") } }
        if (sig != cards.tag) {
            cards.tag = sig; cards.removeAllViews(); values.clear(); rowBars.clear()
            for ((_, group) in groups) {
                val (h, sensors) = group
                val tint = skin.group(h.getString("id"), h.getString("kind"))
                cards.addView(label(h.getString("name"), tint, 14f * skin.scale).apply {
                    typeface = skin.heading; gravity = Gravity.CENTER_VERTICAL; setPadding(dp(4), 0, dp(4), 0)
                }, LinearLayout.LayoutParams(-1, dp(30)))
                val repeated = Sensors.repeatedNames(sensors)
                for (s in sensors) {
                    val id = s.getString("id")
                    val v = label("", tint, 16f * skin.scale).apply { typeface = skin.mono; gravity = Gravity.END }
                    values[id] = v
                    val bar = BarView(this, tint, skin.track).also { rowBars[id] = it }
                    val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
                    val name = label(skin.name(id) ?: Sensors.title(s, repeated), skin.ink, 15f * skin.scale).apply { typeface = skin.title }
                    row.addView(name, LinearLayout.LayoutParams(0, -2, 1f)); row.addView(v)
                    cards.addView(LinearLayout(this).apply {
                        orientation = LinearLayout.VERTICAL; setBackgroundColor(skin.card); minimumHeight = dp(50)
                        setPadding(dp(14), dp(4), dp(14), dp(9))
                        addView(row); addView(bar, LinearLayout.LayoutParams(-1, dp(3)).apply { topMargin = dp(6) })
                    }, LinearLayout.LayoutParams(-1, -2).apply { bottomMargin = dp(4) })
                }
            }
        }
        for ((_, s) in byId.values) {
            val id = s.getString("id"); val v = values[id] ?: continue
            if (s.isNull("value")) { v.text = "sin dato"; v.setTextColor(skin.muted); continue }
            v.text = skin.text(s)
            rowBars[id]?.frac = if (s.getString("unit") == "%" || Sensors.isTemp(s)) (s.getDouble("value") / 100).toFloat() else 0f
        }
    }

    private fun buildCard(h: JSONObject, sensors: List<JSONObject>): View {
        val c = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(card); setPadding(dp(14), dp(12), dp(14), dp(12)) }
        c.addView(label(h.getString("name"), accent, 16f))
        val repeated = Sensors.repeatedNames(sensors)
        for (s in sensors) {
            val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; setPadding(0, dp(6), 0, 0) }
            row.addView(label(Sensors.title(s, repeated), muted, 14f), LinearLayout.LayoutParams(0, -2, 1f))
            val v = label("", fg, 16f).apply { gravity = Gravity.END }
            values[s.getString("id")] = v
            row.addView(v)
            c.addView(row)
        }
        return LinearLayout(this).apply { setPadding(0, dp(12), 0, 0); addView(c, LinearLayout.LayoutParams(-1, -2)) }
    }

    private fun showLicenses() {
        val dialog = android.app.Dialog(this, android.R.style.Theme_Material_NoActionBar)
        val text = label(assets.open("licencias.txt").bufferedReader().use { it.readText() }, muted, 13f)
        val back = Button(this).apply { this.text = "Volver"; setOnClickListener { dialog.dismiss() } }
        dialog.setContentView(LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(bg)
            fitsSystemWindows = true // pisa el padding propio: los márgenes van en los hijos
            addView(label("Licencias y créditos", fg, 20f).apply { setPadding(dp(16), dp(16), dp(16), dp(8)) })
            text.setPadding(dp(16), 0, dp(16), dp(16))
            addView(ScrollView(this@MainActivity).apply { addView(text) }, LinearLayout.LayoutParams(-1, 0, 1f))
            addView(back) })
        dialog.show()
    }

    private fun label(t: String, color: Int, size: Float) = TextView(this).apply { this.text = t; setTextColor(color); textSize = size }
    private fun field(hint: String, type: Int) = EditText(this).apply { this.hint = hint; inputType = type; setTextColor(fg); setHintTextColor(muted) }
    private fun dp(v: Int) = (v * resources.displayMetrics.density).toInt()
}
