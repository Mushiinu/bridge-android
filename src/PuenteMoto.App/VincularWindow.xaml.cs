using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PuenteMoto.Core;
namespace PuenteMoto.App;

/// <summary>Vincula un celular con código. Si la red no permite encontrarlo solo, se escribe la dirección.</summary>
public partial class VincularWindow : Window
{
    readonly AdbService adb;
    readonly DispatcherTimer reloj = new() { Interval = TimeSpan.FromSeconds(1.5) };
    string? encontrada;        // dirección para vincular que anuncia el celular
    Vinculado? vinculado;      // ya aceptó el código, pero falta conectarlo
    bool ocupado, buscando;

    public Vinculado? Conectado { get; private set; }

    public VincularWindow(AdbService adb)
    {
        this.adb = adb;
        InitializeComponent();
        aceptar.Click += async (_, _) => await Aceptar();
        aMano.Click += (_, _) => { MostrarDireccion(); direccion.Focus(); };
        reloj.Tick += async (_, _) => await Detectar();
        Loaded += async (_, _) => { codigo.Focus(); reloj.Start(); await Detectar(); };
        Closed += (_, _) => reloj.Stop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        MainWindow.OscurecerTitulo(this);
    }

    async Task Detectar()
    {
        if (ocupado || buscando || vinculado != null) return;
        buscando = true;
        try { encontrada = (await adb.Servicios()).Find(s => s.ParaVincular)?.Direccion; }
        catch (Exception) { encontrada = null; }
        finally { buscando = false; }
        if (ocupado || vinculado != null) return;
        Estado(encontrada == null ? "Buscando el celular en la red..." : $"Celular encontrado ({encontrada})", encontrada != null);
    }

    async Task Aceptar()
    {
        if (ocupado) return;
        ocupado = true;
        aceptar.IsEnabled = false;
        mensaje.Visibility = Visibility.Collapsed;
        try
        {
            var escrita = direccion.Text.Trim();
            if (escrita != "" && !Regex.IsMatch(escrita, @"^\d{1,3}(\.\d{1,3}){3}:\d{1,5}$"))
                throw new InvalidOperationException("Escribí la dirección como aparece en el celular, por ejemplo 192.168.0.5:41234.");
            if (vinculado == null)
            {
                var destino = escrita != "" ? escrita : encontrada
                    ?? throw new InvalidOperationException("Todavía no encuentro el celular. Dejá abierta la pantalla del código o escribí la dirección a mano.");
                Estado("Vinculando...", true);
                vinculado = await adb.Vincular(destino, codigo.Text);
                escrita = "";
            }
            Estado("Vinculado. Conectando...", true);
            Conectado = await adb.ConectarVinculado(escrita == "" ? vinculado : vinculado with { Direccion = escrita }, gracia: escrita == "" ? 6 : 0);
            if (Conectado != null) { DialogResult = true; return; }
            PedirDireccionDeConexion();
        }
        catch (Exception ex) { Error(ex.Message); }
        finally
        {
            ocupado = false;
            aceptar.IsEnabled = true;
        }
    }

    // La dirección para conectarse no es la misma que se usa para vincular
    void PedirDireccionDeConexion()
    {
        panelCodigo.Visibility = Visibility.Collapsed;
        tituloDireccion.Text = "Dirección IP y puerto de la pantalla principal de Depuración inalámbrica (no la del código)";
        direccion.Text = "";
        MostrarDireccion();
        direccion.Focus();
        aceptar.Content = "Conectar";
        Estado("El celular aceptó el código", true);
        Error("Quedó vinculado, pero no pude conectarme. Escribí la dirección para terminar.");
    }

    void MostrarDireccion()
    {
        panelDireccion.Visibility = Visibility.Visible;
        aMano.Visibility = Visibility.Hidden;
    }

    void Estado(string texto, bool bien)
    {
        deteccion.Text = texto;
        punto.Fill = (Brush)FindResource(bien ? "Bien" : "Suave");
    }

    void Error(string texto)
    {
        mensaje.Text = texto;
        mensaje.Visibility = Visibility.Visible;
    }
}
