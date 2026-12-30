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
string ConCable(List<string> a, string puerto, bool wifi) =>
    a.Contains("connect") ? "connected to 192.168.0.5:5555"
    : a.Contains("devices") ? "ABC\tdevice\n" + (wifi || falso.Todos.Any(t => t.StartsWith("connect")) ? "192.168.0.5:5555\tdevice\n" : "")
    : $"inet 192.168.0.5/24 brd\npuerto={puerto}\n";
async Task<(string? Serie, bool Corta)> Preparar(string puerto, bool sinUso, bool mismaRed = true, bool wifi = false)
{
    falso.Todos.Clear();
    falso.Respuesta = a => ConCable(a, puerto, wifi);
    var r = await adb.PrepararWifi("ABC", sinUso, (_, _) => mismaRed);
    return (r, falso.Todos.Contains("-s ABC tcpip 5555"));
}
Probar("con el cable deja listo el Wi-Fi", await Preparar("", true) == ("192.168.0.5:5555", true));
Probar("no corta el cable si hay algo abierto", await Preparar("", false) == (null, false));
Probar("si el Wi-Fi ya estaba activado solo conecta", await Preparar("5555", false) == ("192.168.0.5:5555", false));
Probar("no activa el Wi-Fi si la PC está en otra red", await Preparar("", true, mismaRed: false) == (null, false));
Probar("no repite si el Wi-Fi ya está conectado", await Preparar("5555", true, wifi: true) is ("192.168.0.5:5555", false) && !falso.Todos.Any(t => t.StartsWith("connect")));
var archivoPreferidas = Path.Combine(Path.GetTempPath(), "bridge-prueba-" + Guid.NewGuid() + ".json");
AppCelular[] cinco = [new("Agenda", "a.a"), new("Banco", "b.b"), new("Correo", "c.c"), new("Diario", "d.d"), new("Efectos", "e.e")];
string Orden(Preferidas p, Dictionary<string, TimeSpan> uso) => string.Join(" ", p.Ordenar(cinco, uso).Select(a => a.App.Paquete[..1] + a.Grupo[..1]));
var uso = Preferidas.LeerUso("package=c.c totalTimeUsed=\"05:20\"\npackage=d.d totalTimeUsed=\"1:00:01\"\npackage=c.c totalTimeUsed=\"04:00\"\npackage=e.e totalTimeUsed=\"00:00\"");
Probar("lee el uso del celular y se queda con el mayor", uso["c.c"] == new TimeSpan(0, 5, 20) && uso["d.d"] == new TimeSpan(1, 0, 1) && !uso.ContainsKey("e.e"));
var preferidas = new Preferidas(archivoPreferidas);
Probar("sin favoritas ni uso, la lista queda igual", Orden(preferidas, []) == "aT bT cT dT eT");
Probar("primero las más usadas del celular", Orden(preferidas, uso) == "dM cM aT bT eT");
preferidas.Sumar("b.b");
preferidas.Alternar("e.e");
Probar("las favoritas van antes y abrir desde acá pesa más", Orden(new(archivoPreferidas), uso) == "eF bM dM cM aT");
preferidas.Alternar("e.e");
Probar("una favorita se puede sacar", !new Preferidas(archivoPreferidas).EsFija("e.e"));
File.WriteAllText(archivoPreferidas, "roto");
Probar("un archivo de favoritas dañado no rompe nada", Orden(new(archivoPreferidas), []) == "aT bT cT dT eT");
File.Delete(archivoPreferidas);
var carpetaIconos = Directory.CreateTempSubdirectory("bridge-prueba-").FullName;
using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(carpetaIconos, "z.zip"), System.IO.Compression.ZipArchiveMode.Create))
    foreach (var nombre in new[] { "com.ejemplo.app.png", "otra/carpeta.png", "otro.exe" }) zip.CreateEntry(nombre);
IconosCelular.Extraer(Path.Combine(carpetaIconos, "z.zip"), carpetaIconos);
Probar("de los íconos solo acepta nombres de paquete", Directory.GetFileSystemEntries(carpetaIconos).Select(Path.GetFileName).Order().SequenceEqual(["com.ejemplo.app.png", "z.zip"]));
Directory.Delete(carpetaIconos, true);
var consultas = 0;
falso.Respuesta = a => a.Contains("devices") && ++consultas == 3 ? "" : Celular(a, "device");
await adb.DesactivarWifi("192.168.0.5:5555");
Probar("si el USB se corta tarde, espera a que vuelva", consultas == 8);

const string Tls = "adb-ABC-x1._adb-tls-connect._tcp";
Probar("distingue USB, Wi-Fi y vinculado", !new Equipo("ABC", "device").PorWifi && new Equipo("1.2.3.4:5555", "device").PorWifi && new Equipo(Tls, "device") is { PorWifi: true, Vinculado: true });
var servicios = AdbService.LeerServicios("List of discovered mdns services\r\nadb-ABC-x1\t_adb-tls-connect._tcp\t192.168.0.5:41000\r\nadb-ABC-x1\t_adb-tls-pairing._tcp.\t192.168.0.5:42000\r\n");
Probar("lee los celulares que se anuncian en la red", servicios.SequenceEqual([new("adb-ABC-x1", false, "192.168.0.5:41000"), new("adb-ABC-x1", true, "192.168.0.5:42000")]));

falso.Todos.Clear();
Probar("rechaza un código incompleto sin llamar a adb", await Lanza<InvalidOperationException>(() => adb.Vincular("192.168.0.5:42000", "12345")) && falso.Todos.Count == 0);
falso.Respuesta = _ => "Failed: Wrong password or connection was dropped.";
Probar("avisa si el código está mal", await Lanza<InvalidOperationException>(() => adb.Vincular("192.168.0.5:42000", "123456")));
falso.Respuesta = _ => "Successfully paired to 192.168.0.5:42000 [guid=adb-ABC-x1]\n";
var vinculado = await adb.Vincular("192.168.0.5:42000", "123 456");
Probar("vincula con el código", vinculado == new Vinculado("adb-ABC-x1", null) && falso.Todos[^1] == "pair 192.168.0.5:42000 123456");

string EnRed(List<string> a, string anuncio, Func<bool> conectado, string serie) =>
    a.Contains("mdns") ? anuncio : a.Contains("connect") ? "connected to x" : a.Contains("devices") && conectado() ? serie + "\tdevice\n" : "";
const string Anuncio = "adb-ABC-x1\t_adb-tls-connect._tcp\t192.168.0.5:41000\n";
bool Intento() => falso.Todos.Any(t => t.StartsWith("connect"));
falso.Todos.Clear();
falso.Respuesta = a => EnRed(a, Anuncio, () => true, Tls);
Probar("si adb ya lo conectó no duplica la conexión", (await adb.ConectarVinculado(vinculado))?.Direccion == "192.168.0.5:41000" && !Intento());
falso.Todos.Clear();
falso.Respuesta = a => EnRed(a, Anuncio, Intento, "192.168.0.5:41000");
Probar("usa el puerto actual y no el guardado", (await adb.ConectarVinculado(vinculado with { Direccion = "192.168.0.5:9" }))?.Direccion == "192.168.0.5:41000" && falso.Todos.Contains("connect 192.168.0.5:41000"));
falso.Todos.Clear();
falso.Respuesta = a => EnRed(a, "", () => false, "");
Probar("si no está en la red devuelve null", await adb.ConectarVinculado(vinculado) == null && !Intento());
falso.Todos.Clear();
await adb.DesactivarWifi(Tls);
Probar("desactivar un vinculado solo lo desconecta", falso.Todos.SequenceEqual(["disconnect " + Tls]));

var carpeta = Directory.CreateTempSubdirectory("puente").FullName;
var memoria = new Vinculados(Path.Combine(carpeta, "nueva", "vinculados.txt"));
var vacia = memoria.Leer().Count == 0;
memoria.Guardar(vinculado);
memoria.Guardar(new("adb-OTRO-y2", "192.168.0.9:1"));
memoria.Guardar(vinculado with { Direccion = "192.168.0.5:41000" });
Probar("recuerda los vinculados sin repetirlos", vacia && memoria.Leer().SequenceEqual([new("adb-OTRO-y2", "192.168.0.9:1"), new("adb-ABC-x1", "192.168.0.5:41000")]));
Directory.Delete(carpeta, true);

var apps = Lectores.Apps("[server] INFO: List of apps:\n * Reloj                          com.reloj\n - Agenda de Ñandú                com.agenda.app\n - Un nombre de aplicación larguísimo\n                                  com.largo\n");
Probar("lee y ordena las apps con su nombre", apps.SequenceEqual([new("Agenda de Ñandú", "com.agenda.app"), new("Reloj", "com.reloj"), new("Un nombre de aplicación larguísimo", "com.largo")]));

string Aviso(string clave, string marcas, long hora, string extras) =>
    $"    NotificationRecord(0x0a1b: pkg=com.{clave} user=UserHandle{{0}} id=1)\n      flags=0x{marcas}\n      key=0|{clave}\n            extras={{\n{extras}            }}\n      mUpdateTimeMs={hora}\n";
string Extra(string nombre, string valor) => $"                android.{nombre}=String ({valor})\n";
var avisos = Lectores.Notificaciones("Current state:\n  Notification List:\n"
    + Aviso("viejo", "10", 1000, Extra("title", "Ana (mamá)") + Extra("text", "Hola\n  segunda línea :)"))
    + Aviso("nuevo", "0", 2000, "                android.title=SpannableString (Banco)\n                android.text=null\n")
    + Aviso("musica", "2", 3000, Extra("title", "Permanente"))
    + Aviso("grupo", "200", 3000, Extra("title", "Resumen"))
    + Aviso("vacio", "0", 3000, "")
    + "  mUseAttentionLight=false\n" + Aviso("historial", "0", 4000, Extra("title", "Archivada")));
Probar("lee solo las notificaciones vigentes, la más nueva primero", avisos.Select(n => n.Paquete).SequenceEqual(["com.nuevo", "com.viejo"]));
Probar("conserva paréntesis y varias líneas", avisos[1].Titulo == "Ana (mamá)" && avisos[1].Texto == "Hola\n  segunda línea :)" && avisos[0].Texto == "");
var novedades = new Novedades();
Notificacion Nota(string clave, string texto, int segundo) => new(clave, "com.a", "Ana", texto, DateTimeOffset.UnixEpoch.AddSeconds(segundo));
Probar("al conectar no avisa las que ya estaban", novedades.Nuevas("A", [Nota("1", "hola", 1)]).Count == 0);
Probar("no repite la misma aunque cambie la hora", novedades.Nuevas("A", [Nota("1", "hola", 5)]).Count == 0);
Probar("avisa las nuevas y los mensajes nuevos del mismo chat, en orden",
    novedades.Nuevas("A", [Nota("2", "otra", 9), Nota("1", "¿estás?", 7)]).Select(n => n.Texto).SequenceEqual(["¿estás?", "otra"]));
Probar("al cambiar de celular empieza de nuevo", novedades.Nuevas("B", [Nota("3", "x", 1)]).Count == 0);
Probar("sin notificaciones no falla", Lectores.Notificaciones("").Count == 0);
Probar("lee modelo y batería", Lectores.Info("edge 20\r\nABC\r\n  AC powered: false\r\n  USB powered: true\r\n  level: 22\r\n") == new InfoCelular("edge 20", "ABC", 22, true));

await adb.Enviar("ABC", "mi foto; rm.jpg");
Probar("la ruta viaja como un solo argumento", falso.Ultimo.Contains("mi foto; rm.jpg"));

var clave = new string('K', 700);
string Estado(string vence, string bloqueo, string k) => $"{vence}\n    CredentialType: {bloqueo}\nuser_keys={k} yo@pc\n";
Nivel[] Niveles(string salida, string? k, bool cable) => Emergencia.Evaluar(salida, k, cable).Select(q => q.Nivel).ToArray();
Probar("emergencia: todo listo", Niveles(Estado("0", "Pin", clave), clave, true).All(n => n == Nivel.Bien));
Probar("emergencia: detecta vencimiento y patrón", Niveles(Estado("null", "Pattern", clave), clave, true).SequenceEqual([Nivel.Bien, Nivel.Bien, Nivel.Falta, Nivel.Falta, Nivel.Bien]));
Probar("emergencia: no da por bueno lo que no pudo leer", Niveles("0\n", null, false).SequenceEqual([Nivel.Bien, Nivel.Dudoso, Nivel.Bien, Nivel.Dudoso, Nivel.Dudoso]));

var medios = ArchivosCelular.LeerMedios("Row: 0 _id=7, date_modified=100, _size=2048, _data=/storage/emulated/0/DCIM/a, b=1.jpg\r\nRow: 1 _id=8, date_modified=200, _size=NULL, _data=/storage/emulated/0/ñ.jpg\n", false);
Probar("lee fotos aunque el nombre tenga comas", medios.Select(m => (m.Id, m.Nombre, m.Tamano)).SequenceEqual([(7, "a, b=1.jpg", 2048), (8, "ñ.jpg", 0)]));
var contenido = ArchivosCelular.LeerCarpeta("regular file|10|100|/s/b|c.txt\nregular empty file|0|100|/s/a.txt\ndirectory|1|100|/s/zeta\n");
Probar("lee una carpeta, primero las subcarpetas", contenido.Select(a => a.Nombre).SequenceEqual(["zeta", "a.txt", "b|c.txt"]) && contenido[0].EsCarpeta);

var bajada = Directory.CreateTempSubdirectory("puente").FullName;
var archivos = new ArchivosCelular(falso, "adb", "ABC");
falso.Respuesta = a => { if (a.Contains("pull")) File.WriteAllText(a[^1], "x"); return ""; };
var uno = await archivos.Traer("/s/mi foto?.jpg", bajada);
var dos = await archivos.Traer("/s/mi foto?.jpg", bajada);
Probar("al traer no pisa archivos ni usa nombres inválidos", Path.GetFileName(uno) == "mi foto_.jpg" && Path.GetFileName(dos) == "mi foto_ (1).jpg");
falso.Respuesta = _ => "";
Probar("si no llegó el archivo avisa y no deja restos", await Lanza<InvalidOperationException>(() => archivos.Traer("/s/z.jpg", bajada)) && Directory.GetFiles(bajada).Length == 2);
await archivos.Carpeta("/s/Ana's; rm");
Probar("protege los nombres de carpeta con comillas", falso.Ultimo[^1].StartsWith(@"find '/s/Ana'\''s; rm' "));
Directory.Delete(bajada, true);

var preferencias = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "opciones.json");
var elegidas = new Opciones { CamaraTrasera = true, GiroCamara = 90, SonidoApps = true };
var porDefecto = Opciones.Leer(preferencias);
elegidas.Guardar(preferencias);
Probar("recuerda las opciones", porDefecto == new Opciones() && Opciones.Leer(preferencias) == elegidas);
Probar("arma la cámara elegida", elegidas.ArgumentosCamara() is var ac && ac.Contains("--camera-facing=back") && ac.Contains("--orientation=90") && new Opciones().ArgumentosCamara().Contains("--camera-facing=front"));
File.WriteAllText(preferencias, "{ roto");
var rota = Opciones.Leer(preferencias);
File.WriteAllText(preferencias, "{\"GiroCamara\":45}");
Probar("si el archivo de opciones está dañado usa las normales", rota == new Opciones() && Opciones.Leer(preferencias).GiroCamara == 0);
Directory.Delete(Path.GetDirectoryName(preferencias)!, true);

var timbre = new Timbre(falso, "adb", "ABC");
falso.Todos.Clear();
falso.Respuesta = a => a[^1].StartsWith("for ") ? "suena\n" : "";
Probar("hace sonar y confirma que se escucha", await timbre.Sonar() && falso.Todos[0].Contains("SET_TIMER") && falso.Todos[0].Count(c => c == '\'') == 2);
falso.Respuesta = _ => "";
Probar("avisa si no llegó a sonar", !await timbre.Sonar());

int[] Liso(int color) => Enumerable.Repeat(color, 4).ToArray();
byte[] Nv12(int color) { var n = new byte[6]; CuadroNv12.Convertir(Liso(color), n, 2, 2); return n; }
Probar("convierte los colores para la cámara", Nv12(0xFFFFFF).SequenceEqual(new byte[] { 235, 235, 235, 235, 128, 128 }) && Nv12(0).SequenceEqual(new byte[] { 16, 16, 16, 16, 128, 128 })
    && Nv12(0xFF0000) is [82, _, _, _, 90, 240]);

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
    sesion.Iniciar("app-com.a:A", "A");
    Probar("encuentra solo los procesos de apps abiertas", sesion.Procesos("app-").Values.SequenceEqual(["app-com.a:A"]));
    var primero = sesion.Procesos("app-").Keys.Single();
    var segundo = sesion.Reemplazar("app-com.a:A", "A");
    Probar("al reemplazar no cierra la anterior", sesion.Procesos("").ContainsKey(primero) && sesion.Procesos("app-").Keys.Single() == segundo);
    sesion.Deshacer("app-com.a:A");
    Probar("si no se pudo, vuelve la anterior", sesion.Procesos("app-").Keys.Single() == primero && !sesion.Procesos("").ContainsKey(segundo));
    segundo = sesion.Reemplazar("app-com.a:A", "A");
    sesion.DetenerAnterior("app-com.a:A");
    Probar("al terminar queda solo la nueva", sesion.Procesos("app-").Keys.Single() == segundo && !sesion.Procesos("").ContainsKey(primero));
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
