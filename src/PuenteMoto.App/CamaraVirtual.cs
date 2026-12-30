using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PuenteMoto.Core;
namespace PuenteMoto.App;

/// <summary>
/// Envía lo que muestra la ventana de scrcpy a "OBS Virtual Camera", para usarlo en videollamadas.
/// Ese controlador se instala con OBS y lee los cuadros de una memoria compartida; OBS no hace falta abierto.
/// </summary>
sealed class CamaraVirtual : IDisposable
{
    const int Ancho = 1280, Alto = 720, PorSegundo = 30;
    const int Cuadro = Ancho * Alto * 3 / 2;
    // Formato de OBS (shared-memory-queue): encabezado y tres cuadros, cada uno precedido por 32 bytes con su hora
    const int Encabezado = 96, AntesDelCuadro = 32, Paso = (Cuadro + AntesDelCuadro + 31) / 32 * 32;
    const int EnUso = 2, Cerrando = 3;

    public static bool Instalada =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\CLSID\{A3FCE0F5-3493-419F-958A-ABA1250EC20B}\InprocServer32", "", null) is string ruta && File.Exists(ruta);

    readonly MemoryMappedFile memoria;
    readonly MemoryMappedViewAccessor vista;
    readonly CancellationTokenSource fin = new();
    readonly Thread hilo;
    volatile int proceso;

    /// <summary>Pasa a mostrar otra ventana sin cortar la transmisión: una videollamada en curso sigue andando.</summary>
    public void Seguir(int otroProceso) => proceso = otroProceso;

    /// <param name="proceso">Proceso de scrcpy cuya ventana se transmite.</param>
    /// <param name="avisar">Recibe mensajes para el usuario, desde otro hilo.</param>
    public CamaraVirtual(int proceso, Action<string> avisar)
    {
        this.proceso = proceso;
        memoria = Crear();
        vista = memoria.CreateViewAccessor();
        for (var i = 0; i < 3; i++) vista.Write(12 + i * 4, Encabezado + i * Paso);
        vista.Write(28, Ancho);
        vista.Write(32, Alto);
        vista.Write(40, 10_000_000L / PorSegundo);
        vista.Write(8, 1);   // empezando
        hilo = new(() => Transmitir(avisar)) { IsBackground = true, Name = "Cámara virtual" };
        hilo.Start();
    }

    static MemoryMappedFile Crear()
    {
        // Al reabrir la cámara, la videollamada puede tardar un momento en soltar la memoria anterior
        for (var intento = 1; ; intento++)
            try { return MemoryMappedFile.CreateNew("OBSVirtualCamVideo", Encabezado + 3 * Paso); }
            catch (IOException) when (intento < 10) { Thread.Sleep(100); }
            catch (IOException) { throw new InvalidOperationException("La cámara virtual está ocupada. Detenela en OBS y volvé a abrir la cámara."); }
    }

    void Transmitir(Action<string> avisar)
    {
        SetThreadDpiAwarenessContext(-4);   // medidas reales aunque Windows use otra escala
        using var captura = new Captura();
        var nv12 = new byte[Cuadro];
        var reloj = Stopwatch.StartNew();
        uint numero = 0;
        var avisada = false;
        var proximo = 0.0;
        while (!fin.IsCancellationRequested)
        {
            // Contra una hora fija: las esperas de Windows son imprecisas y así no se acumula el atraso
            proximo = Math.Max(proximo, reloj.ElapsedMilliseconds - 100) + 1000.0 / PorSegundo;
            if (Ventanas.De(proceso) is { } ventana)
            {
                if (IsIconic(ventana))
                {
                    if (!avisada) avisar("La cámara se congela si minimizás su ventana. Dejala abierta; puede quedar tapada por otras.");
                    avisada = true;
                }
                else if (captura.Tomar(ventana))
                {
                    avisada = false;
                    CuadroNv12.Convertir(captura.Puntos, nv12, Ancho, Alto);
                    Escribir(++numero, nv12, reloj.ElapsedTicks * (1_000_000_000L / Stopwatch.Frequency));
                }
            }
            var resto = (int)(proximo - reloj.ElapsedMilliseconds);
            if (resto > 0) fin.Token.WaitHandle.WaitOne(resto);
        }
    }

    void Escribir(uint numero, byte[] nv12, long hora)
    {
        var lugar = Encabezado + numero % 3 * Paso;
        vista.Write(0, numero);
        vista.Write(lugar, hora);
        vista.WriteArray(lugar + AntesDelCuadro, nv12, 0, nv12.Length);
        Thread.MemoryBarrier();
        vista.Write(4, numero);
        vista.Write(8, EnUso);
    }

    public void Dispose()
    {
        fin.Cancel();
        hilo.Join(2000);
        vista.Write(8, Cerrando);
        vista.Dispose();
        memoria.Dispose();
    }

    /// <summary>Copia el contenido de una ventana, aunque esté tapada, llevado a 1280x720 sin deformarlo.</summary>
    sealed class Captura : IDisposable
    {
        public readonly int[] Puntos = new int[Ancho * Alto];
        readonly IntPtr salida = CreateCompatibleDC(IntPtr.Zero), origen = CreateCompatibleDC(IntPtr.Zero);
        readonly IntPtr imagen, memoria;
        IntPtr copia;
        Rect medida;

        public Captura()
        {
            var info = new InfoImagen { Largo = 40, Ancho = Ancho, Alto = -Alto, Planos = 1, Bits = 32 };
            imagen = CreateDIBSection(salida, ref info, 0, out memoria, IntPtr.Zero, 0);
            SelectObject(salida, imagen);
            SetStretchBltMode(salida, 4);
        }

        public bool Tomar(IntPtr ventana)
        {
            if (!GetClientRect(ventana, out var r) || r.Derecha < 16 || r.Abajo < 16) return false;
            if (r.Derecha != medida.Derecha || r.Abajo != medida.Abajo)
            {
                var pantalla = GetDC(IntPtr.Zero);
                var nueva = CreateCompatibleBitmap(pantalla, r.Derecha, r.Abajo);
                ReleaseDC(IntPtr.Zero, pantalla);
                SelectObject(origen, nueva);
                if (copia != IntPtr.Zero) DeleteObject(copia);
                copia = nueva;
                medida = r;
            }
            const int SoloInterior = 1, ContenidoCompleto = 2;
            if (!PrintWindow(ventana, origen, SoloInterior | ContenidoCompleto)) return false;

            var escala = Math.Min((double)Ancho / r.Derecha, (double)Alto / r.Abajo);
            int ancho = (int)(r.Derecha * escala), alto = (int)(r.Abajo * escala);
            const int Copiar = 0xCC0020, Negro = 0x42;
            if (ancho != Ancho || alto != Alto) PatBlt(salida, 0, 0, Ancho, Alto, Negro);
            StretchBlt(salida, (Ancho - ancho) / 2, (Alto - alto) / 2, ancho, alto, origen, 0, 0, r.Derecha, r.Abajo, Copiar);
            GdiFlush();
            Marshal.Copy(memoria, Puntos, 0, Puntos.Length);
            return true;
        }

        public void Dispose()
        {
            DeleteDC(salida);
            DeleteDC(origen);
            DeleteObject(imagen);
            if (copia != IntPtr.Zero) DeleteObject(copia);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Izquierda, Arriba, Derecha, Abajo; }
    [StructLayout(LayoutKind.Sequential)]
    struct InfoImagen { public int Largo, Ancho, Alto; public short Planos, Bits; public int Compresion, Tamano, X, Y, Usados, Importantes, Colores; }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr modo);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int modo);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int ancho, int alto);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref InfoImagen info, int uso, out IntPtr puntos, IntPtr seccion, int desde);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr objeto);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr objeto);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int modo);
    [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr dc, int x, int y, int ancho, int alto, int modo);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr a, int x, int y, int ancho, int alto, IntPtr de, int dx, int dy, int dancho, int dalto, int modo);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
}
