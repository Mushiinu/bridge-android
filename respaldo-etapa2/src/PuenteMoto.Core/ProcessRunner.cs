using System.Diagnostics;
namespace PuenteMoto.Core;

public record Resultado(int Codigo, string Salida, string Error);

public interface IProcessRunner
{
    Task<Resultado> Ejecutar(string exe, IEnumerable<string> args, TimeSpan limite, CancellationToken ct = default);
}

public class ProcessRunner : IProcessRunner
{
    public static ProcessStartInfo Info(string exe, IEnumerable<string> args)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        return info;
    }

    public async Task<Resultado> Ejecutar(string exe, IEnumerable<string> args, TimeSpan limite, CancellationToken ct = default)
    {
        using var p = Process.Start(Info(exe, args))!;
        using var corte = CancellationTokenSource.CreateLinkedTokenSource(ct);
        corte.CancelAfter(limite);
        try
        {
            var salida = p.StandardOutput.ReadToEndAsync(corte.Token);
            var error = p.StandardError.ReadToEndAsync(corte.Token);
            await p.WaitForExitAsync(corte.Token);
            return new(p.ExitCode, await salida, await error);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch (InvalidOperationException) { }
            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException($"{Path.GetFileName(exe)} no respondió en {limite.TotalSeconds:0.#} s.");
        }
    }
}
