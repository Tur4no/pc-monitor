# Modelos de instrumento y fondo de pantalla

## Dónde están
- Instrumentos propios: carpeta `Instrumentos`, dentro de la carpeta del programa, un archivo `<nombre>.json` por instrumento. Trae tres ejemplos: `aguja.json` (medidor), `reloj-agujas.json` (reloj) y `grafico-simple.json` (gráfico).
- Fondo: `%LOCALAPPDATA%\PcMonitor\background.jpg`.

## Aspecto por cuadro (pestaña Pantalla)
- "Usar tema del sensor" (marcada por defecto): los cuadros de un mismo componente (CPU, placa de video, memoria…) comparten tarjeta, imagen, acento, aviso y texto. Desmarcada, el cuadro es personal (`ownLook`).
- "Aviso" abre un menú: color o porcentaje de aviso (`warnAt`); al llegar a ese porcentaje del máximo, el cuadro pasa al color de aviso.
- "Mover imagen" bajo el fondo corre y agranda el fondo de pantalla (`backgroundX`, `backgroundY`, `backgroundZoom`).
- El botón "Tarjeta" abre un menú: elegir color, Transparente (`card: "transparent"`) o color por defecto. "Mover imagen": arrastrar el cuadro elegido corre su imagen y la rueda la agranda o achica (`imageX`, `imageY` como fracción del cuadro; `imageZoom`).
- Del tema general solo queda el color de fondo y la imagen de fondo.
- Las imágenes se guardan achicadas: tarjetas en `images\` (hasta 90 KB), fondo hasta 450 KB.

## Uso
1. Copiar un ejemplo con otro nombre y editarlo (con el Bloc de notas alcanza), o traer uno con **Ajustes → Importar**.
2. En **Pantalla**, cada archivo aparece en la sección de la paleta que corresponde a su `tipo`. La vista previa se actualiza sola al guardar.
3. Arrastrarlo a la grilla, elegir el sensor y **Enviar al celular**. El diseño lleva adentro los modelos que usa y el fondo.

Importar (Ajustes) acepta modelos `.json` y skins `.json` con sus modelos.

Un instrumento de tipo `reloj` no lleva sensor.

## Formato

```json
{ "tipo": "medidor", "w": 2, "h": 2, "shapes": [ { "t": "arc", "x": 50, "y": 46, "r": 31, "start": 135, "sweep": 270, "width": 5, "color": "zone", "bind": "value" } ] }
```

`tipo` es `reloj`, `medidor`, `grafico`, `cuadro` u `otro` (si falta, `otro`). `w` y `h` son celdas al soltarlo (1 a 4). Las piezas (`shapes`, hasta 200) se dibujan en orden.

Unidades: `x`, `y`, `w`, `h`, `x2`, `y2` en % del ancho o alto del cuadro. `r`, `r2`, `width`, `radius`, `size` en % del lado menor. Ángulos en grados, 0 = las 3, sentido horario.

| `t` | Campos | Sigue al valor |
|---|---|---|
| `arc` | x, y (centro), r, start, sweep, width | con `"bind": "value"` |
| `needle` | x, y, r, start, sweep, width | el valor, o la hora con `"bind": "hour"`, `"minute"` o `"second"` |
| `rect` | x, y, w, h, radius | `"bind": "x"` o `"y"` |
| `circle` | x, y, r, width (0 = relleno) | no |
| `line` | x, y, x2, y2, width | no |
| `ticks` | x, y, r, r2 (interior), start, sweep, count, width | no |
| `text` | x, y, w, h, size, text, align (`left`, `center`, `right`) | por `{value}` |
| `graph` | x, y, w, h | historial del sensor |

En `text`: `{value}`, `{unit}`, `{label}`, `{max}`, `{percent}`, `{time}`, `{date}`.

`color`: `accent`, `warn`, `red`, `text`, `muted`, `card`, `bg`, `track`, `well`, `value` (acento; ámbar desde 85 %), `zone` (acento, ámbar desde 60 %, rojo desde 85 %), `ink` (color del número), `#RRGGBB` o `#AARRGGBB`.

## Límite
Un modelo combina estas piezas. Una pieza nueva se programa en `TileCustom.cs` (PC) y en `custom()` de `Tiles.kt` (Android).

## Fichas de los instrumentos que vienen con el programa

En la misma carpeta, cada uno tiene su ficha. El nombre del archivo es el nombre que se ve en Pantalla. El dibujo está en el programa: la ficha solo dice cómo aparece en la lista.

```json
{"seccion": "Medidores", "widget": "gauge", "estilo": "speedo", "w": 2, "h": 2, "orden": 1}
```

`seccion`: Relojes, Medidores, Gráficos, Cuadros u Otros. `w` y `h`: celdas que ocupa. `orden`: posición dentro de la sección. Si borrás una ficha, ese instrumento deja de ofrecerse; los diseños que ya lo usan lo siguen mostrando.
