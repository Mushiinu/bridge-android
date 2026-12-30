using System.Diagnostics;
namespace PuenteMoto.Core;

public class ScrcpyService(string scrcpy, string adb) : IDisposable
{
    readonly Dictionary<string, Process> sesiones = new();
    // Al cerrarse, scrcpy borra su archivo temporal del celular: si otra sesión empieza en ese momento, falla
    static readonly TimeSpan Limpieza = TimeSpan.FromSeconds(2.5);
    DateTime ultimoCierre;
    public Task EsperarLimpieza() => ultimoCierre + Limpieza - DateTime.UtcNow is { Ticks: > 0 } falta ? Task.Delay(falta) : Task.CompletedTask;

    public const string Grabacion = "grabacion:";
    public event Action<string>? Mensaje;

    public bool Activa(string clave) => sesiones.TryGetValue(clave, out var p) && !p.HasExited;

    public void Iniciar(string clave, string serie, params string[] args)
    {
        if (Activa(clave)) throw new InvalidOperationException("Esa sesión ya está abierta.");
        var info = ProcessRunner.Info(scrcpy, ["-s", serie, .. args]);
        info.Environment["ADB"] = adb;
        var p = new Process { StartInfo = info };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) Mensaje?.Invoke(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) Mensaje?.Invoke(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        sesiones[clave] = p;
    }

    public void Detener(string clave)
    {
        if (!sesiones.Remove(clave, out var p)) return;
        try
        {
            // Si se corta de golpe, el video queda incompleto y no se puede abrir
            if (clave.StartsWith(Grabacion) && p.CloseMainWindow()) p.WaitForExit(4000);
            p.Kill(true);
        }
        catch (InvalidOperationException) { }
        p.Dispose();
        ultimoCierre = DateTime.UtcNow;
    }

    public bool ActivaTipo(string tipo) => sesiones.Keys.Any(c => c.StartsWith(tipo + ":") && Activa(c));

    /// <summary>Procesos abiertos cuya clave empieza así, con su clave.</summary>
    public Dictionary<int, string> Procesos(string inicio) =>
        sesiones.Where(s => s.Key.StartsWith(inicio) && !s.Value.HasExited).ToDictionary(s => s.Value.Id, s => s.Key);

    /// <summary>Abre otra sesión con la misma clave sin cerrar la anterior. Después va DetenerAnterior o Deshacer.</summary>
    public int Reemplazar(string clave, string serie, params string[] args)
    {
        DetenerAnterior(clave);
        if (sesiones.Remove(clave, out var p)) sesiones[Anterior(clave)] = p;
        try { Iniciar(clave, serie, args); }
        catch { Deshacer(clave); throw; }
        return sesiones[clave].Id;
    }

    public void DetenerAnterior(string clave) => Detener(Anterior(clave));

    public void Deshacer(string clave)
    {
        Detener(clave);
        if (sesiones.Remove(Anterior(clave), out var p)) sesiones[clave] = p;
    }

    static string Anterior(string clave) => "anterior:" + clave;

    // scrcpy encuentra adb por la variable de entorno ADB, que hereda de la app
    public async Task<List<AppCelular>> Apps(IProcessRunner runner, string serie)
    {
        var r = await runner.Ejecutar(scrcpy, ["-s", serie, "--list-apps"], TimeSpan.FromSeconds(60));
        if (r.Codigo != 0) throw new InvalidOperationException("No se pudieron leer las apps. " + r.Error.Trim());
        return Lectores.Apps(r.Salida);
    }

    // Las claves son "tipo:serie": detiene ese tipo en todos los equipos
    public void DetenerTipo(string tipo)
    {
        foreach (var clave in sesiones.Keys.Where(c => c.StartsWith(tipo + ":")).ToList()) Detener(clave);
    }

    public void Dispose()
    {
        foreach (var clave in sesiones.Keys.ToList()) Detener(clave);
    }
}
