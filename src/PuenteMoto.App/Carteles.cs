using System.Windows.Forms;
namespace PuenteMoto.App;

/// <summary>Ícono junto al reloj, con su menú, y los carteles de Windows que salen de él.</summary>
sealed class Carteles : IDisposable
{
    readonly NotifyIcon icono = new()
    {
        Icon = new(System.Windows.Application.GetResourceStream(new("PuenteMoto.ico", UriKind.Relative)).Stream, SystemInformation.SmallIconSize),
        Text = "Bridge",
        Visible = true
    };

    // Si llegan seguidos, Windows solo muestra el último: salen de a uno
    readonly Queue<(string Encabezado, string Texto)> pendientes = new();
    readonly System.Windows.Forms.Timer turno = new() { Interval = 7000 };

    public Carteles(Action alTocar, Action alSalir)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir Bridge", null, (_, _) => alTocar());
        var inicio = new ToolStripMenuItem("Iniciar con Windows", null, (_, _) => Inicio.Activo = !Inicio.Activo);
        menu.Items.Add(inicio);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => alSalir());
        menu.Opening += (_, _) => inicio.Checked = Inicio.Activo;
        icono.ContextMenuStrip = menu;
        turno.Tick += (_, _) => Siguiente();
        icono.BalloonTipClicked += (_, _) => alTocar();
        icono.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) alTocar(); };
    }

    public void Mostrar(string app, string titulo, string texto)
    {
        var encabezado = titulo == "" || texto == "" ? app : $"{app} · {titulo}";
        // Windows admite hasta 63 y 255 caracteres
        pendientes.Enqueue((Cortar(encabezado, 63), Cortar(texto == "" ? titulo : texto, 255)));
        if (!turno.Enabled) Siguiente();
    }

    void Siguiente()
    {
        turno.Enabled = pendientes.TryDequeue(out var c);
        if (turno.Enabled) icono.ShowBalloonTip(5000, c.Encabezado, c.Texto, ToolTipIcon.None);
    }

    static string Cortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..(largo - 1)] + "…";

    public void Dispose()
    {
        turno.Dispose();
        icono.ContextMenuStrip?.Dispose();
        icono.Dispose();
    }
}
