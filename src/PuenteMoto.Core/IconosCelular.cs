using System.IO.Compression;
using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

/// <summary>
/// Trae los íconos de las apps. adb no los entrega, así que una pieza mínima (herramientas/iconos) corre en el
/// celular, los dibuja y se borra: no instala nada.
/// </summary>
public class IconosCelular(IProcessRunner runner, string adb, string pieza)
{
    const string Remota = "/data/local/tmp/bridge_iconos";
    const int PorTanda = 300;   // Windows limita el largo de un comando

    /// <summary>Deja en la carpeta un archivo "paquete.png" por app. Las que fallan, simplemente no están.</summary>
    public async Task Traer(string serie, IEnumerable<string> paquetes, string carpeta)
    {
        Directory.CreateDirectory(carpeta);
        var temporal = Path.Combine(carpeta, "tanda.zip");
        try
        {
            await Correr("-s", serie, "push", pieza, Remota + ".jar");
            foreach (var tanda in paquetes.Where(p => Regex.IsMatch(p, @"^[\w.]+$")).Chunk(PorTanda))
            {
                await Correr("-s", serie, "shell", $"CLASSPATH={Remota}.jar app_process / Iconos {Remota}.zip 96 {string.Join(' ', tanda)}");
                await Correr("-s", serie, "pull", Remota + ".zip", temporal);
                Extraer(temporal, carpeta);
            }
        }
        finally
        {
            File.Delete(temporal);
            await runner.Ejecutar(adb, ["-s", serie, "shell", $"rm -f {Remota}.jar {Remota}.zip"], TimeSpan.FromSeconds(10));
        }
    }

    public static void Extraer(string zip, string carpeta)
    {
        using var archivo = ZipFile.OpenRead(zip);
        // El nombre viene del celular: solo se acepta el de un paquete, nunca una ruta
        foreach (var e in archivo.Entries.Where(e => Regex.IsMatch(e.FullName, @"^\w+(\.\w+)*\.png$")))
            e.ExtractToFile(Path.Combine(carpeta, e.FullName), overwrite: true);
    }

    async Task Correr(params string[] args)
    {
        var r = await runner.Ejecutar(adb, args, TimeSpan.FromSeconds(60));
        if (r.Codigo != 0) throw new InvalidOperationException((r.Error + r.Salida).Trim());
    }
}
