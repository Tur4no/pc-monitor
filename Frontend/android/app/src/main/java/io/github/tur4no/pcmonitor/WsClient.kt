package io.github.tur4no.pcmonitor

import java.io.DataInputStream
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager
import android.util.Base64

/**
 * Cliente WebSocket mínimo (RFC 6455, texto) sobre TLS. Sin dependencias: sirve en API 21.
 * El certificado de la PC es propio: no se valida contra una autoridad sino contra su huella [pin].
 */
class WsClient(private val host: String, private val port: Int, private val pin: String) {
    private var socket: Socket? = null
    private var out: OutputStream? = null
    private val rnd = SecureRandom()
    /** Avisa que empieza a llegar un mensaje pesado (un diseño con imágenes). */
    var onBig: () -> Unit = {}

    fun connect(timeoutMs: Int = 5000) {
        val s = secure(host, port, timeoutMs, pin).first
        socket = s
        out = s.getOutputStream()
        val key = Base64.encodeToString(ByteArray(16).also { rnd.nextBytes(it) }, Base64.NO_WRAP)
        val req = "GET /ws HTTP/1.1\r\nHost: $host:$port\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
            "Sec-WebSocket-Key: $key\r\nSec-WebSocket-Version: 13\r\n\r\n"
        out!!.write(req.toByteArray()); out!!.flush()
        val inp = s.getInputStream()
        val head = StringBuilder()
        while (!head.endsWith("\r\n\r\n")) {
            val b = inp.read()
            if (b < 0 || head.length > 4096) throw java.io.IOException("handshake")
            head.append(b.toChar())
        }
        if (!head.startsWith("HTTP/1.1 101")) throw java.io.IOException("handshake: ${head.lineSequence().first()}")
    }

    companion object {
        /**
         * Abre TLS con la PC y devuelve también la huella SHA-256 (hex) de su certificado. Con [pin] solo acepta esa.
         * Sin [pin] (IP escrita a mano) no se manda nada: la huella es para que el usuario la compare con la de la PC.
         */
        fun secure(host: String, port: Int, timeoutMs: Int, pin: String?): Pair<SSLSocket, String> {
            var seen = ""
            val trust = object : X509TrustManager {
                override fun checkServerTrusted(chain: Array<out X509Certificate>, authType: String) {
                    seen = MessageDigest.getInstance("SHA-256").digest(chain[0].encoded).joinToString("") { "%02X".format(it) }
                    if (pin != null && !seen.equals(pin, ignoreCase = true)) throw CertificateException("no es la PC emparejada")
                }
                override fun checkClientTrusted(chain: Array<out X509Certificate>, authType: String) = throw CertificateException()
                override fun getAcceptedIssuers() = arrayOf<X509Certificate>()
            }
            val context = SSLContext.getInstance("TLS").apply { init(null, arrayOf(trust), null) }
            val plain = Socket()
            try {
                plain.connect(InetSocketAddress(host, port), timeoutMs)
                plain.soTimeout = 6000 // la PC manda 1 mensaje/s; 6 s sin nada = conexión caída
                val tls = context.socketFactory.createSocket(plain, host, port, true) as SSLSocket
                tls.startHandshake()
                return tls to seen
            } catch (e: Exception) {
                plain.close()
                throw e
            }
        }
    }

    @Synchronized
    fun send(text: String) = writeFrame(0x1, text.toByteArray())

    /** Bloquea hasta recibir un mensaje de texto; null si el servidor cerró. */
    fun receive(): String? {
        val inp = DataInputStream(socket!!.getInputStream())
        val buf = java.io.ByteArrayOutputStream()
        while (true) {
            val b0 = inp.readUnsignedByte()
            val fin = b0 and 0x80 != 0
            val op = b0 and 0x0F
            var len = (inp.readUnsignedByte() and 0x7F).toLong()
            if (len == 126L) len = inp.readUnsignedShort().toLong()
            else if (len == 127L) len = inp.readLong()
            if (len < 0 || len + buf.size() > 4_000_000) throw java.io.IOException("mensaje demasiado grande")
            if (len > 100_000) onBig()
            val data = ByteArray(len.toInt()).also { inp.readFully(it) }
            when (op) {
                0x8 -> return null
                0x9 -> send0(0xA, data) // ping -> pong
                0xA -> {}
                else -> { buf.write(data); if (fin) return buf.toString("UTF-8") }
            }
        }
    }

    fun close() {
        try { send0(0x8, ByteArray(0)) } catch (_: Exception) {}
        try { socket?.close() } catch (_: Exception) {}
    }

    private fun send0(op: Int, data: ByteArray) = synchronized(this) { writeFrame(op, data) }

    private fun writeFrame(op: Int, data: ByteArray) {
        val o = out ?: throw java.io.IOException("cerrado")
        val mask = ByteArray(4).also { rnd.nextBytes(it) }
        o.write(0x80 or op)
        when {
            data.size < 126 -> o.write(0x80 or data.size)
            data.size < 65536 -> { o.write(0x80 or 126); o.write(data.size shr 8); o.write(data.size and 0xFF) }
            else -> throw java.io.IOException("mensaje demasiado grande")
        }
        o.write(mask)
        o.write(ByteArray(data.size) { (data[it].toInt() xor mask[it % 4].toInt()).toByte() })
        o.flush()
    }
}
