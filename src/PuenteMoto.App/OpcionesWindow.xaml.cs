using System.Windows;
using System.Windows.Controls;
using PuenteMoto.App.Temas;
using PuenteMoto.Core;
namespace PuenteMoto.App;

/// <summary>Preferencias de la cámara, la pantalla y el sonido. Cada cambio se aplica en el momento.</summary>
public partial class OpcionesWindow : Window
{
    readonly Func<Opciones, Task> aplicar;
    Opciones opciones;

    public OpcionesWindow(Opciones opciones, Func<Opciones, Task> aplicar)
    {
        this.opciones = opciones;
        this.aplicar = aplicar;
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        Marcar();
        foreach (Button b in estilos.Children) b.Click += async (_, _) => await Cambiar(this.opciones with { Tema = (string)b.Tag });
        frontal.Click += async (_, _) => await Cambiar(this.opciones with { CamaraTrasera = false });
        trasera.Click += async (_, _) => await Cambiar(this.opciones with { CamaraTrasera = true });
        foreach (Button b in giros.Children) b.Click += async (_, _) => await Cambiar(this.opciones with { GiroCamara = Grados(b) });
        animar.Checked += async (_, _) => await Cambiar(this.opciones with { Animaciones = true });
        animar.Unchecked += async (_, _) => await Cambiar(this.opciones with { Animaciones = false });
        if (!SystemParameters.ClientAreaAnimation) notaAnimar.Text = "Windows las tiene desactivadas para todas las apps: Configuración, Accesibilidad, Efectos visuales.";
        wifi.Checked += async (_, _) => await Cambiar(this.opciones with { WifiAutomatico = true });
        wifi.Unchecked += async (_, _) => await Cambiar(this.opciones with { WifiAutomatico = false });
        apagar.Checked += async (_, _) => await Cambiar(this.opciones with { ApagarPantalla = true });
        apagar.Unchecked += async (_, _) => await Cambiar(this.opciones with { ApagarPantalla = false });
        sonido.Checked += async (_, _) => await Cambiar(this.opciones with { SonidoApps = true });
        sonido.Unchecked += async (_, _) => await Cambiar(this.opciones with { SonidoApps = false });
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        MainWindow.OscurecerTitulo(this);
    }

    static int Grados(Button b) => int.Parse((string)b.Tag);

    async Task Cambiar(Opciones nuevas)
    {
        if (nuevas == opciones) return;
        opciones = nuevas;
        Marcar();
        contenido.IsEnabled = false;   // si la cámara está abierta, se reabre: tarda unos segundos
        await aplicar(nuevas);
        contenido.IsEnabled = true;
    }

    void Marcar()
    {
        void Elegido(Button b, bool si) => Tema.SetEnUso(b, si);
        foreach (Button b in estilos.Children) Elegido(b, (string)b.Tag == Tema.Valido(opciones.Tema));
        Elegido(frontal, !opciones.CamaraTrasera);
        Elegido(trasera, opciones.CamaraTrasera);
        foreach (Button b in giros.Children) Elegido(b, Grados(b) == opciones.GiroCamara);
        animar.IsChecked = opciones.Animaciones;
        wifi.IsChecked = opciones.WifiAutomatico;
        apagar.IsChecked = opciones.ApagarPantalla;
        sonido.IsChecked = opciones.SonidoApps;
    }
}
