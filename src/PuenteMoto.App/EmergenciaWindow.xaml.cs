using System.Windows;
using System.Windows.Media;
using PuenteMoto.Core;
namespace PuenteMoto.App;

record FilaRequisito(string Nombre, string Detalle, string Icono, Brush Color);

/// <summary>Muestra, punto por punto, si el celular está listo para usarse con la pantalla rota.</summary>
public partial class EmergenciaWindow : Window
{
    public EmergenciaWindow(List<Requisito> requisitos, Func<Task<List<Requisito>?>> revisarDeNuevo)
    {
        InitializeComponent();
        Mostrar(requisitos);
        revisar.Click += async (_, _) =>
        {
            revisar.IsEnabled = false;
            if (await revisarDeNuevo() is { } nuevos) Mostrar(nuevos);
            else titulo.Text = "No pude revisarlo: fijate si el celular sigue conectado";
            revisar.IsEnabled = true;
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        MainWindow.OscurecerTitulo(this);
    }

    void Mostrar(List<Requisito> requisitos)
    {
        titulo.Text = Resumen(requisitos);
        lista.ItemsSource = requisitos.Select(r => new FilaRequisito(r.Nombre, r.Detalle,
            r.Nivel switch { Nivel.Bien => "\uE73E", Nivel.Dudoso => "\uE946", _ => "\uE7BA" }, (Brush)FindResource(ColorDe(r.Nivel)))).ToList();
    }

    internal static string Resumen(List<Requisito> requisitos)
    {
        var faltan = requisitos.Count(r => r.Nivel == Nivel.Falta);
        var dudosos = requisitos.Count(r => r.Nivel == Nivel.Dudoso);
        return faltan > 0 ? $"Emergencia: {(faltan == 1 ? "falta" : "faltan")} {faltan}"
            : dudosos > 0 ? $"Emergencia: {dudosos} por confirmar"
            : "Listo para emergencias";
    }

    internal static string ColorDe(Nivel nivel) => nivel switch
    {
        Nivel.Bien => "Bien",
        Nivel.Dudoso => "Aviso",
        _ => "Mal"
    };
}
