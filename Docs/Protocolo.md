# Protocolo PC ↔ Android (versión 1)

Fuente de verdad para la app de PC (C#) y la app Android (Kotlin). Si el código y este documento difieren, se corrige el documento primero.

## 1. Transporte

- WebSocket de texto (mensajes JSON, UTF-8) sobre TLS (`wss://`).
- La PC crea en cada arranque un certificado propio (ECDSA P-256) que no se guarda. No hay autoridad certificante: el celular acepta solo el certificado cuya huella SHA-256 (64 hex, `fp`) conoce, y la guarda solo en memoria.
- Si la huella cambia (la PC se reinició, o hay alguien en el medio) el celular no reintenta: pide emparejar de nuevo.
- Servidor: la app de PC. Puerto `8787`, ruta `/ws`.
- Wi-Fi: el celular se conecta a `wss://<ip-de-la-pc>:8787/ws`.
- USB: la PC ejecuta `adb reverse tcp:8787 tcp:8787` y el celular se conecta a `wss://127.0.0.1:8787/ws`.
- Keep-alive: marcos ping/pong nativos de WebSocket cada 10 s. Sin respuesta en 30 s, se cierra y el celular reconecta.

## 2. Formato general

Todo mensaje es un objeto JSON con:

| Campo | Tipo | Descripción |
|---|---|---|
| `v` | entero | Versión del protocolo. Hoy `1`. |
| `type` | texto | Tipo de mensaje (ver abajo). |

Si el servidor recibe una `v` que no soporta, responde `error` con código `version_unsupported` y cierra.

## 3. Emparejamiento

### 3.1 Wi-Fi: código QR

La PC muestra un QR con este texto:

```
pcmonitor://pair?v=1&host=192.168.1.20&port=8787&code=482915&fp=<huella>
```

- `code`: 6 dígitos, de un solo uso, vence a los 120 s. Es una credencial: no se registra en logs.
- El celular lee el QR y envía `hello`.

### 3.2 USB: ADB

La PC abre la app en el celular y le pasa el código:

```
adb shell am start -n io.github.tur4no.pcmonitor/.MainActivity --es host 127.0.0.1 --ei port 8787 --es code 482915 --es fp <huella>
```

El celular se conecta y envía `hello` con ese código. No hay QR.

### 3.3 A mano: IP y código

Es la opción menos segura y requiere estar frente a la PC. Los datos están ocultos hasta tocar "Mostrar IP y código". El celular no conoce la huella: abre TLS sin enviar nada, muestra los primeros 16 hex de la huella (en grupos de 4) y el usuario los compara con los de la PC. Solo si confirma se conecta, ya con esa huella fijada, y envía el código.

## 4. Mensajes del celular a la PC

### `hello` (primer emparejamiento)

```json
{ "v": 1, "type": "hello", "code": "482915", "deviceName": "Samsung S9", "ssid": "MiWifi" }
```

`ssid` es opcional (no existe por USB).

### `resume` (reconexión con token)

```json
{ "v": 1, "type": "resume", "token": "q3R...base64url" }
```

## 5. Mensajes de la PC al celular

El mensaje `layout` puede traer `models` (nombre → modelo, ver Docs/Modelos.md) para los cuadros de tipo `custom`, y `background` (JPEG en base64). En vertical `sides: true` indica 6 columnas, con la primera y la última de medio ancho. Cada cuadro puede traer `card`, `warn`, `textColor` y `cardImage` (nombre dentro de `images`, JPEG en base64). Límite del celular por mensaje: 4 MB.

### `welcome`

```json
{ "v": 1, "type": "welcome", "token": "q3R...base64url", "pcName": "DESKTOP-ABC", "intervalMs": 1000 }
```

`token` solo viaja tras un `hello` válido. Tras un `resume` válido, la PC responde `welcome` sin `token`.

### `sensors` (1 por segundo)

```json
{
  "v": 1,
  "type": "sensors",
  "seq": 42,
  "ts": 1797014385512,
  "hardware": [
    {
      "id": "/amdcpu/0",
      "name": "AMD Ryzen 7 5700X",
      "kind": "cpu",
      "sensors": [
        { "id": "/amdcpu/0/load/0", "name": "CPU Total", "kind": "load", "value": 23.5, "unit": "%" },
        { "id": "/amdcpu/0/temperature/2", "name": "Core (Tctl/Tdie)", "kind": "temperature", "value": null, "unit": "°C" }
      ]
    }
  ]
}
```

- `seq`: contador que sube de a 1; el celular detecta saltos.
- `ts`: hora de la PC en milisegundos desde 1970 (UTC). Sirve para medir latencia.
- `value`: número, o `null` si el sensor no devolvió dato. Nunca se inventa un cero.
- `kind` del hardware: `cpu`, `memory`, `gpu`, `storage`, `motherboard`.
- `kind` del sensor: `load`, `clock`, `temperature`, `voltage`, `power`, `data`, `fan`.
- `unit`: `%`, `MHz`, `°C`, `V`, `W`, `GB`, `RPM`.

### `error`

```json
{ "v": 1, "type": "error", "code": "code_expired", "message": "El código venció." }
```

Códigos:

| Código | Cuándo |
|---|---|
| `version_unsupported` | La versión del protocolo no coincide. |
| `code_invalid` | El código no existe. |
| `code_expired` | Pasaron más de 120 s. |
| `code_used` | El código ya se usó. |
| `token_invalid` | El token no existe o fue revocado. |
| `subnet_rejected` | La IP de origen está fuera de la subred de la PC. |
| `rate_limited` | Demasiados intentos fallidos. |

El celular guarda el JSON de los instrumentos. En `hello`/`resume` manda `have` (huellas que ya tiene); la PC manda en `layout` un `modelIds` (nombre → huella) con todos y en `models` solo los que faltan.

Al cerrar el servidor desde la ventana, la PC manda `error` con `server_closed`: el celular olvida la sesión y vuelve a la pantalla principal.

Tras un `error` el servidor cierra la conexión.

## 6. Reglas de seguridad

- El código es de 6 dígitos, de un solo uso, y vence a los 120 s.
- El token son 32 bytes aleatorios, en base64url. La PC guarda solo su hash y lo compara en tiempo constante.
- Tras 5 intentos fallidos desde una misma IP, la PC bloquea esa IP por 60 s (`rate_limited`).

- Conexiones Wi-Fi: la IP de origen debe estar en la subred de la interfaz de red real de la PC. Se ignoran VPN, Hyper-V y Docker.
- Conexiones por USB llegan como `127.0.0.1`: se aceptan por loopback, pero igual exigen código o token.
- Sin `hello` o `resume` válido en 10 s, la PC cierra la conexión. No se envía ningún dato de sensores antes de autenticar.
- El celular guarda el SSID del emparejamiento y avisa si cambia.

## 7. Límites de v1

- Un celular conectado a la vez.
- Sin lista de procesos.
- Fase 6b (hecho, aditivo, v sigue en 1): mensaje PC → celular `layout`.
  - **Origen:** el archivo `Datos\layout.json` de la carpeta del programa (lo escribe la pestaña "Pantalla" de la ventana de PC Monitor). El servidor le suma `v` y `type:"layout"`. Si el archivo no existe o es JSON roto, no manda nada.
  - **Cuándo:** una vez después de `welcome` y de nuevo cada vez que cambia la fecha de modificación del archivo (se revisa cada segundo). Los `sensors` siguen igual.
  - **Forma:** `{"theme":{"bg","card","accent","warn","text","muted"}, "widgets":[…]}`; colores `#RRGGBB`; todo es opcional.
  - **Widgets** (un tipo desconocido se ignora): `title` (`text`), `clock`, `value` (`label`), `bar` (`label`, `max`, por defecto 100), `chart` (`label`, `points` por defecto 60, `max` opcional, `ids` opcional: sensores extra, cada uno una línea más con su color; el celular los busca por id), `list` (`hw` opcional: `cpu`, `gpu`, `memory`, `storage`).
  - **Sensor de un widget:** `id` exacto, o `hw` (tipo de hardware) + `name` (+ `kind` si el nombre se repite, por ejemplo `GPU Core` temperature o load). La unidad la da el sensor; `unit` solo se usa si el sensor no trae.
  - **Celular:** guarda el último `layout` y lo dibuja al abrir; sin `layout` muestra la lista de tarjetas de siempre. La historia del gráfico vive en el celular (se pierde al cambiar el diseño).
  - **Límites de 6b:** hasta el asistente de sensores la PC mandaba todos; ahora manda solo los de `sensors.json`. Si se borra `layout.json`, el celular sigue con el último diseño guardado.
  - **Grilla (6c, aditivo):** `orientation` (`portrait` por defecto, o `landscape`) bloquea la pantalla del celular en ese sentido; `cols` (4 vertical, 8 horizontal). Si algún widget trae `col`, el celular dibuja todo en grilla de celdas cuadradas: cada widget lleva `col`, `row`, `w`, `h` (en celdas) y `style`. Sin `col` sigue el apilado de 6b. En grilla se ignora `list`.
  - **Tipos y estilos de la grilla:** `clock` (`digital`, `seconds`, `date`, `analog`), `chart` (`line`, `area`, `bars`), `ring` (anillo con valor, usa `max`), `value` (`big`, `compact`), `bar`, `title`. Un sensor en gris/"sin dato" indica que no hay valor o que se cortó la conexión.
  - **Rediseño 6c (2026-12-11):** `type:"gauge"` con `style` `speedo` (270°, marcas y aguja), `zones` (270° verde/ámbar/rojo), `half` (180°) y `thermo` (termómetro vertical que cambia de color con el calor) y `hthermo` (termómetro horizontal, escala 0, 50 y 100 %); el `bar` admite `style` `vbar` (barra vertical) y `vsegments` (segmentos verticales), además de la barra horizontal y `segments`; usa `max` como tope de la escala. `bar` suma `style:"segments"` (12 segmentos). `chart` suma `steps` (escalón) y `mini` (sin textos). Cualquier widget acepta `color` (`#RRGGBB`) que reemplaza al acento del tema en su dibujo; `id` (id exacto del sensor) gana sobre `hw`+`name`. El editor al asignar un sensor completa `max` (100 para %, temperatura; 3000 ventilador; 200 W; 6000 MHz; 2 V) y un color por componente (cpu azul, gpu verde, memoria ámbar, disco violeta, placa naranja). Tema por defecto: Console de Hallmark (`bg #14171A`, `card #1B1F23`, `accent #6AB0F0`, `warn #F5B93C`).
  - **Modo simplificado (2026-12-12):** `"mode":"rows"` en el layout (por defecto `"tiles"`). El celular ignora `widgets` y dibuja una fila por cada sensor que manda la PC (ya filtrados por `sensors.json`), agrupadas por componente con su color y una barra fina bajo los % y las temperaturas. `orientation` sigue valiendo. Los `widgets` se conservan en el archivo para volver a Instrumentos.
  - **sensors.json (`%LOCALAPPDATA%\PcMonitor\sensors.json`):** `{"ids":["/amdcpu/0/load/0", ...]}`. Lo escribe el asistente de sensores (se abre solo la primera vez y desde "Elegir sensores…"). Sin el archivo no se filtra; con él, el servidor manda solo esos ids y el editor solo los ofrece.
