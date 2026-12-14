# PC Monitor

<p align="center"><img src="Docs/capturas/portada.png" width="100%" alt="PC Monitor: tu PC en la mano. Editor de la pantalla del celular en la PC"></p>

<p align="center"><a href="../../releases/latest"><b>Descargar la última versión</b></a><br>Programa para Windows y app para Android</p>

Mirá los sensores de tu PC (CPU, RAM, GPU, discos, placa) en un celular Android, por tu red local o por cable USB.

- La app de PC lee los sensores y sirve los datos. La pantalla del celular se diseña desde ahí.
- La app de Android (5.0 o superior) los dibuja.

## Qué hace

<img src="Docs/capturas/hace.png" width="800" alt="Tu celular pasa a ser un tablero con los datos de la PC en vivo: procesador (carga y temperatura), placa de video (carga, temperatura y consumo), memoria ocupada, ventiladores y discos. Elegís entre relojes, barras, gráficos e instrumentos de aguja, y armás la pantalla desde la computadora.">

## Qué necesitás

<img src="Docs/capturas/necesitas.png" width="800" alt="Una PC con Windows 10 u 11 de 64 bits, un celular con Android 5.0 o superior, PawnIO para temperaturas y ventiladores, y adb solo si conectás por cable. La app del celular necesita el programa de PC.">

Enlaces: [PawnIO](https://pawnio.eu/) y [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools).

## Armá la pantalla desde la PC

Algunos ejemplos de lo que se puede armar.

<p align="center"><a href="Docs/capturas/celular-vertical.png"><img src="Docs/capturas/celular-vertical.png" width="260" alt="Instrumentos de CPU, GPU y RAM en el celular"></a> <a href="Docs/capturas/celular-medidores.png"><img src="Docs/capturas/celular-medidores.png" width="260" alt="Ejemplo con reloj de aguja, velocímetros, termómetros y barras verticales"></a> <a href="Docs/capturas/celular-simplificado.png"><img src="Docs/capturas/celular-simplificado.png" width="260" alt="Lista simple de sensores en el celular"></a></p>

<p align="center"><a href="Docs/capturas/celular-horizontal.png"><img src="Docs/capturas/celular-horizontal.png" width="800" alt="Ejemplo horizontal con reloj, barras, gráficos y discos"></a></p>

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

## Instalar

<img src="Docs/capturas/instalar.png" width="800" alt="1. Bajá el instalador o el zip portable desde Releases y abrilo en Windows 10 u 11 de 64 bits. 2. Instalá PawnIO para temperaturas y ventiladores. 3. Instalá la APK en el celular. El instalador no está firmado: Windows puede mostrar un aviso.">

Enlaces: [Releases](../../releases) y [PawnIO](https://pawnio.eu/).

## Usar

<img src="Docs/capturas/usar.png" width="800" alt="1. Abrí PC Monitor y elegí los sensores. 2. Por Wi-Fi, generá el código QR en Conectar y escanealo. 3. Por cable, activá la depuración USB y tocá Conexión por USB. 4. En Pantalla acomodá los instrumentos y enviá al celular. Si no podés escanear, usá Mostrar IP y código. Si no conecta, revisá que estén en el mismo Wi-Fi.">

Por cable se necesita [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools).

<details>
<summary>Ajustes de la app de PC</summary>

<a href="Docs/capturas/pc-ajustes.png"><img src="Docs/capturas/pc-ajustes.png" width="800" alt="Pestaña Ajustes de la app de PC"></a>

</details>

## Licencia

[MIT](LICENSE). Librerías de terceros en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Privacidad

<img src="Docs/capturas/privacidad.png" width="800" alt="PC Monitor no tiene cuentas, publicidad ni estadísticas de uso, y no envía datos a internet. Los sensores van solo al celular que conectaste, cifrados, por tu red local o por cable.">

¿Preguntas? [Abrí un issue en GitHub](../../issues).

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
