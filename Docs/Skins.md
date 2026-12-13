# Skins de la app de PC

Cambian colores, letras y forma de la app de Windows. No tocan lo que muestra el celular.

Se eligen en **Ajustes > Skin de la app**. **Importar skin** copia el `.json` a la carpeta `Skins`, junto al programa. El nombre del archivo es el nombre de la skin. Lo que no pongas queda como en Grafito.

```json
{
  "paper": "#14171A", "panel": "#1B1F23", "bar": "#0F1214",
  "ink": "#EEF0F2", "muted": "#A3A9B0", "line": "#343A40",
  "accent": "#F5B93C", "accentInk": "#2A1E05", "highlight": "#6AB0F0",
  "font": "Segoe UI", "titleFont": "Segoe UI", "monoFont": "Consolas",
  "fontScale": 1, "radius": 0, "border": 1
}
```

| Clave | Qué es |
|---|---|
| `paper`, `panel`, `bar` | Fondo, botones y paneles, barra lateral y campos |
| `ink`, `muted`, `line` | Texto, texto secundario, bordes |
| `accent`, `accentInk` | Botón principal y su texto |
| `highlight` | Opción elegida del menú |
| `font`, `titleFont`, `monoFont` | Letras instaladas en Windows |
| `fontScale` | Tamaño de letra, de 0.85 a 1.15 |
| `radius`, `border` | Redondeo (0 a 20) y grosor del borde (1 a 3) |
