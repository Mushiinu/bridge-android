# Puente Moto - etapa 2 (refactorización)

- original/  copia de seguridad de la primera versión
- src/       Core (lógica) y App (WinForms)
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
5. Cargar apps y abrir una en ventana aparte.
6. Enviar un archivo con el botón y otro arrastrando.
7. Cerrar la app con sesiones abiertas: deben cerrarse.
