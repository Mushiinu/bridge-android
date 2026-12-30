using System.IO;
using Path = System.IO.Path;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using PuenteMoto.App.Temas;
using PuenteMoto.Core;
namespace PuenteMoto.App;

record FilaApp(string Nombre, string Paquete, string Inicial, Brush Color, ImageSource? Icono, bool Fija, string Grupo)
{
    public bool ConIcono => Icono != null;
    public string NombreEstrella => (Fija ? "Sacar de favoritas " : "Poner en favoritas ") + Nombre;
}
record AppAbierta(string Serie, string Paquete, string Nombre, bool Horizontal);
record FilaAviso(string App, string Paquete, string Titulo, string Texto, string Hora, string Inicial, Brush Color);

public partial class MainWindow : Window
{
    static readonly string Carpeta = Path.Combine(AppContext.BaseDirectory, "scrcpy");
    static readonly string RutaAdb = Path.Combine(Carpeta, "adb.exe");
    static readonly Brush[] Colores = [.. new[] { "#3D6BD6", "#7A55D1", "#0F8A7E", "#B5527F", "#B0672A", "#3A7F4B", "#4A6A8F" }.Select(Pincel)];

    readonly ProcessRunner runner = new();
    readonly AdbService adb;
    readonly ScrcpyService scrcpy = new(Path.Combine(Carpeta, "scrcpy.exe"), RutaAdb);
    readonly DispatcherTimer reloj = new() { Interval = TimeSpan.FromSeconds(4) };

    readonly Vinculados vinculados = new(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\PuenteMoto\vinculados.txt"));
    readonly Novedades novedades = new();
    readonly Carteles carteles;

    static readonly string RutaOpciones = Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\PuenteMoto\opciones.json");
    Opciones opciones = Opciones.Leer(RutaOpciones);
    string? serieOscura;          // celular con la pantalla apagada a pedido
    int intentosOscura;
    bool sonando, cambiandoCamara;
    readonly Dictionary<string, AppAbierta> appsAbiertas = [];
    CamaraVirtual? camaraVirtual;
    TraerWindow? ventanaTraer;
    List<Requisito>? requisitos;  // resultado del último control de emergencia
    List<AppCelular> todasLasApps = [];
    Dictionary<string, TimeSpan> usoCelular = [];
    readonly Preferidas preferidas = new(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\PuenteMoto\preferidas.json"));
    static readonly string CarpetaIconos = Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\PuenteMoto\iconos");
    readonly Dictionary<string, ImageSource> iconos = [];
    Task cargaIconos = Task.CompletedTask;
    bool renovarIconos;           // al tocar Actualizar apps: alguna pudo cambiar de ícono
    List<Notificacion> ultimosAvisos = [], avisosMostrados = [];
    string? idCelular;            // celular elegido, sea por USB o Wi-Fi
    string? idApps;               // celular al que pertenecen las apps cargadas
    Task cargaApps = Task.CompletedTask;
    Task preparandoWifi = Task.CompletedTask;
    string? wifiPreparado;        // dirección que quedó lista al conectar el cable
    readonly HashSet<string> conWifiListo = [];   // celulares por cable a los que ya no hay que prepararles el Wi-Fi
    int ocupado;                  // acciones en curso: mientras tanto no se consulta de fondo
    bool consultando, cambiandoLista, cerrada, saliendo;
    bool reconectando, sinReconexion;   // sinReconexion: se desactivó el Wi-Fi a propósito

    public MainWindow()
    {
        Movimiento.Activo = opciones.Animaciones;
        Movimiento.Preparar();
        Tema.Aplicar(opciones.Tema);
        InitializeComponent();
        PonerVista();
        Environment.SetEnvironmentVariable("ADB", RutaAdb);
        adb = new(runner, RutaAdb);
        carteles = new(TraerAlFrente, Salir);

        Al(buscar, async () => { sinReconexion = false; await Buscar(); if (SerieElegida == null) await Reconectar(); });
        Al(vincular, Vincular);
        Al(conectarWifi, async () => { Anotar("Conectando por Wi-Fi..."); try { await adb.ConectarWifi(Serie); } finally { await Buscar(); } });
        Al(desactivarWifi, async () => { Anotar("Desactivando Wi-Fi..."); try { await Desactivar(Serie); } finally { await Buscar(); } });
        Al(pantalla, () => Sesion("pantalla", "--window-title=Bridge - Pantalla"));
        Al(camara, UsarCamara);
        Al(traer, () => { Traer(); return Task.CompletedTask; });
        emergencia.Click += (_, _) => { if (requisitos != null) new EmergenciaWindow(requisitos, RevisarEmergencia) { Owner = this }.ShowDialog(); };
        Al(detener, () => { scrcpy.DetenerTipo("pantalla"); scrcpy.DetenerTipo("camara"); scrcpy.DetenerTipo("grabacion"); MarcarSesiones(); return Task.CompletedTask; });
        Al(girar, GirarApp);
        Al(capturar, async () => Anotar("Captura guardada: " + await new ArchivosCelular(runner, RutaAdb, Serie).Capturar(TraerWindow.Destino)));
        Al(grabar, Grabar);
        Al(sonar, Sonar);
        ajustes.Click += (_, _) => new OpcionesWindow(opciones, AplicarOpciones) { Owner = this }.ShowDialog();
        Al(enviar, async () =>
        {
            var d = new OpenFileDialog { Multiselect = true, Title = "Enviar al celular" };
            if (d.ShowDialog(this) == true) await Enviar(d.FileNames);
        });
        Al(cargarApps, () => { renovarIconos = true; return CargarApps(Serie); });
        apps.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(async (_, e) =>
        {
            if (e.OriginalSource is Button { DataContext: FilaApp fila, Tag: "estrella" })
            {
                await Seguro(() => { preferidas.Alternar(fila.Paquete); return Task.CompletedTask; });
                Filtrar();
            }
            else if (e.OriginalSource is Button { DataContext: FilaApp f } b) await Accion(b, () => AbrirApp(f.Paquete, f.Nombre));
        }));
        avisos.MouseDoubleClick += async (_, e) =>
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is FilaAviso f) await Seguro(() => AbrirApp(f.Paquete, f.App));
        };
        filtro.TextChanged += (_, _) => Filtrar();
        equipos.SelectionChanged += async (_, _) => { if (!cambiandoLista) await Seguro(MostrarCelular); };

        scrcpy.Mensaje += Anotar;
        DragEnter += (_, e) => Resaltar(e.Data.GetDataPresent(DataFormats.FileDrop));
        DragLeave += (_, _) => Resaltar(false);
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += async (_, e) => { Resaltar(false); if (e.Data.GetData(DataFormats.FileDrop) is string[] r) await Seguro(() => Enviar(r)); };

        IsVisibleChanged += (_, _) => { if (IsVisible) Movimiento.EntrarVista((UserControl)lugar.Content); Animar(); };
        StateChanged += (_, _) => Animar();
        Application.Current.Activated += (_, _) => { enPrimerPlano = true; Animar(); };
        Application.Current.Deactivated += (_, _) => { enPrimerPlano = false; Animar(); };

        reloj.Tick += async (_, _) => await Consultar();
        Closed += (_, _) => { cerrada = true; reloj.Stop(); carteles.Dispose(); camaraVirtual?.Dispose(); scrcpy.Dispose(); if (serieOscura is { } s) Task.Run(() => Reposar(s)).Wait(3000); };
    }

    // Muda los controles a los huecos de la vista del tema
    void PonerVista()
    {
        if (lugar.Content is DependencyObject anterior) foreach (var h in Tema.Huecos(anterior).ToList()) h.Child = null;
        almacen.Children.Clear();
        var vista = Tema.Vista(opciones.Tema);
        foreach (var h in Tema.Huecos(vista).ToList()) h.Child = (UIElement)FindName(h.De);
        lugar.Content = vista;
        Movimiento.Correr(zona, zonaViva);
        if (IsVisible) Movimiento.EntrarVista(vista);
        Animar();
    }

    // Lo que se mueve sin parar: nunca con la ventana oculta, y el fondo solo mientras se usa la app
    bool enPrimerPlano, zonaViva;
    void Animar()
    {
        if (lugar.Content is not UserControl vista) return;
        var aLaVista = Movimiento.Activo && IsVisible && WindowState != WindowState.Minimized;
        foreach (var f in Tema.Buscar<FondoVivo>(vista)) f.Mover(Movimiento.Activo, aLaVista && enPrimerPlano);
        foreach (var p in Tema.Buscar<Puente>(vista)) p.Fluir(aLaVista && scrcpy.Procesos("").Count > 0);
        Movimiento.Pulsar(grabar, aLaVista && scrcpy.ActivaTipo("grabacion"));
        Movimiento.Pulsar(sonar, aLaVista && sonando);
    }

    /// <summary>Empieza a trabajar, con la ventana a la vista o solo junto al reloj.</summary>
    public async void Arrancar()
    {
        await Seguro(() => { Inicio.Preparar(); return Task.CompletedTask; });
        await Seguro(Buscar);
        if (cerrada) return;
        reloj.Start();
        if (SerieElegida == null) await Reconectar();
    }

    // La cruz solo esconde la ventana; para cerrar del todo está Salir, en el ícono junto al reloj
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (saliendo) return;
        e.Cancel = true;
        Hide();
        if (Inicio.PrimeraVez("AvisoSegundoPlano"))
            carteles.Mostrar("Bridge sigue funcionando", "", "Queda junto al reloj para avisarte. Para cerrarla del todo, clic derecho en su ícono y Salir.");
    }

    public void PermitirCierre() => saliendo = true;

    void Salir()
    {
        saliendo = true;
        Close();
        Application.Current.Shutdown();
    }
    // Barra de título oscura, en Windows 10 (2004 o posterior) y 11
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr ventana, int atributo, ref int valor, int largo);
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        OscurecerTitulo(this);
    }

    internal static void OscurecerTitulo(Window ventana)
    {
        var si = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(ventana).Handle, 20, ref si, sizeof(int));
        if (ventana is not MainWindow && ventana.Content is UIElement contenido) Movimiento.Entrar(contenido, 0, 12, 0, 240);
    }

    string? SerieElegida => (equipos.SelectedItem as Equipo)?.Serie;
    string Serie => SerieElegida ?? throw new InvalidOperationException("No hay celular. Conectalo y tocá Buscar celular.");

    // --- Acciones ---

    void Al(Button b, Func<Task> accion) => b.Click += async (_, _) => await Accion(b, accion);

    async Task Accion(Button b, Func<Task> accion)
    {
        b.IsEnabled = false;
        await preparandoWifi;
        await Seguro(accion);
        b.IsEnabled = true;
    }

    async Task Seguro(Func<Task> accion)
    {
        ocupado++;
        try { await accion(); }
        catch (Exception ex) { Anotar(ex.Message); }
        finally { ocupado--; }
    }

    void Anotar(string texto)
    {
        if (cerrada) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Anotar(texto)); return; }
        // Puede quedar abierta semanas
        if (registro.Text.Length > 60_000) registro.Text = registro.Text[^30_000..];
        registro.AppendText(texto.Trim() + Environment.NewLine);
        registro.ScrollToEnd();
    }

    async Task Sesion(string tipo, params string[] args)
    {
        var serie = Serie;
        // Leer las apps usa el mismo archivo temporal en el celular: no se mezclan
        await preparandoWifi;
        if (!cargaApps.IsCompleted) { Anotar("Terminando de leer las apps..."); await cargaApps; }
        await scrcpy.EsperarLimpieza();
        scrcpy.Iniciar(tipo + ":" + serie, serie, args);
        MarcarSesiones();
    }

    async Task UsarCamara()
    {
        var clave = "camara:" + Serie;
        await Sesion("camara", [.. opciones.ArgumentosCamara(), "--window-title=Bridge - Camara"]);
        if (!CamaraVirtual.Instalada)
        {
            Anotar("Para usarla en videollamadas hace falta tener OBS Studio instalado (obsproject.com).");
            return;
        }
        var proceso = scrcpy.Procesos(clave).Keys.First();
        if (camaraVirtual != null) { camaraVirtual.Seguir(proceso); return; }
        camaraVirtual = await Task.Run(() => new CamaraVirtual(proceso, Anotar));
        Anotar("En la videollamada elegí la cámara \"OBS Virtual Camera\". No hace falta abrir OBS.");
    }

    async Task AplicarOpciones(Opciones nuevas)
    {
        Movimiento.Activo = nuevas.Animaciones;
        if (nuevas.Tema != opciones.Tema)
        {
            opciones = opciones with { Tema = nuevas.Tema };
            Tema.Aplicar(nuevas.Tema);
            PonerVista();
        }
        var otraCamara = nuevas.CamaraTrasera != opciones.CamaraTrasera || nuevas.GiroCamara != opciones.GiroCamara;
        opciones = nuevas;
        await Seguro(async () =>
        {
            nuevas.Guardar(RutaOpciones);
            if (!otraCamara || !scrcpy.ActivaTipo("camara")) return;
            cambiandoCamara = true;
            try
            {
                scrcpy.DetenerTipo("camara");
                await UsarCamara();
            }
            finally { cambiandoCamara = false; }
        });
        MarcarSesiones();
    }

    async Task Grabar()
    {
        if (scrcpy.ActivaTipo("grabacion")) { scrcpy.DetenerTipo("grabacion"); return; }
        Directory.CreateDirectory(TraerWindow.Destino);
        var archivo = Path.Combine(TraerWindow.Destino, $"Grabación {DateTime.Now:yyyy-MM-dd HH.mm.ss}.mp4");
        var clave = ScrcpyService.Grabacion + Serie;
        await Sesion("grabacion", "--record=" + archivo, "--window-title=Bridge - Grabando");
        Anotar("Grabando. Para terminar, tocá Grabar de nuevo o cerrá esa ventana.");
        _ = AvisarFin();

        async Task AvisarFin()
        {
            while (scrcpy.Activa(clave)) await Task.Delay(400);
            MarcarSesiones();
            Anotar(File.Exists(archivo) && new FileInfo(archivo).Length > 0 ? "Grabación guardada: " + archivo : "No se pudo grabar.");
        }
    }

    async Task Sonar()
    {
        var timbre = new Timbre(runner, RutaAdb, Serie);
        if (sonando) { sonando = false; sonar.Content = "Hacer sonar"; await timbre.Callar(); return; }
        if (!await timbre.Sonar())
        {
            await timbre.Callar();
            throw new InvalidOperationException("No pude hacerlo sonar: el reloj de este celular no respondió.");
        }
        sonando = true;
        sonar.Content = "Dejar de sonar";
        Animar();
        Anotar($"Está sonando. Se calla solo en {Timbre.Segundos} segundos.");
        _ = Volver();

        async Task Volver()
        {
            for (var i = 0; i < Timbre.Segundos * 2 && sonando; i++) await Task.Delay(500);
            sonando = false;
            sonar.Content = "Hacer sonar";
            Animar();
        }
    }

    // Una sesión aparte y sin ventana mantiene apagada la pantalla: si lo hiciera cada ventana,
    // al cerrar o girar una se volvería a prender
    void CuidarPantalla()
    {
        var abiertas = new[] { "pantalla:", "app-", ScrcpyService.Grabacion }.SelectMany(t => scrcpy.Procesos(t)).ToList();
        if (!opciones.ApagarPantalla || abiertas.Count == 0)
        {
            intentosOscura = 0;
            if (serieOscura is not { } anterior) return;
            serieOscura = null;
            scrcpy.DetenerTipo("oscura");
            _ = ReposarSinUso(anterior);
            return;

            async Task ReposarSinUso(string serie)
            {
                do await Task.Delay(4000); while (!cerrada && (ocupado > 0 || scrcpy.Procesos("").Count > 0));
                if (!cerrada) await Reposar(serie);
            }
        }
        // Se espera a que las ventanas terminen de abrir: usan el mismo archivo temporal en el celular
        if (scrcpy.ActivaTipo("oscura") || intentosOscura >= 3 || ocupado > 0 || !cargaApps.IsCompleted || abiertas.Any(a => Ventanas.De(a.Key) == null)) return;
        intentosOscura++;
        var clave = abiertas[0].Value;
        serieOscura = clave[(clave.IndexOf(':') + 1)..];
        scrcpy.Iniciar("oscura:" + serieOscura, serieOscura, "--no-window", "--no-video", "--no-audio", "--turn-screen-off");
    }

    // Al terminar, scrcpy deja encendido el panel aunque el celular duerma: despertarlo y dormirlo lo apaga
    async Task Reposar(string serie)
    {
        try { await runner.Ejecutar(RutaAdb, ["-s", serie, "shell", "nohup sh -c 'sleep 4; if dumpsys power | grep -qE \"mWakefulness=(Dozing|Asleep)\"; then input keyevent 224; sleep 1; input keyevent 223; fi' >/dev/null 2>&1 &"], TimeSpan.FromSeconds(5)); }
        catch (Exception) { /* El celular ya no está conectado */ }
    }

    void Traer()
    {
        if (ventanaTraer != null) { ventanaTraer.Activate(); return; }
        ventanaTraer = new(new ArchivosCelular(runner, RutaAdb, Serie)) { Owner = this };
        ventanaTraer.Closed += (_, _) => ventanaTraer = null;
        ventanaTraer.Show();
    }

    async Task AbrirApp(string paquete, string nombre)
    {
        var app = new AppAbierta(Serie, paquete, nombre, Horizontal: false);
        await Sesion("app-" + paquete, ArgumentosDe(app));
        appsAbiertas[$"app-{paquete}:{app.Serie}"] = app;
        preferidas.Sumar(paquete);
    }

    string[] ArgumentosDe(AppAbierta app)
    {
        // La ventana no debe superar la pantalla, contando su barra de título
        var alto = Math.Min(app.Horizontal ? 630 : 800, (int)SystemParameters.WorkArea.Height - 50);
        return [app.Horizontal ? "--new-display=1280x720/256" : "--new-display=720x1280/256",
            "--start-app=" + app.Paquete, .. opciones.SonidoApps ? Array.Empty<string>() : ["--no-audio"], "--window-title=" + app.Nombre,
            "--window-height=" + alto, "--window-width=" + (app.Horizontal ? alto * 16 / 9 : alto * 9 / 16)];
    }

    // No todos los celulares actualizan el video al girar una pantalla ya abierta. En cambio, si se abre otra
    // ya girada, Android muda la app con lo que se estaba haciendo; recién entonces se cierra la primera.
    async Task GirarApp()
    {
        var abiertas = scrcpy.Procesos("app-");
        if (Ventanas.AlFrente(abiertas.Keys) is not { } proceso || !appsAbiertas.TryGetValue(abiertas[proceso], out var app))
        {
            Anotar("Primero abrí una app en ventana aparte.");
            return;
        }
        var clave = abiertas[proceso];
        await cargaApps;
        await scrcpy.EsperarLimpieza();
        app = app with { Horizontal = !app.Horizontal };
        var nuevo = scrcpy.Reemplazar(clave, app.Serie, ArgumentosDe(app));
        for (var i = 0; i < 40 && Ventanas.AlFrente([nuevo]) == null && scrcpy.Activa(clave); i++) await Task.Delay(200);
        if (Ventanas.AlFrente([nuevo]) == null)
        {
            scrcpy.Deshacer(clave);
            throw new InvalidOperationException("No se pudo girar la app.");
        }
        await Task.Delay(1500);
        scrcpy.DetenerAnterior(clave);
        appsAbiertas[clave] = app;
    }

    async Task Enviar(string[] rutas)
    {
        await preparandoWifi;
        var serie = Serie;
        foreach (var ruta in rutas)
        {
            textoZona.Text = "Enviando " + Path.GetFileName(ruta) + "...";
            Anotar(textoZona.Text);
            Movimiento.Correr(zona, zonaViva = true);
            try { await adb.Enviar(serie, ruta); }
            finally { Resaltar(false); }
            Anotar("Listo: quedó en Descargas.");
        }
    }

    // --- Celular ---

    async Task Buscar()
    {
        var todos = await adb.Equipos();
        foreach (var e in todos.Where(e => !e.Listo))
            Anotar($"{e.Serie}: {e.Estado} ({(e.Estado == "offline" ? "se cortó la conexión" : "revisá el permiso en el celular")})");
        await ActualizarLista(todos);
        Anotar($"Celulares encontrados: {equipos.Items.Count}");
    }

    async Task Vincular()
    {
        var d = new VincularWindow(adb) { Owner = this };
        if (d.ShowDialog() != true) return;
        sinReconexion = false;
        vinculados.Guardar(d.Conectado!);
        Anotar("Celular vinculado. La próxima vez se conecta solo.");
        await Buscar();
    }

    async Task Desactivar(string serie)
    {
        sinReconexion = true;
        wifiPreparado = null;
        var sinCable = new Equipo(serie, "").Vinculado || vinculados.Leer().Any(v => v.Direccion == serie);
        if (!sinCable) { await adb.DesactivarWifi(serie); return; }
        await adb.Desconectar(serie);
        Anotar("Desconectado. La depuración inalámbrica sigue activa en el celular: si no la usás, apagala ahí. Para volver, tocá Buscar celular.");
    }

    bool HayParaReconectar() => !sinReconexion && (wifiPreparado != null || vinculados.Leer().Count > 0);

    // Corre aparte de la consulta de fondo: si el celular no está en la red, adb tarda en responder
    async Task Reconectar()
    {
        if (reconectando || !HayParaReconectar()) return;
        reconectando = true;
        try
        {
            if (wifiPreparado is { } w && await adb.ConectarVinculado(new(w, w)) != null) return;
            foreach (var v in vinculados.Leer())
                if (await adb.ConectarVinculado(v) is { } listo) { vinculados.Guardar(listo); break; }
        }
        catch (Exception) { /* Se vuelve a intentar en unos segundos */ }
        finally { reconectando = false; }
    }

    async Task ActualizarLista(List<Equipo> todos)
    {
        var anterior = SerieElegida;
        var listos = todos.Where(e => e.Listo).ToList();
        conWifiListo.IntersectWith(listos.Select(e => e.Serie));
        cambiandoLista = true;
        equipos.ItemsSource = listos;
        equipos.SelectedIndex = listos.Count == 0 ? -1 : Math.Max(listos.FindIndex(e => e.Serie == anterior), 0);
        equipos.Visibility = listos.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        cambiandoLista = false;
        await MostrarCelular();
    }

    async Task MostrarCelular()
    {
        var serie = SerieElegida;
        idCelular = null;
        if (serie == null)
        {
            modelo.Text = "Sin celular";
            estado.Text = HayParaReconectar() ? "Buscando por Wi-Fi..." : "Desconectado";
            punto.SetResourceReference(Shape.FillProperty, "Suave");
            bateria.Text = carga.Text = "";
            Movimiento.Llenar(barraBateria, 0);
            emergencia.Visibility = Visibility.Collapsed;
            MostrarAvisos(null);
            return;
        }
        var info = await adb.Info(serie);
        if (serie != SerieElegida) return;
        MostrarInfo(serie, info);
        _ = RevisarEmergencia();
        if (info.Id != idApps && cargaApps.IsCompleted)
        {
            idApps = info.Id;
            _ = Seguro(() => CargarApps(serie));
        }
        await LeerAvisos(serie);
    }

    void MostrarInfo(string serie, InfoCelular info)
    {
        idCelular = info.Id;
        modelo.Text = info.Modelo;
        estado.Text = equipos.SelectedItem is Equipo { PorWifi: true } ? "Conectado por Wi-Fi" : "Conectado por USB";
        punto.SetResourceReference(Shape.FillProperty, "Bien");
        bateria.Text = info.Bateria == null ? "" : $"{info.Bateria} %";
        carga.Text = info.Cargando ? "Cargando" : "";
        Movimiento.Llenar(barraBateria, info.Bateria ?? 0);
    }

    /// <summary>Devuelve null si no se pudo consultar al celular.</summary>
    async Task<List<Requisito>?> RevisarEmergencia()
    {
        if (SerieElegida is not { } serie) return null;
        try
        {
            var r = await runner.Ejecutar(RutaAdb, ["-s", serie, "shell", Emergencia.Consulta], TimeSpan.FromSeconds(15));
            if (serie != SerieElegida || r.Salida.Trim() == "") return null;
            var porCable = equipos.Items.Cast<Equipo>().Any(e => !e.PorWifi && (e.Serie == serie || e.Serie == idCelular));
            requisitos = Emergencia.Evaluar(r.Salida, ClaveDeEstaPc(), porCable);
        }
        catch (Exception) { return null; }
        textoEmergencia.Text = EmergenciaWindow.Resumen(requisitos);
        puntoEmergencia.SetResourceReference(Shape.FillProperty, EmergenciaWindow.ColorDe(requisitos.Max(q => q.Nivel)));
        emergencia.Visibility = Visibility.Visible;
        return requisitos;
    }

    static string? ClaveDeEstaPc()
    {
        var archivo = Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\.android\adbkey.pub");
        return File.Exists(archivo) ? File.ReadAllText(archivo).Split(' ')[0].Trim() : null;
    }

    int vueltas;
    async Task Consultar()
    {
        MarcarSesiones();
        if (ocupado > 0 || consultando) return;
        consultando = true;
        try
        {
            var todos = await adb.Equipos();
            if (ocupado > 0) return;
            if (!todos.Where(e => e.Listo).SequenceEqual(equipos.Items.Cast<Equipo>())) { await ActualizarLista(todos); return; }
            if (SerieElegida is not { } serie) { if (++vueltas % 4 == 0) _ = Reconectar(); return; }
            await LeerAvisos(serie);
            if (vueltas % 3 == 0) await (preparandoWifi = PrepararWifi(serie));
            if (++vueltas % 8 == 0)
            {
                var info = await adb.Info(serie);
                if (serie == SerieElegida) MostrarInfo(serie, info);
            }
        }
        catch (Exception) { /* De fondo: si el celular se desconectó, la próxima vuelta actualiza la lista */ }
        finally { consultando = false; }
    }

    // Activarlo corta el cable unos segundos: solo si no hay nada abierto, y las acciones esperan a que termine
    async Task PrepararWifi(string serie)
    {
        if (!opciones.WifiAutomatico || sinReconexion || conWifiListo.Contains(serie) || new Equipo(serie, "").PorWifi || !cargaApps.IsCompleted || !cargaIconos.IsCompleted) return;
        try
        {
            var sinUso = ocupado == 0 && !sonando && ventanaTraer == null && scrcpy.Procesos("").Count == 0;
            if (await adb.PrepararWifi(serie, sinUso) is not { } lista) return;
            if (!new Equipo(lista, "").Vinculado) wifiPreparado = lista;
            Anotar("Wi-Fi listo: podés desenchufar el cable.");
        }
        catch (Exception ex) { Anotar(ex.Message); }
        conWifiListo.Add(serie);
        await ActualizarLista(await adb.Equipos());
    }

    void MarcarSesiones()
    {
        foreach (var (b, tipo) in new[] { (pantalla, "pantalla"), (camara, "camara"), (grabar, "grabacion") })
            Tema.SetEnUso(b, scrcpy.ActivaTipo(tipo));
        CuidarPantalla();
        Animar();
        if (camaraVirtual != null && !cambiandoCamara && !scrcpy.ActivaTipo("camara")) { camaraVirtual.Dispose(); camaraVirtual = null; }
    }

    // --- Apps ---

    Task CargarApps(string serie)
    {
        if (cargaApps.IsCompleted) cargaApps = LeerApps(serie);
        return cargaApps;
    }

    async Task LeerApps(string serie)
    {
        if (todasLasApps.Count == 0) appsVacio.Text = "Leyendo tus apps...";
        try
        {
            var uso = LeerUso();   // a la vez que la lista, para no demorarla
            todasLasApps = await scrcpy.Apps(runner, serie);
            await uso;
            appsVacio.Text = "No hay apps con ese nombre.";
            LeerIconos();
            cargaIconos = TraerIconos(serie);
            Filtrar();
            Movimiento.EntrarFilas(apps, _ => true);
            ultimosAvisos = [];   // para que los avisos tomen los nombres recién leídos
        }
        catch (Exception ex)
        {
            idApps = null;
            appsVacio.Text = "No se pudieron leer las apps.";
            Anotar(ex.Message);
        }

        async Task LeerUso()
        {
            try { usoCelular = Preferidas.LeerUso((await runner.Ejecutar(RutaAdb, ["-s", serie, "shell", Preferidas.ConsultaUso], TimeSpan.FromSeconds(6))).Salida); }
            catch (Exception) { /* Sin ese dato, se ordenan por lo que se abre desde acá */ }
        }
    }

    void LeerIconos()
    {
        foreach (var a in todasLasApps)
        {
            var archivo = Path.Combine(CarpetaIconos, a.Paquete + ".png");
            if (iconos.ContainsKey(a.Paquete) || !File.Exists(archivo)) continue;
            try
            {
                var imagen = new BitmapImage();
                imagen.BeginInit();
                imagen.CacheOption = BitmapCacheOption.OnLoad;
                imagen.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                imagen.UriSource = new(archivo);
                imagen.EndInit();
                imagen.Freeze();
                iconos[a.Paquete] = imagen;
            }
            catch (Exception) { /* Dañado: queda la inicial */ }
        }
    }

    // Aparte de la lista, para no demorarla. Se guardan en la PC: las próximas veces ya están
    async Task TraerIconos(string serie)
    {
        var faltan = todasLasApps.Select(a => a.Paquete).Where(p => renovarIconos || !iconos.ContainsKey(p)).ToList();
        if (faltan.Count == 0) return;
        if (renovarIconos) iconos.Clear();
        renovarIconos = false;
        try { await new IconosCelular(runner, RutaAdb, Path.Combine(AppContext.BaseDirectory, "iconos.jar")).Traer(serie, faltan, CarpetaIconos); }
        catch (Exception) { /* No todos los celulares lo permiten: quedan las iniciales */ }
        if (cerrada) return;
        LeerIconos();
        Filtrar();
    }

    void Filtrar()
    {
        pista.Visibility = filtro.Text == "" ? Visibility.Visible : Visibility.Hidden;
        var texto = filtro.Text.Trim();
        var lista = preferidas.Ordenar(todasLasApps, usoCelular)
            .Where(a => a.App.Nombre.Contains(texto, StringComparison.CurrentCultureIgnoreCase))
            .Select(a => new FilaApp(a.App.Nombre, a.App.Paquete, Inicial(a.App.Nombre), ColorDe(a.App.Paquete), iconos.GetValueOrDefault(a.App.Paquete), preferidas.EsFija(a.App.Paquete), a.Grupo)).ToList();
        var vista = new ListCollectionView(lista);
        if (lista.Any(a => a.Grupo != Preferidas.Todas)) vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaApp.Grupo)));
        apps.ItemsSource = vista;
        appsVacio.Visibility = lista.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // --- Notificaciones ---

    async Task LeerAvisos(string serie)
    {
        var leidos = await adb.Notificaciones(serie);
        if (serie != SerieElegida || cerrada) return;
        MostrarAvisos(leidos);
        if (idCelular != null) Avisar(novedades.Nuevas(idCelular, leidos));
    }

    void Avisar(List<Notificacion> nuevas)
    {
        // Tras un corte pueden llegar muchas juntas: cinco carteles y un resumen
        const int Maximo = 5;
        foreach (var n in nuevas.TakeLast(Maximo)) carteles.Mostrar(NombreDe(n.Paquete), n.Titulo, n.Texto);
        if (nuevas.Count > Maximo) carteles.Mostrar("Bridge", "", $"Y {nuevas.Count - Maximo} notificaciones más.");
    }

    string NombreDe(string paquete) => todasLasApps.Find(a => a.Paquete == paquete)?.Nombre ?? paquete;

    public void TraerAlFrente()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    void MostrarAvisos(List<Notificacion>? leidos)
    {
        avisosVacio.Text = leidos == null ? "Conectá el celular para ver tus notificaciones." : "No tenés notificaciones pendientes.";
        leidos ??= [];
        avisosVacio.Visibility = leidos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        globo.Visibility = leidos.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        cantidad.Text = leidos.Count.ToString();
        if (leidos.Count > 0 && leidos.SequenceEqual(ultimosAvisos)) return;
        ultimosAvisos = leidos;
        avisos.ItemsSource = leidos.Select(n =>
        {
            var app = NombreDe(n.Paquete);
            var hora = n.Hora.Date == DateTime.Today ? n.Hora.ToString("HH:mm") : n.Hora.ToString("dd/MM");
            return new FilaAviso(app, n.Paquete, n.Titulo, n.Texto, hora, Inicial(app), ColorDe(n.Paquete));
        }).ToList();
        var antes = avisosMostrados;
        avisosMostrados = leidos;
        if (leidos.TrueForAll(antes.Contains)) return;
        Movimiento.EntrarFilas(avisos, i => i < leidos.Count && !antes.Contains(leidos[i]));
        if (antes.Count > 0) Movimiento.Latir(globo);
    }

    // --- Apariencia ---

    void Resaltar(bool si)
    {
        zona.SetResourceReference(Shape.StrokeProperty, si ? "Texto" : "Borde");
        Movimiento.Correr(zona, zonaViva = si);
        textoZona.Text = si ? "Soltá para enviar" : "Soltá archivos para enviarlos a Descargas";
    }

    static string Inicial(string nombre) => nombre[..1].ToUpper();
    static Brush ColorDe(string paquete) => Colores[paquete.Sum(c => c) % Colores.Length];
    static Brush Pincel(string color)
    {
        var p = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        p.Freeze();
        return p;
    }
}
