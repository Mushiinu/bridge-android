# Bridge - etapa 2 (refactorización)

- original/  copia de seguridad de la primera versión
- respaldo-etapa2/  versión anterior, con la ventana en WinForms
- src/       Core (lógica) y App (WPF)
- tests/     pruebas de la lógica, sin paquetes externos

En la PC (SDK de .NET 10):

    dotnet run --project tests/PuenteMoto.Core.Tests
    dotnet publish src/PuenteMoto.App -c Release -r win-x64 --self-contained -o publicado

Copiar scrcpy (con adb) en publicado\scrcpy\ y abrir publicado\PuenteMoto.exe.

## Lista de prueba (repetir en Windows 10 y 11)
1. Buscar celular por USB.
2. Conectar por Wi-Fi, elegir el equipo (Wi-Fi) y desactivar.
3. Pantalla: abrir, intentar abrirla dos veces, detener.
4. Cámara: abrir y detener.
5. Apps: se cargan solas; buscar una, abrirla en ventana aparte y girarla.
6. Enviar un archivo con el botón y otro arrastrando. Traer una foto, un video y un archivo de una carpeta: quedan en Descargas\Bridge.
7. La cruz esconde la app junto al reloj. Salir (clic derecho en el ícono) la cierra, con las sesiones que estén abiertas.
8. Notificaciones: aparecen solas en unos segundos; doble clic abre la app. Las nuevas muestran un cartel de Windows.
9. Vincular sin cable (Android 11 o posterior): con el código, y después cerrar y abrir la app: debe conectarse sola.
10. Videollamadas (con OBS Studio instalado, sin abrirlo): tocar Usar cámara y elegir "OBS Virtual Camera" en la videollamada.
11. Emergencia: el indicador aparece debajo de la batería; tocarlo muestra qué falta.
12. Arranca con Windows junto al reloj, sin mostrar la ventana. Se cambia en el clic derecho del ícono. Abrirla dos veces muestra la que ya está.
13. Opciones: cámara frontal o trasera y giro (también durante una videollamada), sonido de las apps en la PC y pantalla del celular apagada.
14. Capturar y Grabar: quedan en Descargas\Bridge. La grabación termina con el mismo botón o cerrando su ventana.
15. Hacer sonar: probar con el celular en silencio y en No molestar; el volumen y No molestar vuelven a como estaban.
16. Estilo: en Opciones, elegir Hebras, Terminal o Manifiesto. Cambia al instante, no corta lo que esté abierto y se recuerda al volver a abrir.
17. Animaciones: cada estilo tiene las suyas. Se apagan en Opciones, y también si Windows tiene desactivados los efectos de animación.
18. Wi-Fi automático: conectar por USB, esperar el mensaje "Wi-Fi listo" en la actividad y desenchufar; el celular tiene que seguir conectado, ahora por Wi-Fi. Se desactiva en Opciones.
19. Apps: la estrella pone una app en Favoritas; después van las más usadas y al final todas, con su ícono real. Actualizar apps vuelve a leer los íconos.
20. Instalador: `powershell -ExecutionPolicy Bypass -File herramientas\instalador\armar.ps1` crea `instalador\InstalarBridge.exe`. Se desinstala desde Configuración, Aplicaciones.
