# Bridge

Usá tu celular Android desde Windows, por cable o por Wi-Fi. Sin cuentas, sin servicios externos y sin instalar nada en el celular.

![Bridge con el estilo Hebras](imagenes/hebras.png)

## Qué hace
- Muestra y controla la pantalla, o abre cada app en su propia ventana, vertical u horizontal.
- Avisa las notificaciones del celular en la PC.
- Usa la cámara del celular en videollamadas (con OBS Studio instalado).
- Captura y graba la pantalla.
- Envía y trae fotos y archivos.
- Hace sonar el celular para encontrarlo, aunque esté en silencio.
- Deja listo el Wi-Fi al conectar el cable, para poder desenchufarlo.
- Revisa si podrías manejar el celular desde la PC con la pantalla rota.
- Tiene tres estilos: Hebras, Terminal y Manifiesto.

| Terminal | Manifiesto |
| --- | --- |
| ![Estilo Terminal](imagenes/terminal.png) | ![Estilo Manifiesto](imagenes/manifiesto.png) |

## Requisitos
- Windows 10 u 11 de 64 bits.
- Android 12 o posterior, con la depuración USB activada en Opciones para desarrolladores.

Se probó en Windows 11 con un Motorola Edge 20 Lite (Android 13).

## Compilar
Hace falta el SDK de .NET 10 y [scrcpy](https://github.com/Genymobile/scrcpy) para Windows de 64 bits, descomprimido en `publicado\scrcpy`. Los pasos y la lista de prueba están en [LEEME.md](LEEME.md).

Para crear el instalador:

```powershell
powershell -ExecutionPolicy Bypass -File herramientas\instalador\armar.ps1
```

## Créditos
Funciona gracias a [scrcpy](https://github.com/Genymobile/scrcpy), de Genymobile, y a adb, de Google.
