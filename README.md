# PC Monitor

<p align="center"><img src="Docs/capturas/portada.png" width="100%" alt="PC Monitor: tu PC en la mano. Editor de la pantalla del celular en la PC"></p>

<p align="center"><a href="../../releases"><b>Descargar para Windows</b></a></p>

Mirá los sensores de tu PC (CPU, RAM, GPU, discos, placa) en un celular Android, por tu red local o por cable USB.

- La app de PC lee los sensores y sirve los datos. La pantalla del celular se diseña desde ahí.
- La app de Android (5.0 o superior) los dibuja. No usa internet: solo se conecta a direcciones de tu red local.
- El puerto 8787 queda cerrado hasta que generás un QR o conectás por USB.

## Qué hace

- Muestra carga y temperatura del procesador y la placa de video, memoria, discos, ventiladores y consumo.
- Armás la pantalla desde la PC, con relojes, barras, gráficos e instrumentos de aguja.
- Sin cuentas: los datos no salen de tu red.

La app de Android sola no muestra datos: necesita el programa de PC.

## Armá la pantalla desde la PC

<p align="center"><a href="Docs/capturas/celular-vertical.png"><img src="Docs/capturas/celular-vertical.png" width="280" alt="Instrumentos de CPU, GPU y RAM en el celular"></a> <a href="Docs/capturas/celular-simplificado.png"><img src="Docs/capturas/celular-simplificado.png" width="280" alt="Lista simple de sensores en el celular"></a></p>

<p align="center"><a href="Docs/capturas/pc-vista.png"><img src="Docs/capturas/pc-vista.png" width="280" alt="La misma pantalla en una ventana del escritorio"></a></p>

## Ocho skins

Cambian colores y letras de la app de PC, no lo que muestra el celular. Se eligen en **Ajustes > Skin de la app**.

<table>
<tr><td align="center"><a href="Docs/capturas/skin-vantage.png"><img src="Docs/capturas/skin-vantage.png" width="400" alt="PC Monitor con la skin Vantage"></a><br>Vantage</td><td align="center"><a href="Docs/capturas/skin-grafito.png"><img src="Docs/capturas/skin-grafito.png" width="400" alt="PC Monitor con la skin Grafito"></a><br>Grafito</td></tr>
<tr><td align="center"><a href="Docs/capturas/skin-medianoche.png"><img src="Docs/capturas/skin-medianoche.png" width="400" alt="PC Monitor con la skin Medianoche"></a><br>Medianoche</td><td align="center"><a href="Docs/capturas/skin-terminal.png"><img src="Docs/capturas/skin-terminal.png" width="400" alt="PC Monitor con la skin Terminal"></a><br>Terminal</td></tr>
<tr><td align="center"><a href="Docs/capturas/skin-claro.png"><img src="Docs/capturas/skin-claro.png" width="400" alt="PC Monitor con la skin Claro"></a><br>Claro</td><td align="center"><a href="Docs/capturas/skin-coral.png"><img src="Docs/capturas/skin-coral.png" width="400" alt="PC Monitor con la skin Coral"></a><br>Coral</td></tr>
<tr><td align="center"><a href="Docs/capturas/skin-papel.png"><img src="Docs/capturas/skin-papel.png" width="400" alt="PC Monitor con la skin Papel"></a><br>Papel</td><td align="center"><a href="Docs/capturas/skin-bloque.png"><img src="Docs/capturas/skin-bloque.png" width="400" alt="PC Monitor con la skin Bloque"></a><br>Bloque</td></tr>
</table>

## Conectá por QR o por cable

<a href="Docs/capturas/pc-conectar.png"><img src="Docs/capturas/pc-conectar.png" width="800" alt="Pestaña Conectar de la app de PC"></a>

## Se queda en tu casa

| | |
|---|---|
| Qué se lee | Sensores del equipo y el nombre de la PC |
| A dónde va | Solo al celular que conectaste, cifrado con TLS |
| Qué queda | Tu diseño de pantalla. La clave no se guarda |
| Internet | Sin cuentas, publicidad ni estadísticas de uso |

<details>
<summary>Ajustes de la app de PC</summary>

<a href="Docs/capturas/pc-ajustes.png"><img src="Docs/capturas/pc-ajustes.png" width="800" alt="Pestaña Ajustes de la app de PC"></a>

</details>

## Instalar

1. Bajá de [Releases](../../releases) el instalador `PC-Monitor-Setup` (o el zip portable) y abrilo en una PC con Windows 10 u 11 de 64 bits. No hace falta instalar .NET.
2. Para leer temperaturas y ventiladores, instalá [PawnIO](https://pawnio.eu/).
3. En el celular (Android 5.0 o superior), instalá la APK desde Releases, o desde la PC con **Instalar APK por USB**.

El instalador no está firmado: Windows puede mostrar "Windows protegió su PC".

## Usar

1. Abrí PC Monitor, aceptá el permiso de administrador y elegí los sensores.
2. Por Wi-Fi, con la PC y el celular en la misma red: en **Conectar**, tocá **Generar código QR** y escanealo con la app del celular.
3. Por cable: activá la depuración USB y tocá **Conexión por USB**. Necesita [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools); si no encuentra `adb.exe`, se puede elegir a mano.
4. En **Pantalla** acomodás los instrumentos y tocás **Enviar al celular**. Con **Ver en PC** queda en el escritorio.

### Si no podés escanear el QR

En la PC tocá **Mostrar IP y código** y en el celular **Ingresar el código a mano**. Compará los cuatro grupos de letras y números que muestran los dos antes de tocar **Coincide**.

### Si no conecta

Revisá que el celular y la PC estén en el mismo Wi-Fi, y que no sea una red de invitados.

La conexión va cifrada (TLS): el celular solo acepta la PC que emparejaste por QR o por USB. Si escribís la IP a mano, compará el código de verificación que muestran la PC y el celular.

## Compilar

Hace falta .NET 10 SDK, el SDK de Android y Gradle 8.11. La APK primero, porque la app de PC la incluye.

```powershell
cd Frontend/android; gradle assembleRelease
```

```powershell
cd Backend; dotnet build PcMonitor.sln; dotnet test tests/PcMonitor.Tests
```

```powershell
Backend\src\PcMonitor.App\bin\Debug\net10.0-windows\PcMonitor.App.exe
```

Para armar la carpeta instalable en `dist\PC Monitor` (`PcMonitor.exe` afuera, el resto en `bin\`):

```powershell
powershell -ExecutionPolicy Bypass -File Backend\empaquetar.ps1
```

Esa carpeta ya trae .NET: la PC donde se copie no necesita instalarlo.

Para el instalador y el zip portable (quedan en `dist\`; hace falta Inno Setup): `powershell -ExecutionPolicy Bypass -File Backend\instalador.ps1`. La versión se cambia en ese script.

## Carpetas

- `Backend/` app de PC (C#)
- `Frontend/android/` app del celular (Kotlin)
- `Docs/` cómo crear [instrumentos](Docs/Modelos.md) y [skins](Docs/Skins.md) propios, y el [protocolo](Docs/Protocolo.md)

## Créditos

Desarrollado por Tur4no con ayuda de [Claude](https://claude.com/claude-code), la IA de Anthropic.

## Licencia

[MIT](LICENSE). Librerías de terceros en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Privacidad

<img src="Docs/capturas/privacidad.png" width="800" alt="PC Monitor no tiene cuentas, publicidad ni estadísticas de uso, y no envía datos a internet. Los sensores van solo al celular que conectaste, cifrados, por tu red local o por cable.">

¿Preguntas? [Abrí un issue en GitHub](../../issues).
