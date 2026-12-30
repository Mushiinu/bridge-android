using PuenteMoto.Core;

// Con argumentos, este mismo programa hace de scrcpy
if (args.Length > 0) { Thread.Sleep(10000); return 0; }

int fallas = 0;
void Probar(string nombre, bool ok) { Console.WriteLine($"{(ok ? "OK   " : "FALLA")} {nombre}"); if (!ok) fallas++; }
async Task<bool> Lanza<T>(Func<Task> f) where T : Exception { try { await f(); return false; } catch (T) { return true; } }

var lista = AdbService.LeerEquipos("List of devices attached\r\nABC\tdevice\r\n1.2.3.4:5555\tunauthorized\r\n");
Probar("lee equipos y estados", lista.Count == 2 && lista[0].Listo && !lista[1].Listo);

var falso = new Falso();
var adb = new AdbService(falso, "adb", TimeSpan.FromMilliseconds(4));
falso.Respuesta = a => a.Contains("connect") ? "failed to connect" : "inet 192.168.0.5/24";
Probar("detecta adb connect fallido", await Lanza<InvalidOperationException>(() => adb.ConectarWifi("ABC")));
falso.Respuesta = _ => "";
Probar("avisa si no hay Wi-Fi", await Lanza<InvalidOperationException>(() => adb.ConectarWifi("ABC")));
string Celular(List<string> a, string wifi) =>
    a.Contains("connect") ? "already connected to 192.168.0.5:5555"
    : a.Contains("devices") ? $"ABC\tdevice\n192.168.0.5:5555\t{wifi}\n"
    : "inet 192.168.0.5/24";
falso.Respuesta = a => Celular(a, "offline");
Probar("avisa si el Wi-Fi queda offline", await Lanza<InvalidOperationException>(() => adb.ConectarWifi("ABC")));
falso.Respuesta = a => Celular(a, "device");
falso.Todos.Clear();
await adb.ConectarWifi("ABC");
Probar("si ya está conectado no corta la conexión", !falso.Todos.Contains("-s ABC tcpip 5555"));
falso.Respuesta = a => Celular(a, falso.Todos.Count(t => t.StartsWith("connect")) == 2 ? "device" : "offline");
falso.Todos.Clear();
await adb.ConectarWifi("ABC");
Probar("reintenta una vez si queda offline", falso.Todos.Count(t => t.StartsWith("connect")) == 2);
Probar("olvida la conexión vieja antes de conectar", falso.Todos.IndexOf("disconnect 192.168.0.5:5555") is >= 0 and var viejo && viejo < falso.Todos.IndexOf("connect 192.168.0.5:5555"));
foreach (var serie in new[] { "ABC", "192.168.0.5:5555" })
{
    falso.Todos.Clear();
    await adb.DesactivarWifi(serie);
    Probar($"desactivar desde {serie} no deja el equipo fantasma", falso.Todos.Contains($"-s {serie} usb") && falso.Todos.Contains("disconnect 192.168.0.5:5555"));
}
var consultas = 0;
falso.Respuesta = a => a.Contains("devices") && ++consultas == 3 ? "" : Celular(a, "device");
await adb.DesactivarWifi("192.168.0.5:5555");
Probar("si el USB se corta tarde, espera a que vuelva", consultas == 8);
falso.Respuesta = _ => "package:b.app\r\npackage:a.app\r\n";
Probar("ordena las apps", (await adb.Apps("ABC")).SequenceEqual(["a.app", "b.app"]));
await adb.Enviar("ABC", "mi foto; rm.jpg");
Probar("la ruta viaja como un solo argumento", falso.Ultimo.Contains("mi foto; rm.jpg"));

var real = new ProcessRunner();
var r = await real.Ejecutar("dotnet", ["--version"], TimeSpan.FromSeconds(30));
Probar("ejecuta un proceso real", r.Codigo == 0 && r.Salida.StartsWith("10."));
var (lento, espera) = OperatingSystem.IsWindows() ? ("ping", new[] { "-n", "10", "127.0.0.1" }) : ("sleep", new[] { "10" });
Probar("corta por tiempo límite", await Lanza<TimeoutException>(() => real.Ejecutar(lento, espera, TimeSpan.FromMilliseconds(300))));

using (var sesion = new ScrcpyService(Environment.ProcessPath!, "adb"))
{
    sesion.Iniciar("pantalla:A", "A");
    Probar("impide sesiones duplicadas", await Lanza<InvalidOperationException>(() => { sesion.Iniciar("pantalla:A", "A"); return Task.CompletedTask; }));
    sesion.Iniciar("pantalla:B", "B");
    sesion.Iniciar("camara:A", "A");
    sesion.DetenerTipo("pantalla");
    Probar("detiene la pantalla de todos los equipos", !sesion.Activa("pantalla:A") && !sesion.Activa("pantalla:B"));
    Probar("no toca los otros tipos", sesion.Activa("camara:A"));
}
return fallas;

class Falso : IProcessRunner
{
    public Func<List<string>, string> Respuesta = _ => "";
    public List<string> Ultimo = [];
    public List<string> Todos = [];
    public Task<Resultado> Ejecutar(string exe, IEnumerable<string> args, TimeSpan limite, CancellationToken ct = default)
    {
        Ultimo = args.ToList();
        Todos.Add(string.Join(' ', Ultimo));
        return Task.FromResult(new Resultado(0, Respuesta(Ultimo), ""));
    }
}
