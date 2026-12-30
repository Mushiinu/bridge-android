using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace PuenteMoto.App.Temas;

/// <summary>Cuelga sus elementos de un puente de hebras tendido de lado a lado.</summary>
public class Puente : Panel
{
    static DependencyProperty Propiedad(string nombre, object valor, PropertyChangedCallback? alCambiar = null) =>
        DependencyProperty.Register(nombre, valor is double ? typeof(double) : typeof(SolidColorBrush), typeof(Puente), new FrameworkPropertyMetadata(valor, FrameworkPropertyMetadataOptions.AffectsRender, alCambiar));
    public static readonly DependencyProperty HebraProperty = Propiedad(nameof(Hebra), Brushes.White);
    public static readonly DependencyProperty RealceProperty = Propiedad(nameof(Realce), Brushes.Gold);
    // Cuánto del puente está tendido (de 0 a 1) y por dónde van las luces que lo cruzan (negativo: no hay)
    static readonly DependencyProperty TendidoProperty = Propiedad("Tendido", 1.0, (d, _) => ((Puente)d).Colgar());
    static readonly DependencyProperty FlujoProperty = Propiedad("Flujo", -1.0);
    public SolidColorBrush Hebra { get => (SolidColorBrush)GetValue(HebraProperty); set => SetValue(HebraProperty, value); }
    public SolidColorBrush Realce { get => (SolidColorBrush)GetValue(RealceProperty); set => SetValue(RealceProperty, value); }
    double Tendido => (double)GetValue(TendidoProperty);

    static readonly double[] Largos = [52, 30, 64, 40, 56, 56, 40, 64, 30, 52];
    const double Arriba = 8, Orilla = .39, Separacion = .078;   // en proporción al ancho
    const double TramoHebras = .6, TramoCaida = .35;            // partes del tendido

    double altoHijo;
    bool fluyendo;

    public void Tender() => BeginAnimation(TendidoProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1300)) { FillBehavior = FillBehavior.Stop });

    /// <summary>Luces que van y vienen entre el celular y la PC.</summary>
    public void Fluir(bool si)
    {
        if (fluyendo == si) return;
        fluyendo = si;
        BeginAnimation(FlujoProperty, si ? Movimiento.Continua(new DoubleAnimation(0, 1, TimeSpan.FromSeconds(5))) : null);
    }

    (Point Cable, Point Punta) Lugar(int i, Size s)
    {
        var x = s.Width * (.5 + (i - (InternalChildren.Count - 1) / 2.0) * Separacion);
        var u = (x / s.Width - .5) / Orilla;
        var y = Arriba + Caida(s) * (1 - u * u);
        return (new(x, y), new(x, y + Largos[i % Largos.Length] * Escala(s)));
    }

    static double Escala(Size s) => Math.Clamp(s.Height / 300, .55, 1);
    double Caida(Size s) => Math.Max(20, s.Height - Arriba - altoHijo - 60 * Escala(s));

    // Cuánto bajó cada elemento: empieza a caer cuando las hebras llegan a él
    double Bajada(int i)
    {
        var llegada = .5 + (i - (InternalChildren.Count - 1) / 2.0) * Separacion / (2 * Orilla);
        var t = Math.Clamp((Tendido - TramoHebras * llegada) / TramoCaida, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }

    void Colgar()
    {
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var bajada = Bajada(i);
            InternalChildren[i].Opacity = bajada;
            InternalChildren[i].RenderTransform = bajada == 1 ? Transform.Identity : new TranslateTransform(0, -Largos[i % Largos.Length] * Escala(RenderSize) * (1 - bajada));
        }
    }

    protected override Size MeasureOverride(Size disponible)
    {
        altoHijo = 0;
        foreach (UIElement hijo in InternalChildren)
        {
            hijo.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            altoHijo = Math.Max(altoHijo, hijo.DesiredSize.Height);
        }
        return new(0, 0);
    }

    protected override Size ArrangeOverride(Size s)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var d = InternalChildren[i].DesiredSize;
            var (_, punta) = Lugar(i, s);
            InternalChildren[i].Arrange(new(punta.X - d.Width / 2, punta.Y, d.Width, d.Height));
        }
        InvalidateVisual();
        return s;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var s = RenderSize;
        if (s.Width < 10) return;
        Point a = new(s.Width * (.5 - Orilla), Arriba), b = new(s.Width * (.5 + Orilla), Arriba);
        var tramo = Math.Min(1, Tendido / TramoHebras);

        // Punto de una hebra, con u de 0 (celular) a 1 (PC)
        Point En(double u, double corrimiento = 0) => new(a.X + (b.X - a.X) * u, Arriba + 4 * u * (1 - u) * Caida(s) * (1 + corrimiento));

        foreach (var (corrimiento, grosor, opacidad, color) in new[] { (0.0, 1.8, .95, Hebra), (.13, .9, .55, Realce), (-.12, .9, .4, Hebra), (.25, .8, .3, Hebra), (-.22, .8, .25, Realce) })
        {
            var curva = new StreamGeometry();
            using (var g = curva.Open())
            {
                g.BeginFigure(a, false, false);
                g.QuadraticBezierTo(new(a.X + (b.X - a.X) / 2 * tramo, Arriba + 2 * Caida(s) * (1 + corrimiento) * tramo), En(tramo, corrimiento), true, false);
            }
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(color.Color) { Opacity = opacidad }, grosor), curva);
        }
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var bajada = Bajada(i);
            if (bajada == 0) continue;
            var (cable, punta) = Lugar(i, s);
            var enUso = InternalChildren[i] is Decorator { Child: { } control } && Tema.GetEnUso(control);
            dc.DrawLine(new Pen(enUso ? Realce : new SolidColorBrush(Hebra.Color) { Opacity = .65 }, enUso ? 1.6 : 1), cable, new(punta.X, cable.Y + (punta.Y - cable.Y) * bajada));
        }
        if ((double)GetValue(FlujoProperty) is >= 0 and var flujo && tramo == 1)
            for (var k = 0; k < 6; k++)
            {
                // Tres van hacia la PC y tres vuelven, por hebras distintas
                var u = (flujo + k / 6.0) % 1;
                var ida = k % 2 == 0;
                var p = En(ida ? u : 1 - u, ida ? 0 : .13);
                var brillo = Math.Min(1, Math.Sin(u * Math.PI) * 2);
                dc.DrawEllipse(new SolidColorBrush(Realce.Color) { Opacity = .22 * brillo }, null, p, 8, 8);
                dc.DrawEllipse(new SolidColorBrush(Realce.Color) { Opacity = brillo }, null, p, 2.8, 2.8);
            }
        dc.DrawEllipse(Hebra, null, a, 5, 5);
        if (tramo == 1) dc.DrawEllipse(Hebra, null, b, 5, 5);
    }
}

/// <summary>Hebras finas que caen desde el borde superior, en capas que se mecen a distinto ritmo.</summary>
public class Lluvia : FondoVivo
{
    public int Capa { get; set; }
    protected override (DependencyProperty, AnimationTimeline) Recorrido => (TranslateTransform.YProperty, Mecer(14 + Capa * 8, 4 + Capa * 1.7));

    protected override void OnRender(DrawingContext dc)
    {
        for (var i = Capa; i < RenderSize.Width / 25; i += 3)
        {
            var x = i * 137 % RenderSize.Width;
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xDF, 0xE8, 0xEC)) { Opacity = .05 + i % 4 * .03 }, 1), new(x, -40), new(x, 14 + i * 53 % 70));
        }
    }
}

/// <summary>Curvas de nivel, como las de un mapa.</summary>
public class Topografia : FondoVivo
{
    protected override (DependencyProperty, AnimationTimeline) Recorrido => (TranslateTransform.XProperty, Mecer(60, 20));

    protected override void OnRender(DrawingContext dc)
    {
        // Ya dibujado, moverlo no obliga a calcular las curvas de nuevo
        CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
        foreach (var (cx, cy, cantidad, k) in new[] { (.74, .15, 17, 0), (.28, .82, 13, 1), (.97, .85, 8, 2) })
            for (var j = 1; j <= cantidad; j++)
            {
                var curva = new StreamGeometry();
                using (var g = curva.Open())
                    for (var a = 0; a <= 72; a++)
                    {
                        var t = a / 72.0 * Math.Tau;
                        var r = j * 25 * (1 + .22 * Math.Sin(2 * t + k) + .13 * Math.Sin(3 * t + j * .12 + k * 2) + .05 * Math.Sin(5 * t));
                        var p = new Point(cx * RenderSize.Width + r * 1.35 * Math.Cos(t), cy * RenderSize.Height + r * .8 * Math.Sin(t));
                        if (a == 0) g.BeginFigure(p, false, true); else g.LineTo(p, true, true);
                    }
                curva.Freeze();
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(0x5F, 0xC4, 0xE4)) { Opacity = j % 4 == 0 ? .17 : .07 }, 1), curva);
            }
    }
}

/// <summary>Luz que cada tanto recorre el código de barras. En reposo queda afuera, recortada por su contenedor.</summary>
public class Lector : FondoVivo
{
    protected override (DependencyProperty, AnimationTimeline) Recorrido
    {
        get
        {
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(6) };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.Zero));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(1)));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(230, TimeSpan.FromSeconds(2.4)));
            return (TranslateTransform.XProperty, a);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0xF0, 0x8A, 0x24)), null, new(-22, 0, 18, RenderSize.Height));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xE0, 0x5A, 0x10)), null, new(-5, 0, 3, RenderSize.Height));
    }
}
