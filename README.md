# Bridge

Usá tu celular Android desde Windows, por cable o por Wi-Fi. Sin cuentas, sin servicios externos y sin instalar nada en el celular.

![Bridge con el estilo Hebras](imagenes/hebras.png)

## Instalar
1. Descargá `InstalarBridge.exe` desde [la última versión](https://github.com/Mushiinu/bridge-android/releases/latest) y ejecutalo. **El instalador incluye todos los componentes necesarios**, como scrcpy, adb y .NET. No necesitás instalarlos por separado ni tener permisos de administrador.
2. En el celular, activá la **depuración USB** en Opciones para desarrolladores.
3. Conectalo por cable y aceptá el permiso para esa PC. Bridge lo reconoce solo.

Windows puede avisar que el editor es desconocido, porque el instalador no está firmado. Se sigue con **Más información** y **Ejecutar de todas formas**.

**Requisitos:** Windows 10 u 11 de 64 bits y Android 12 o posterior. Se probó en Windows 11 con un Motorola Edge 20 Lite (Android 13).

**Opcional:** [OBS Studio](https://obsproject.com), solo para usar el celular como cámara en videollamadas.

## Qué hace
- Muestra y controla la pantalla, o abre cada app en su propia ventana, vertical u horizontal.
- Muestra las apps con sus íconos, con las favoritas y las más usadas primero.
- Avisa las notificaciones del celular en la PC.
- Usa la cámara del celular en videollamadas.
- Captura y graba la pantalla.
- Envía y trae fotos y archivos.
- Hace sonar el celular para encontrarlo, aunque esté en silencio.
- Deja listo el Wi-Fi al conectar el cable, para poder desenchufarlo.
- Revisa si podrías manejar el celular desde la PC con la pantalla rota.
- Tiene tres estilos: Hebras, Terminal y Manifiesto.

| Terminal | Manifiesto |
| --- | --- |
| ![Estilo Terminal](imagenes/terminal.png) | ![Estilo Manifiesto](imagenes/manifiesto.png) |

## Inspiración
El nombre y los tres estilos están inspirados en **Death Stranding**. Gracias a **Hideo Kojima** y a todo el equipo de Kojima Productions por crear un juego que transmite una idea tan poderosa: tender puentes, derribar barreras y volver a conectar a las personas.

Bridge es un proyecto hecho por un fan. No está afiliado a Kojima Productions ni a Sony, y no utiliza imágenes, logotipos ni otros materiales del juego.

**Keep on keeping on.** 🤝👍

## Créditos
Funciona gracias a [scrcpy](https://github.com/Genymobile/scrcpy), de Genymobile, y a adb, de Google.

## Compilar (solo para programadores)
Para usar Bridge no hace falta nada de esto.

Se necesita el SDK de .NET 10 y [scrcpy](https://github.com/Genymobile/scrcpy) para Windows de 64 bits, descomprimido en `publicado\scrcpy`. Los pasos y la lista de prueba están en [LEEME.md](LEEME.md).

Para crear el instalador:

```powershell
powershell -ExecutionPolicy Bypass -File herramientas\instalador\armar.ps1
```
