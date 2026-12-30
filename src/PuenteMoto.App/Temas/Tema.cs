using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace PuenteMoto.App.Temas;

/// <summary>
/// Un tema son dos archivos: el diccionario de colores y estilos, y la vista que ubica los controles.
/// Los controles son siempre los mismos: al cambiar de tema solo se mudan de lugar.
/// </summary>
static class Tema
{
    public static readonly string[] Nombres = ["Hebras", "Terminal", "Manifiesto"];
    public static string Valido(string? nombre) => Nombres.Contains(nombre) ? nombre! : Nombres[0];

    /// <summary>Cambia colores y estilos en todas las ventanas, también las que estén abiertas.</summary>
    public static void Aplicar(string nombre)
    {
        var temas = Application.Current.Resources.MergedDictionaries;
        var nuevo = new ResourceDictionary { Source = new($"/PuenteMoto;component/Temas/{Valido(nombre)}.xaml", UriKind.Relative) };
        if (temas.Count == 0) temas.Add(nuevo); else temas[0] = nuevo;
    }

    public static UserControl Vista(string nombre) => Valido(nombre) switch
    {
        "Terminal" => new VistaTerminal(),
        "Manifiesto" => new VistaManifiesto(),
        _ => new VistaHebras()
    };

    public static IEnumerable<Hueco> Huecos(DependencyObject raiz)
    {
        foreach (var hijo in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
        {
            if (hijo is Hueco h) yield return h;
            else foreach (var otro in Huecos(hijo)) yield return otro;
        }
    }

    public static IEnumerable<T> Buscar<T>(DependencyObject raiz) where T : DependencyObject =>
        LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>().SelectMany(h => (h is T t ? [t] : Enumerable.Empty<T>()).Concat(Buscar<T>(h)));

    // Marca un botón como elegido o en uso; cada tema decide cómo se ve
    public static readonly DependencyProperty EnUsoProperty = DependencyProperty.RegisterAttached("EnUso", typeof(bool), typeof(Tema),
        new PropertyMetadata(false, (d, _) =>
        {
            for (DependencyObject? p = d; p != null; p = VisualTreeHelper.GetParent(p)) if (p is Puente puente) puente.InvalidateVisual();
        }));
    public static bool GetEnUso(DependencyObject d) => (bool)d.GetValue(EnUsoProperty);
    public static void SetEnUso(DependencyObject d, bool valor) => d.SetValue(EnUsoProperty, valor);
}

/// <summary>Lugar de una vista donde va el control de la ventana principal que se llama así.</summary>
public class Hueco : Decorator
{
    public string De { get; set; } = "";
}
