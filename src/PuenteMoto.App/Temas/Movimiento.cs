using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
namespace PuenteMoto.App.Temas;

/// <summary>
/// Todas las animaciones. Ninguna cambia lo que la app hace: al terminar, o si están desactivadas,
/// cada control queda con sus valores de siempre.
/// </summary>
static class Movimiento
{
    static bool elegido = true;

    /// <summary>Lo elegido en Opciones, salvo que Windows tenga desactivadas las animaciones.</summary>
    public static bool Activo { get => elegido && SystemParameters.ClientAreaAnimation; set => elegido = value; }

    static readonly IEasingFunction Suave = Congelar(new CubicEase { EasingMode = EasingMode.EaseOut });
    static T Congelar<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>Respuesta de los botones al mouse, en todas las ventanas.</summary>
    public static void Preparar()
    {
        void Al(RoutedEvent evento, Action<Button> accion) =>
            EventManager.RegisterClassHandler(typeof(Button), evento, evento == Mouse.MouseEnterEvent || evento == Mouse.MouseLeaveEvent
                ? new MouseEventHandler((b, _) => accion((Button)b))
                : new MouseButtonEventHandler((b, _) => accion((Button)b)));
        Al(Mouse.MouseEnterEvent, b => { if (Cuelga(b)) Escalar(b, 1.08, 160); });
        Al(Mouse.MouseLeaveEvent, b => Escalar(b, 1, 160));
        Al(UIElement.PreviewMouseLeftButtonDownEvent, b => Escalar(b, b.ActualWidth > 100 ? .98 : .94, 70));
        Al(UIElement.PreviewMouseLeftButtonUpEvent, b => Escalar(b, Cuelga(b) ? 1.08 : 1, 140));
    }

    static bool Cuelga(Button b) => b.Parent is Hueco { Parent: Puente };

    static void Escalar(Button b, double a, int ms)
    {
        if (b.RenderTransform is not ScaleTransform escala)
        {
            if (!Activo || a == 1) return;
            b.RenderTransformOrigin = new(.5, .5);
            b.RenderTransform = escala = new(1, 1);
        }
        var anim = new DoubleAnimation(Activo ? a : 1, TimeSpan.FromMilliseconds(Activo ? ms : 0)) { EasingFunction = Suave };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        escala.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    /// <summary>Aparece desde un costado hasta su lugar.</summary>
    public static void Entrar(UIElement e, double x, double y, int espera = 0, int ms = 320)
    {
        if (!Activo) return;
        DoubleAnimationUsingKeyFrames Hasta(double desde, double hasta)
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(desde, TimeSpan.Zero));
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(desde, TimeSpan.FromMilliseconds(espera)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(hasta, TimeSpan.FromMilliseconds(espera + ms), Suave));
            return a;
        }
        e.BeginAnimation(UIElement.OpacityProperty, Hasta(0, 1));
        var lugar = new TranslateTransform();
        e.RenderTransform = lugar;
        if (x != 0) lugar.BeginAnimation(TranslateTransform.XProperty, Hasta(x, 0));
        if (y != 0) lugar.BeginAnimation(TranslateTransform.YProperty, Hasta(y, 0));
    }

    /// <summary>Entrada de la ventana principal, propia de cada tema.</summary>
    public static void EntrarVista(UserControl vista)
    {
        if (!Activo) return;
        if (Tema.Buscar<Puente>(vista).FirstOrDefault() is { } puente)
        {
            puente.Tender();
            foreach (var h in Tema.Huecos(vista).Where(h => h.Parent != puente)) Entrar(h, 0, 0, 350, 500);
            return;
        }
        var acciones = Tema.Huecos(vista).Where(h => h.Parent is UniformGrid).ToList();
        for (var i = 0; i < acciones.Count; i++) Entrar(acciones[i], vista is VistaManifiesto ? -40 : 0, 0, i * 45, 280);
        foreach (var h in Tema.Huecos(vista).Except(acciones)) Entrar(h, 0, 8, 120, 380);
    }

    /// <summary>Entrada escalonada de las filas elegidas de una lista, si están a la vista.</summary>
    public static void EntrarFilas(ListBox lista, Func<int, bool> cuales)
    {
        if (!Activo || !lista.IsVisible) return;
        lista.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            for (int i = 0, orden = 0; i < lista.Items.Count && orden < 14; i++)
                if (cuales(i) && lista.ItemContainerGenerator.ContainerFromIndex(i) is UIElement fila) Entrar(fila, 22, 0, orden++ * 35, 260);
        });
    }

    public static void Llenar(ProgressBar barra, double valor)
    {
        if (barra.Value == valor) return;
        var desde = barra.Value;
        barra.Value = valor;
        if (Activo) barra.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(desde, valor, TimeSpan.FromMilliseconds(900)) { EasingFunction = Suave, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Un salto corto, para llamar la atención.</summary>
    public static void Latir(FrameworkElement e)
    {
        if (!Activo) return;
        var escala = new ScaleTransform(1, 1);
        e.RenderTransformOrigin = new(.5, .5);
        e.RenderTransform = escala;
        var a = new DoubleAnimation(1, 1.4, TimeSpan.FromMilliseconds(170)) { AutoReverse = true, RepeatBehavior = new(2), EasingFunction = Suave, FillBehavior = FillBehavior.Stop };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        escala.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    static readonly DependencyProperty PulsandoProperty = DependencyProperty.RegisterAttached("Pulsando", typeof(bool), typeof(Movimiento));

    /// <summary>Late despacio mientras dure algo, como una grabación.</summary>
    public static void Pulsar(UIElement e, bool si)
    {
        if ((bool)e.GetValue(PulsandoProperty) == si) return;
        e.SetValue(PulsandoProperty, si);
        e.BeginAnimation(UIElement.OpacityProperty, si ? Continua(new DoubleAnimation(1, .5, TimeSpan.FromMilliseconds(750)) { AutoReverse = true }) : null);
    }

    /// <summary>La zona para soltar archivos corre mientras se arrastra o se envía algo.</summary>
    public static void Correr(Rectangle zona, bool si)
    {
        zona.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        zona.ClearValue(Shape.FillProperty);
        if (!si || !Activo) return;
        zona.BeginAnimation(Shape.StrokeDashOffsetProperty, Continua(new DoubleAnimation(0, -72, TimeSpan.FromSeconds(3))));
        if (zona.Fill is not LinearGradientBrush franjas) return;
        var lugar = new TranslateTransform();
        var copia = franjas.Clone();
        copia.Transform = lugar;
        zona.Fill = copia;
        lugar.BeginAnimation(TranslateTransform.XProperty, Continua(new DoubleAnimation(0, 40, TimeSpan.FromSeconds(1))));   // 40: ancho de una franja completa
    }

    public static T Continua<T>(T a) where T : AnimationTimeline
    {
        a.RepeatBehavior = RepeatBehavior.Forever;
        Timeline.SetDesiredFrameRate(a, 30);
        return a;
    }
}

/// <summary>Fondo que se desplaza apenas. Se frena sin saltos y, detenido, no gasta nada.</summary>
public abstract class FondoVivo : FrameworkElement
{
    readonly TranslateTransform lugar = new();
    AnimationClock? reloj;
    protected FondoVivo() { RenderTransform = lugar; IsHitTestVisible = false; }
    protected abstract (DependencyProperty Eje, AnimationTimeline Vaiven) Recorrido { get; }

    protected static DoubleAnimation Mecer(double hasta, double segundos) =>
        new(0, hasta, TimeSpan.FromSeconds(segundos)) { AutoReverse = true, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };

    public void Mover(bool habilitado, bool ahora)
    {
        if (!habilitado)
        {
            if (reloj != null) lugar.ApplyAnimationClock(Recorrido.Eje, null);
            reloj = null;
        }
        else if (ahora && reloj == null)
        {
            var (eje, vaiven) = Recorrido;
            reloj = Movimiento.Continua(vaiven).CreateClock();
            lugar.ApplyAnimationClock(eje, reloj);
        }
        else if (ahora) reloj!.Controller?.Resume();
        else reloj?.Controller?.Pause();
    }
}
