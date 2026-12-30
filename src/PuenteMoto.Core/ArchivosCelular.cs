using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

public record Medio(long Id, string Ruta, DateTimeOffset Fecha, long Tamano, bool EsVideo)
{
    public string Nombre => Ruta[(Ruta.LastIndexOf('/') + 1)..];
}

public record Archivo(string Ruta, bool EsCarpeta, long Tamano, DateTimeOffset Fecha)
{
    public string Nombre => Ruta[(Ruta.LastIndexOf('/') + 1)..];
}

/// <summary>Lee fotos, videos y carpetas del celular, y los copia a la PC.</summary>
public class ArchivosCelular(IProcessRunner runner, string adb, string serie)
{
    public const string Raiz = "/storage/emulated/0";
    static readonly TimeSpan Consulta = TimeSpan.FromSeconds(60);

    async Task<string> Shell(string orden, CancellationToken ct)
    {
        var r = await runner.Ejecutar(adb, ["-s", serie, "shell", orden], Consulta, ct);
        if (r.Codigo != 0 && r.Salida == "") throw new InvalidOperationException(r.Error.Trim() is { Length: > 0 } e ? e : "El celular no respondió.");
        return r.Salida;
    }

    /// <summary>Todas las fotos y videos, del más nuevo al más viejo.</summary>
    public async Task<List<Medio>> Medios(CancellationToken ct = default)
    {
        var medios = new List<Medio>();
        foreach (var tipo in new[] { "images", "video" })
            medios.AddRange(LeerMedios(await Shell($"content query --uri content://media/external/{tipo}/media --projection _id:date_modified:_size:_data", ct), tipo == "video"));
        return medios.OrderByDescending(m => m.Fecha).ToList();
    }

    public static List<Medio> LeerMedios(string salida, bool video) =>
        Regex.Matches(salida, @"^Row: \d+ _id=(\d+), date_modified=(\d+), _size=(\w+), _data=(/.+?)\r?$", RegexOptions.Multiline)
             .Select(m => new Medio(long.Parse(m.Groups[1].Value), m.Groups[4].Value, Fecha(m.Groups[2].Value), long.TryParse(m.Groups[3].Value, out var t) ? t : 0, video)).ToList();

    /// <summary>Copia las miniaturas que ya tiene el celular y devuelve dónde quedó cada una. Algunas pueden faltar.</summary>
    public async Task<Dictionary<long, string>> Miniaturas(IReadOnlyCollection<Medio> medios, string carpeta, CancellationToken ct = default)
    {
        Directory.CreateDirectory(carpeta);
        if (medios.Count > 0)
        {
            var origenes = medios.Select(m => $"{Raiz}/{(m.EsVideo ? "Movies" : "Pictures")}/.thumbnails/{m.Id}.jpg");
            await runner.Ejecutar(adb, ["-s", serie, "pull", .. origenes, carpeta], Consulta, ct);
        }
        return medios.Select(m => (m.Id, Ruta: Path.Combine(carpeta, m.Id + ".jpg"))).Where(m => File.Exists(m.Ruta)).ToDictionary(m => m.Id, m => m.Ruta);
    }

    /// <summary>Contenido de una carpeta, sin lo oculto: primero las carpetas.</summary>
    public async Task<List<Archivo>> Carpeta(string ruta, CancellationToken ct = default) =>
        LeerCarpeta(await Shell($"find {Comillas(ruta)} -mindepth 1 -maxdepth 1 ! -name '.*' -exec stat -c '%F|%s|%Y|%n' {{}} + 2>/dev/null; true", ct));

    public static List<Archivo> LeerCarpeta(string salida) =>
        Regex.Matches(salida, @"^(directory|regular[\w ]*)\|(\d+)\|(\d+)\|(/.+?)\r?$", RegexOptions.Multiline)
             .Select(m => new Archivo(m.Groups[4].Value, m.Groups[1].Value == "directory", long.Parse(m.Groups[2].Value), Fecha(m.Groups[3].Value)))
             .OrderByDescending(a => a.EsCarpeta).ThenBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Copia un archivo a la carpeta de la PC sin pisar otro. Devuelve dónde quedó.</summary>
    public async Task<string> Traer(string ruta, string carpeta, CancellationToken ct = default)
    {
        Directory.CreateDirectory(carpeta);
        // Se baja con otro nombre: si se corta, no queda un archivo incompleto que parezca bueno
        var parcial = Path.Combine(carpeta, Guid.NewGuid().ToString("N") + ".parcial");
        try
        {
            var r = await runner.Ejecutar(adb, ["-s", serie, "pull", "-a", ruta, parcial], TimeSpan.FromHours(1), ct);
            if (r.Codigo != 0 || !File.Exists(parcial)) throw new InvalidOperationException((r.Error + r.Salida).Trim());
            var destino = NombreLibre(carpeta, ruta[(ruta.LastIndexOf('/') + 1)..]);
            File.Move(parcial, destino);
            return destino;
        }
        finally { File.Delete(parcial); }
    }

    /// <summary>Guarda en la carpeta de la PC lo que se ve en la pantalla del celular.</summary>
    public async Task<string> Capturar(string carpeta, CancellationToken ct = default)
    {
        var temporal = $"/data/local/tmp/Captura {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png";
        try
        {
            await Shell($"screencap -p {Comillas(temporal)}", ct);
            return await Traer(temporal, carpeta, ct);
        }
        finally { await Shell($"rm -f {Comillas(temporal)}", CancellationToken.None); }
    }

    public static string NombreLibre(string carpeta, string nombre)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) nombre = nombre.Replace(c, '_');
        var destino = Path.Combine(carpeta, nombre);
        for (var n = 1; File.Exists(destino); n++)
            destino = Path.Combine(carpeta, $"{Path.GetFileNameWithoutExtension(nombre)} ({n}){Path.GetExtension(nombre)}");
        return destino;
    }

    static string Comillas(string texto) => "'" + texto.Replace("'", @"'\''") + "'";
    static DateTimeOffset Fecha(string segundos) => DateTimeOffset.FromUnixTimeSeconds(long.Parse(segundos)).ToLocalTime();
}
