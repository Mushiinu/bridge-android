using System.Diagnostics;
namespace PuenteMoto.Core;

public class ScrcpyService(string scrcpy, string adb) : IDisposable
{
    readonly Dictionary<string, Process> sesiones = new();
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
        try { p.Kill(true); } catch (InvalidOperationException) { }
        p.Dispose();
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
