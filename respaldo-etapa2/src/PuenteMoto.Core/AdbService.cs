using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

public record Equipo(string Serie, string Estado)
{
    public bool Listo => Estado == "device";
    public override string ToString() => Serie + (Serie.Contains(':') ? " (Wi-Fi)" : " (USB)");
}

public class AdbService(IProcessRunner runner, string adb, TimeSpan? espera = null)
{
    static readonly TimeSpan Corto = TimeSpan.FromSeconds(20);
    readonly TimeSpan pausa = espera ?? TimeSpan.FromSeconds(2);

    async Task<string> Correr(TimeSpan limite, params string[] args)
    {
        var r = await runner.Ejecutar(adb, args, limite);
        if (r.Codigo != 0) throw new InvalidOperationException((r.Error + r.Salida).Trim());
        return r.Salida;
    }

    Task<string> En(string serie, params string[] args) => Correr(Corto, ["-s", serie, .. args]);

    public static List<Equipo> LeerEquipos(string salida) =>
        salida.Split('\n').Select(l => l.Trim().Split('\t'))
              .Where(p => p.Length == 2).Select(p => new Equipo(p[0], p[1])).ToList();

    public async Task<List<Equipo>> Equipos() => LeerEquipos(await Correr(Corto, "devices"));

    public async Task ConectarWifi(string serie)
    {
        var destino = await DireccionWifi(serie) ?? throw new InvalidOperationException("El celular no está conectado a una red Wi-Fi.");
        // Si ya está conectado no se toca: cambiar de modo cortaría la conexión
        if ((await Equipos()).Any(e => e.Listo && e.Serie == destino)) return;
        await En(serie, "tcpip", "5555");
        await Task.Delay(pausa);
        for (var intento = 1; ; intento++)
        {
            // Una conexión anterior queda "offline" y adb connect respondería "already connected"
            await Olvidar(destino);
            // adb connect puede devolver éxito aunque falle: se revisa el texto y el estado real
            var respuesta = await Correr(Corto, "connect", destino);
            var aceptada = respuesta.Contains("connected to");
            if (aceptada && !(await Esperar([serie, destino])).Contains(destino)) return;
            if (intento == 2) throw new InvalidOperationException(aceptada ? $"No se pudo conectar por Wi-Fi con {destino}. Probá de nuevo." : respuesta.Trim());
        }
    }

    public async Task DesactivarWifi(string serie)
    {
        var destino = serie.Contains(':') ? serie : await DireccionWifi(serie);
        var porUsb = (await Equipos()).Where(e => e.Listo && !e.Serie.Contains(':')).Select(e => e.Serie).ToList();
        await En(serie, "usb");
        if (destino != null) await Olvidar(destino);
        // El USB se corta un momento, a veces recién a los 2 o 3 segundos: se espera a que quede estable
        await Task.Delay(pausa);
        await Esperar(porUsb, seguidas: 5);
    }

    async Task<string?> DireccionWifi(string serie)
    {
        var red = await En(serie, "shell", "ip", "-f", "inet", "addr", "show", "wlan0");
        var ip = Regex.Match(red, @"inet (\d+\.\d+\.\d+\.\d+)");
        return ip.Success ? ip.Groups[1].Value + ":5555" : null;
    }

    // Sin revisar el código: adb devuelve error si no había conexión, y eso está bien
    Task Olvidar(string destino) => runner.Ejecutar(adb, ["disconnect", destino], Corto);

    // Espera a ver los equipos listos varias veces seguidas y devuelve los que no llegaron
    async Task<List<string>> Esperar(List<string> series, int seguidas = 1)
    {
        var bien = 0;
        for (var intento = 1; ; intento++)
        {
            var listos = (await Equipos()).Where(e => e.Listo).Select(e => e.Serie).ToList();
            var faltan = series.Except(listos).ToList();
            bien = faltan.Count == 0 ? bien + 1 : 0;
            if (bien == seguidas || intento == 15) return faltan;
            await Task.Delay(pausa / 4);
        }
    }

    public async Task<List<string>> Apps(string serie) =>
        (await En(serie, "shell", "pm", "list", "packages", "-3"))
            .Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("package:"))
            .Select(l => l[8..]).Order().ToList();

    public Task Enviar(string serie, string ruta) =>
        Correr(TimeSpan.FromHours(1), "-s", serie, "push", ruta, "/sdcard/Download/");
}
