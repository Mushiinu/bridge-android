using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuenteMoto.App.Temas;
using PuenteMoto.Core;
namespace PuenteMoto.App;

record FilaMedio(Medio Medio, BitmapSource? Imagen)
{
    public string Nombre => Medio.Nombre;
    public string Detalle => $"{Medio.Nombre}\n{Medio.Fecha:dd/MM/yyyy HH:mm} · {TraerWindow.Peso(Medio.Tamano)}";
    public Visibility MarcaVideo => Medio.EsVideo ? Visibility.Visible : Visibility.Collapsed;
}

record FilaArchivo(Archivo Archivo)
{
    public string Nombre => Archivo.Nombre;
    public string Icono => Archivo.EsCarpeta ? "\uE8D5" : "\uE7C3";
    public string Detalle => Archivo.EsCarpeta ? "" : $"{TraerWindow.Peso(Archivo.Tamano)} · {Archivo.Fecha:dd/MM/yyyy}";
}

/// <summary>Muestra las fotos, los videos y las carpetas del celular, y copia lo elegido a la PC.</summary>
public partial class TraerWindow : Window
{
    const int PorTanda = 60;
    internal static readonly string Destino = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Bridge");

    readonly ArchivosCelular celular;
    readonly CancellationTokenSource cierre = new();
    // Las miniaturas son fotos personales: se borran al cerrar
    readonly string miniaturas = Path.Combine(Path.GetTempPath(), "PuenteMoto-" + Guid.NewGuid().ToString("N"));
    readonly ObservableCollection<FilaMedio> filas = [];
    List<Medio> medios = [];
    string carpeta = ArchivosCelular.Raiz;
    CancellationTokenSource? copia;
    Task enCurso = Task.CompletedTask;
    bool carpetasLeidas;

    public TraerWindow(ArchivosCelular celular)
    {
        this.celular = celular;
        InitializeComponent();
        fotos.ItemsSource = filas;
        verFotos.Click += (_, _) => Elegir(enCarpetas: false);
        verCarpetas.Click += async (_, _) => { Elegir(enCarpetas: true); if (!carpetasLeidas) await Abrir(carpeta); };
        verMas.Click += async (_, _) => { verMas.IsEnabled = false; await Seguro(MostrarMas); verMas.IsEnabled = true; };
        subir.Click += async (_, _) => await Abrir(carpeta[..carpeta.LastIndexOf('/')]);
        abrirCarpeta.Click += (_, _) => { Directory.CreateDirectory(Destino); Process.Start("explorer.exe", $"\"{Destino}\"").Dispose(); };
        fotos.SelectionChanged += (_, _) => Contar();
        archivos.SelectionChanged += async (_, e) =>
        {
            // Un toque sobre una carpeta la abre
            if (e.AddedItems.OfType<FilaArchivo>().FirstOrDefault(f => f.Archivo.EsCarpeta) is { } f) await Abrir(f.Archivo.Ruta);
            else Contar();
        };
        traer.Click += async (_, _) => await Traer();
        cancelar.Click += (_, _) => copia?.Cancel();
        Loaded += async (_, _) => await Seguro(LeerFotos);
        Closed += (_, _) => Terminar();
        Elegir(enCarpetas: false);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        MainWindow.OscurecerTitulo(this);
    }

    bool EnCarpetas => panelCarpetas.Visibility == Visibility.Visible;
    List<(string Ruta, long Tamano)> Elegidos => EnCarpetas
        ? archivos.SelectedItems.Cast<FilaArchivo>().Where(f => !f.Archivo.EsCarpeta).Select(f => (f.Archivo.Ruta, f.Archivo.Tamano)).ToList()
        : fotos.SelectedItems.Cast<FilaMedio>().Select(f => (f.Medio.Ruta, f.Medio.Tamano)).ToList();

    // Todo lo que habla con el celular corre fuera de la ventana, para poder esperarlo al cerrar
    Task<T> Aparte<T>(Func<Task<T>> f)
    {
        var tarea = Task.Run(f);
        enCurso = Task.WhenAll(enCurso.ContinueWith(_ => { }), tarea);
        return tarea;
    }

    async Task Seguro(Func<Task> accion)
    {
        try { await accion(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { estado.Text = ex.Message; }
    }

    void Elegir(bool enCarpetas)
    {
        panelCarpetas.Visibility = enCarpetas ? Visibility.Visible : Visibility.Collapsed;
        panelFotos.Visibility = enCarpetas ? Visibility.Collapsed : Visibility.Visible;
        Tema.SetEnUso(verFotos, !enCarpetas);
        Tema.SetEnUso(verCarpetas, enCarpetas);
        vacio.Visibility = Visibility.Collapsed;
        Contar();
    }

    void Contar()
    {
        if (copia != null) return;
        var elegidos = Elegidos;
        traer.IsEnabled = elegidos.Count > 0;
        estado.Text = elegidos.Count > 0 ? $"{elegidos.Count} {(elegidos.Count == 1 ? "elegido" : "elegidos")} · {Peso(elegidos.Sum(e => e.Tamano))}"
            : EnCarpetas ? "Tocá una carpeta para abrirla o un archivo para elegirlo."
            : medios.Count > 0 ? $"Mostrando {filas.Count} de {medios.Count}. Tocá las que quieras traer." : "";
    }

    async Task LeerFotos()
    {
        estado.Text = "Leyendo tus fotos y videos...";
        medios = await Aparte(() => celular.Medios(cierre.Token));
        if (medios.Count == 0 && !EnCarpetas) { vacio.Text = "No hay fotos ni videos."; vacio.Visibility = Visibility.Visible; }
        await MostrarMas();
    }

    async Task MostrarMas()
    {
        var tanda = medios.Skip(filas.Count).Take(PorTanda).ToList();
        var nuevas = await Aparte(async () =>
        {
            var rutas = await celular.Miniaturas(tanda, miniaturas, cierre.Token);
            return tanda.Select(m => new FilaMedio(m, rutas.TryGetValue(m.Id, out var r) ? Imagen(r) : null)).ToList();
        });
        foreach (var f in nuevas) filas.Add(f);
        verMas.Visibility = filas.Count < medios.Count ? Visibility.Visible : Visibility.Collapsed;
        Contar();
    }

    static BitmapImage? Imagen(string archivo)
    {
        try
        {
            var i = new BitmapImage();
            i.BeginInit();
            i.CacheOption = BitmapCacheOption.OnLoad;
            i.DecodePixelWidth = 252;
            i.UriSource = new(archivo);
            i.EndInit();
            i.Freeze();
            return i;
        }
        catch (Exception) { return null; }   // miniatura dañada: queda el ícono
    }

    Task Abrir(string nueva) => Seguro(async () =>
    {
        archivos.IsEnabled = subir.IsEnabled = false;
        try
        {
            var contenido = await Aparte(() => celular.Carpeta(nueva, cierre.Token));
            carpeta = nueva;
            carpetasLeidas = true;
            archivos.ItemsSource = contenido.Select(a => new FilaArchivo(a)).ToList();
            ruta.Text = "Celular" + carpeta[ArchivosCelular.Raiz.Length..].Replace("/", " › ");
            vacio.Text = "Esta carpeta está vacía.";
            vacio.Visibility = contenido.Count == 0 && EnCarpetas ? Visibility.Visible : Visibility.Collapsed;
            Contar();
        }
        finally
        {
            archivos.IsEnabled = true;
            subir.IsEnabled = carpeta != ArchivosCelular.Raiz;
        }
    });

    async Task Traer()
    {
        var elegidos = Elegidos;
        if (elegidos.Count == 0 || copia != null) return;
        copia = CancellationTokenSource.CreateLinkedTokenSource(cierre.Token);
        var corte = copia.Token;
        traer.IsEnabled = false;
        cancelar.Visibility = Visibility.Visible;
        var listos = 0;
        var errores = new List<string>();
        try
        {
            foreach (var (origen, tamano) in elegidos)
            {
                var nombre = origen[(origen.LastIndexOf('/') + 1)..];
                estado.Text = $"Trayendo {listos + errores.Count + 1} de {elegidos.Count}: {nombre} ({Peso(tamano)})";
                try { await Aparte(() => celular.Traer(origen, Destino, corte)); listos++; }
                catch (Exception ex) when (ex is not OperationCanceledException) { errores.Add($"{nombre}: {ex.Message}"); }
            }
        }
        catch (OperationCanceledException) { }
        var cancelada = corte.IsCancellationRequested;
        copia.Dispose();
        copia = null;
        cancelar.Visibility = Visibility.Collapsed;
        if (cierre.IsCancellationRequested) return;
        if (!cancelada && errores.Count == 0) { fotos.UnselectAll(); archivos.UnselectAll(); }
        traer.IsEnabled = Elegidos.Count > 0;
        estado.Text = (cancelada ? $"Cancelado. Se copiaron {listos}." : $"Listo: {listos} en Descargas\\Bridge.")
            + (errores.Count > 0 ? $" Fallaron {errores.Count}. {errores[0]}" : "");
    }

    void Terminar()
    {
        cierre.Cancel();
        try { enCurso.Wait(4000); } catch (AggregateException) { }
        try { Directory.Delete(miniaturas, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    internal static string Peso(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1 << 20 ? $"{bytes / (double)(1 << 20):0.0} MB" : $"{Math.Max(1, bytes >> 10)} KB";
}
