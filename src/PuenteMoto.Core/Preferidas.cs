using System.Text.Json;
using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

/// <summary>Recuerda las apps favoritas y cuántas veces se abrió cada una desde acá, para mostrarlas primero.</summary>
public class Preferidas
{
    record Datos(List<string> Fijas, Dictionary<string, int> Aperturas);

    public const string Favoritas = "Favoritas", MasUsadas = "Más usadas", Todas = "Todas";
    const int MaximoUsadas = 5;

    readonly string archivo;
    readonly Datos datos;

    public Preferidas(string archivo)
    {
        this.archivo = archivo;
        Datos? leidos = null;
        try { leidos = JsonSerializer.Deserialize<Datos>(File.ReadAllText(archivo)); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { /* Primera vez, o archivo dañado */ }
        datos = new(leidos?.Fijas ?? [], leidos?.Aperturas ?? []);
    }

    public bool EsFija(string paquete) => datos.Fijas.Contains(paquete);

    public void Alternar(string paquete)
    {
        if (!datos.Fijas.Remove(paquete)) datos.Fijas.Add(paquete);
        Guardar();
    }

    public void Sumar(string paquete)
    {
        datos.Aperturas[paquete] = datos.Aperturas.GetValueOrDefault(paquete) + 1;
        Guardar();
    }

    void Guardar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
        File.WriteAllText(archivo, JsonSerializer.Serialize(datos));
    }

    /// <summary>
    /// Primero las favoritas; después las que más se abren desde acá y, hasta que haya datos,
    /// las que más se usan en el celular; al final el resto, como venía.
    /// </summary>
    public List<(AppCelular App, string Grupo)> Ordenar(IReadOnlyList<AppCelular> apps, IReadOnlyDictionary<string, TimeSpan> usoCelular)
    {
        var fijas = apps.Where(a => EsFija(a.Paquete)).ToList();
        var usadas = apps.Except(fijas)
            .Select(a => (App: a, Veces: datos.Aperturas.GetValueOrDefault(a.Paquete), Tiempo: usoCelular.GetValueOrDefault(a.Paquete)))
            .Where(a => a.Veces > 0 || a.Tiempo > TimeSpan.Zero)
            .OrderByDescending(a => a.Veces).ThenByDescending(a => a.Tiempo)
            .Take(MaximoUsadas).Select(a => a.App).ToList();
        return [.. fijas.Select(a => (a, Favoritas)), .. usadas.Select(a => (a, MasUsadas)), .. apps.Except(fijas).Except(usadas).Select(a => (a, Todas))];
    }

    public const string ConsultaUso = "dumpsys usagestats | grep -oE 'package=[^ ]+ totalTimeUsed=\"[^\"]+\"'";

    /// <summary>Tiempo de uso de cada app. El celular lo informa por día, semana, mes y año: vale el mayor.</summary>
    public static Dictionary<string, TimeSpan> LeerUso(string salida)
    {
        var uso = new Dictionary<string, TimeSpan>();
        foreach (Match m in Regex.Matches(salida, "package=(\\S+) totalTimeUsed=\"([\\d:]+)\""))
        {
            // 05:20 o 1:05:20
            var segundos = m.Groups[2].Value.Split(':').Aggregate(0L, (total, parte) => total * 60 + (long.TryParse(parte, out var n) ? n : 0));
            var tiempo = TimeSpan.FromSeconds(segundos);
            if (tiempo > uso.GetValueOrDefault(m.Groups[1].Value)) uso[m.Groups[1].Value] = tiempo;
        }
        return uso;
    }
}
