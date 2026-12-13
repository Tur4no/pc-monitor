package io.github.tur4no.pcmonitor

import android.app.Activity
import android.app.Dialog
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.ColorDrawable
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.text.SpannableString
import android.text.style.RelativeSizeSpan
import android.view.Gravity
import android.view.Window
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView

/** Ventana de cierre: un botón para cerrar y otro para cerrar borrando todo. Tocar fuera cancela. */
fun Activity.askClose(card: Int, fg: Int, onClose: () -> Unit, onErase: () -> Unit) {
    val dialog = Dialog(this)
    dialog.requestWindowFeature(Window.FEATURE_NO_TITLE)
    fun dp(v: Int) = (v * resources.displayMetrics.density).toInt()
    fun box(fill: Int, border: Int = 0) = GradientDrawable().apply {
        setColor(fill); cornerRadius = dp(2).toFloat(); if (border != 0) setStroke(dp(3), border)
    }
    fun choice(caption: CharSequence, look: Drawable, run: () -> Unit) = Button(this).apply {
        isAllCaps = false; text = caption; setTextColor(Color.WHITE); textSize = 15f; background = look
        minHeight = dp(56); setPadding(dp(4), dp(10), dp(4), dp(10))
        setOnClickListener { dialog.dismiss(); run() }
    }
    val erase = SpannableString("CERRAR Y BORRAR DATOS\nINCLUIDOS INSTRUMENTOS Y FONDOS").apply { // segundo renglón un punto más chico
        setSpan(RelativeSizeSpan(14f / 15f), indexOf('\n') + 1, length, 0)
    }
    val panel = LinearLayout(this).apply {
        orientation = LinearLayout.VERTICAL; background = box(card); setPadding(dp(20), dp(20), dp(20), dp(20))
        addView(TextView(context).apply {
            text = "Cerrar PC Monitor"; setTextColor(fg); textSize = 20f
            typeface = Typeface.DEFAULT_BOLD; gravity = Gravity.CENTER; setPadding(0, 0, 0, dp(16))
        })
        addView(choice("CERRAR APLICACIÓN", box(0xFFE5484D.toInt()), onClose), LinearLayout.LayoutParams(-1, -2))
        addView(choice(erase, box(0xFFB3121B.toInt(), 0xFF5E0B1C.toInt()), onErase), LinearLayout.LayoutParams(-1, -2).apply { topMargin = dp(12) })
    }
    dialog.setContentView(panel)
    dialog.setCanceledOnTouchOutside(true)
    dialog.window?.setBackgroundDrawable(ColorDrawable(Color.TRANSPARENT))
    dialog.show()
    dialog.window?.setLayout((resources.displayMetrics.widthPixels * 0.88f).toInt(), -2)
}
