# Puente Moto: traspaso para Claude Code

Actualizado el 29 de diciembre de 2026.

## Objetivo
Alternativa propia y estable a Motorola Smart Connect: integrar un Motorola Edge 20 Lite (Android 13) con Windows 10 y 11 de 64 bits. Priorizar estabilidad, modularidad y seguridad, no solo que compile.

## Decisiones aprobadas
- C#, .NET 10 LTS y WinForms. Una sola base de código, compilación `win-x64` autocontenida. No Python.
- ADB y scrcpy como motores; no reimplementar lo que ya resuelven.
- App auxiliar Android liviana en Kotlin con `NotificationListenerService`: permisos mínimos, comunicación por ADB, nada a servicios externos.
- OBS (ya instalado) con obs-websocket y OBS Virtual Camera. Puente Moto crea y administra su escena `Puente Moto`:
  - preservar las escenas existentes y restaurar la anterior;
  - no cerrar OBS si ya estaba abierto;
  - no detener una cámara virtual que la app no inició;
  - advertir antes de cambiar de escena si OBS graba o transmite.
- Refactorización autorizada, por etapas.

## Reglas de trabajo
- Inspeccionar todo el proyecto antes de modificar y hacer copia de seguridad.
- Conservar las funciones existentes; justificar cualquier eliminación.
- Una etapa o módulo por vez, compilando y probando antes de avanzar.
- Al cerrar cada etapa, informar archivos creados, modificados y eliminados, y pruebas superadas.
- No inventar APIs; verificar la viabilidad antes. Verificar dependencias en Windows 10 y 11.
- Sin root, sin ADB en redes públicas, sin credenciales innecesarias, sin concatenar comandos, sin bloquear la interfaz. Cerrar procesos al salir.

## Estado actual (etapa 2: refactorización, sin cerrar)
Código en `PuenteMoto-etapa2.zip`:
- `original/`: copia de la primera versión (un solo formulario).
- `src/PuenteMoto.Core/`: `ProcessRunner` (tiempo límite, cancelación), `AdbService`, `ScrcpyService` (sin sesiones duplicadas).
- `src/PuenteMoto.App/`: `Program.cs`, `MainForm.cs`.
- `tests/PuenteMoto.Core.Tests/`: pruebas de consola sin paquetes externos.

Funciones conservadas: detección USB/Wi-Fi, `adb tcpip` y desactivación, pantalla, cámara frontal 1280x720, lista y apertura de apps en ventana aparte, envío de archivos a Descargas con botón y arrastrando. Nuevo: botón para detener pantalla y cámara; sesiones cerradas al salir.

Verificado en Linux con dispositivos simulados (9 pruebas): lectura de equipos, orden de apps, falta de Wi-Fi, `adb connect` fallido, ruta como un solo argumento, ejecución y corte por tiempo, sesiones duplicadas y detención.

**No verificado:** la app WinForms nunca se compiló (no había acceso a NuGet) y nada se probó en Windows ni con el teléfono.

## Primera tarea
1. Compilar y probar:

       dotnet run --project tests/PuenteMoto.Core.Tests
       dotnet publish src/PuenteMoto.App -c Release -r win-x64 --self-contained -o publicado

2. Copiar scrcpy 5.1 (incluye adb) en `publicado\scrcpy\`.
3. Probar en Windows 10 y 11: USB; Wi-Fi y desactivar; pantalla (abrir dos veces, detener); cámara; lista y apertura de apps; envío por botón y arrastre; cierre con sesiones abiertas.
4. Corregir lo que falle y cerrar la etapa antes de seguir.

## Pendientes conocidos
- Job Objects para cerrar hijos si la app se cuelga.
- Unificar el mismo teléfono por USB y Wi-Fi; detectar desconexiones (`adb track-devices`).
- Verificar que el primer arranque del servidor `adb` no quede esperando con la salida redirigida.
- Error claro si falta la carpeta `scrcpy`.
- `adb push` todavía sobrescribe sin preguntar.
- La IP se toma solo de `wlan0`.

## Orden siguiente
1. **Conectividad:** emparejamiento inalámbrico (`adb pair`, puerto dinámico, `adb mdns services`) además de `tcpip`; recordar equipos, reconectar, desconectar.
2. **Portapapeles bidireccional:** solo texto, con interruptor, sin bucles. scrcpy solo pasa de Windows a Android al pegar en su ventana; prototipar un cliente del protocolo de scrcpy-server (interno, fijar versión) y, si falla, usar la app auxiliar para escribir en Android (no puede leer en segundo plano).
3. **Pantalla y cámara:** resolución, FPS, calidad, audio, cámara frontal o trasera, estado de sesiones; OBS (28+, `GetVirtualCamStatus`, `StartVirtualCam`, `StopVirtualCam`, solo `localhost`, contraseña cifrada con DPAPI). La cámara virtual no lleva audio.
4. **Interfaz:** barra lateral (Pantalla, Portapapeles, Notificaciones, Cámara, Archivos, Actividad), cabecera con estado, tema claro y oscuro propio (el nativo de WinForms es solo de Windows 11).
5. **Archivos:** ambos sentidos, carpetas, progreso, velocidad, cancelar, confirmar sobrescritura (evaluar AdvancedSharpAdbClient).
6. **Notificaciones:** app, título, texto y hora, sin duplicados, activable; `adb forward` con token. En Android 13 puede requerir "Permitir ajustes restringidos". Responder queda para después.
7. **Distribución** y documentación. Evaluar recién entonces una webcam propia (no `MFCreateVirtualCamera`, es solo Windows 11).
