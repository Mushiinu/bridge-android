using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

public record Equipo(string Serie, string Estado)
{
    public bool Listo => Estado == "device";
    // Por Wi-Fi la serie es "ip:puerto" o, si se vinculó sin cable, "adb-XXXX._adb-tls-connect._tcp"
    public bool Vinculado => Serie.Contains("._adb-tls-connect");
    public bool PorWifi => Serie.Contains(':') || Vinculado;
    public override string ToString() => (Vinculado ? Serie[..Serie.IndexOf("._adb")] : Serie) + (PorWifi ? " (Wi-Fi)" : " (USB)");
}

/// <summary>Celular con depuración inalámbrica que se anuncia en la red.</summary>
public record ServicioWifi(string Nombre, bool ParaVincular, string Direccion);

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

    public static List<ServicioWifi> LeerServicios(string salida) =>
        Regex.Matches(salida, @"^(.+?)\s+_adb-tls-(connect|pairing)\._tcp\.?\s+(\S+:\d+)\s*$", RegexOptions.Multiline)
             .Select(m => new ServicioWifi(m.Groups[1].Value, m.Groups[2].Value == "pairing", m.Groups[3].Value)).ToList();

    public async Task<List<ServicioWifi>> Servicios() => LeerServicios(await Correr(Corto, "mdns", "services"));

    /// <summary>Vincula con el código de seis números que muestra el celular (Android 11 o posterior).</summary>
    public async Task<Vinculado> Vincular(string direccion, string codigo)
    {
        codigo = codigo.Replace(" ", "");
        if (!Regex.IsMatch(codigo, "^[0-9]{6}$")) throw new InvalidOperationException("El código tiene seis números.");
        var r = await runner.Ejecutar(adb, ["pair", direccion, codigo], Corto);
        var nombre = Regex.Match(r.Salida, @"Successfully paired to .*\[guid=(.+?)\]");
        if (!nombre.Success) throw new InvalidOperationException("No se pudo vincular. Revisá el código: cambia cada vez que abrís esa pantalla en el celular.");
        return new(nombre.Groups[1].Value, null);
    }

    /// <summary>
    /// Conecta un celular ya vinculado y lo devuelve con su dirección actual, o null si no se pudo.
    /// adb suele conectarlo solo: "gracia" es cuántas vueltas se lo espera antes de intentarlo a mano.
    /// </summary>
    public async Task<Vinculado?> ConectarVinculado(Vinculado v, int gracia = 0)
    {
        for (var vuelta = 0; ; vuelta++)
        {
            // El puerto cambia cada vez que se activa la depuración inalámbrica
            var direccion = (await Servicios()).Find(s => !s.ParaVincular && s.Nombre == v.Nombre)?.Direccion ?? v.Direccion;
            var actual = v with { Direccion = direccion };
            if ((await Equipos()).Any(e => e.Listo && (e.Serie.StartsWith(v.Nombre) || e.Serie == direccion))) return actual;
            if (vuelta >= gracia && direccion != null)
            {
                await Desconectar(direccion);
                var r = await runner.Ejecutar(adb, ["connect", direccion], Corto);
                if (r.Salida.Contains("connected to") && (await Esperar([direccion])).Count == 0) return actual;
            }
            if (vuelta == gracia) return null;
            await Task.Delay(pausa / 2);
        }
    }

    public async Task ConectarWifi(string serie)
    {
        if (new Equipo(serie, "").Vinculado) throw new InvalidOperationException("Ya estás conectado por Wi-Fi.");
        var destino = await DireccionWifi(serie) ?? throw new InvalidOperationException("El celular no está conectado a una red Wi-Fi.");
        // Si ya está conectado no se toca: cambiar de modo cortaría la conexión
        if ((await Equipos()).Any(e => e.Listo && e.Serie == destino)) return;
        await En(serie, "tcpip", "5555");
        await Task.Delay(pausa);
        for (var intento = 1; ; intento++)
        {
            // Una conexión anterior queda "offline" y adb connect respondería "already connected"
            await Desconectar(destino);
            // adb connect puede devolver éxito aunque falle: se revisa el texto y el estado real
            var respuesta = await Correr(Corto, "connect", destino);
            var aceptada = respuesta.Contains("connected to");
            if (aceptada && !(await Esperar([serie, destino])).Contains(destino)) return;
            if (intento == 2) throw new InvalidOperationException(aceptada ? $"No se pudo conectar por Wi-Fi con {destino}. Probá de nuevo." : respuesta.Trim());
        }
    }

    /// <summary>
    /// Con el cable puesto, deja lista también la conexión por Wi-Fi. Devuelve su serie, o null si ahora no se puede:
    /// el celular no está en la misma red que esta PC, o hay algo abierto y activarla cortaría el cable un momento.
    /// </summary>
    public async Task<string?> PrepararWifi(string serie, bool sinUso, Func<string, int, bool>? mismaRed = null)
    {
        var lista = await Equipos();
        if (lista.Find(e => e.Listo && e.Vinculado && e.Serie.StartsWith($"adb-{serie}-")) is { } vinculado) return vinculado.Serie;
        var red = await En(serie, "shell", "ip -f inet addr show wlan0; echo puerto=$(getprop service.adb.tcp.port)");
        var ip = Regex.Match(red, @"inet (\d+\.\d+\.\d+\.\d+)/(\d+)");
        if (!ip.Success || !(mismaRed ?? MismaRed)(ip.Groups[1].Value, int.Parse(ip.Groups[2].Value))) return null;
        var destino = ip.Groups[1].Value + ":5555";
        if (lista.Any(e => e.Listo && e.Serie == destino)) return destino;
        if (!Regex.IsMatch(red, @"puerto=5555\b"))
        {
            if (!sinUso) return null;
            await ConectarWifi(serie);
            return destino;
        }
        // Ya estaba activada: alcanza con conectar, y el cable no se corta
        await Desconectar(destino);
        var respuesta = await Correr(Corto, "connect", destino);
        if (respuesta.Contains("connected to") && (await Esperar([destino])).Count == 0) return destino;
        throw new InvalidOperationException($"No se pudo dejar listo el Wi-Fi con {destino}.");
    }

    static bool MismaRed(string ip, int prefijo)
    {
        static uint Numero(IPAddress d) => BinaryPrimitives.ReadUInt32BigEndian(d.GetAddressBytes());
        var mascara = prefijo == 0 ? 0 : uint.MaxValue << (32 - prefijo);
        return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Any(a => (Numero(a.Address) & mascara) == (Numero(IPAddress.Parse(ip)) & mascara));
    }

    public async Task DesactivarWifi(string serie)
    {
        if (new Equipo(serie, "").Vinculado) { await Desconectar(serie); return; }
        var destino = serie.Contains(':') ? serie : await DireccionWifi(serie);
        var porUsb = (await Equipos()).Where(e => e.Listo && !e.PorWifi).Select(e => e.Serie).ToList();
        await En(serie, "usb");
        if (destino != null) await Desconectar(destino);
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
    public Task Desconectar(string destino) => runner.Ejecutar(adb, ["disconnect", destino], Corto);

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

    public async Task<InfoCelular> Info(string serie) =>
        Lectores.Info(await En(serie, "shell", "getprop ro.product.model; getprop ro.serialno; dumpsys battery"));

    public async Task<List<Notificacion>> Notificaciones(string serie) =>
        Lectores.Notificaciones(await En(serie, "shell", "dumpsys", "notification", "--noredact"));

    public Task Enviar(string serie, string ruta) =>
        Correr(TimeSpan.FromHours(1), "-s", serie, "push", ruta, "/sdcard/Download/");
}
