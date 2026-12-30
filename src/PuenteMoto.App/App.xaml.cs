using System.Windows;
namespace PuenteMoto.App;

public partial class App : Application
{
    // Una sola copia por usuario: si se abre otra, muestra la que ya está
    EventWaitHandle? llamado;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var enSegundoPlano = e.Args.Contains(Inicio.SegundoPlano);
        llamado = new(false, EventResetMode.AutoReset, "PuenteMoto.Mostrar", out var primera);
        if (!primera)
        {
            if (!enSegundoPlano) llamado.Set();
            Shutdown();
            return;
        }

        var ventana = new MainWindow();
        MainWindow = ventana;
        SessionEnding += (_, _) => ventana.PermitirCierre();
        ThreadPool.RegisterWaitForSingleObject(llamado, (_, _) => Dispatcher.BeginInvoke(ventana.TraerAlFrente), null, Timeout.Infinite, executeOnlyOnce: false);
        if (!enSegundoPlano) ventana.Show();
        ventana.Arrancar();
    }
}
