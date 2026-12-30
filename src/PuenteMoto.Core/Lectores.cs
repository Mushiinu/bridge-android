using System.Globalization;
using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

public record Notificacion(string Clave, string Paquete, string Titulo, string Texto, DateTimeOffset Hora);
public record AppCelular(string Nombre, string Paquete);
public record InfoCelular(string Modelo, string Id, int? Bateria, bool Cargando);

/// <summary>Convierte la salida de texto de adb y scrcpy en datos.</summary>
public static partial class Lectores
{
    const int Permanente = 0x2, ResumenDeGrupo = 0x200;

    [GeneratedRegex(@"^ +NotificationRecord\(0x[0-9a-f]+: pkg=(\S+) ", RegexOptions.Multiline)]
    private static partial Regex Registro();

    // Lo que sigue a la lista vuelve a dos espacios de margen
    [GeneratedRegex(@"^  \w+=\S*$", RegexOptions.Multiline)]
    private static partial Regex FinDeLista();

    /// <summary>Lee "dumpsys notification --noredact", sin las permanentes ni los resúmenes de grupo.</summary>
    public static List<Notificacion> Notificaciones(string salida)
    {
        salida = salida.Replace("\r\n", "\n");
        var inicio = salida.IndexOf("Notification List:", StringComparison.Ordinal);
        if (inicio < 0) return [];
        var lista = salida[inicio..];
        var fin = FinDeLista().Match(lista);
        if (fin.Success) lista = lista[..fin.Index];

        var registros = Registro().Matches(lista);
        var leidas = new List<Notificacion>();
        for (var i = 0; i < registros.Count; i++)
        {
            var desde = registros[i].Index;
            var bloque = lista[desde..(i + 1 < registros.Count ? registros[i + 1].Index : lista.Length)];
            var marcas = int.TryParse(Campo(bloque, "flags=0x"), NumberStyles.HexNumber, null, out var m) ? m : 0;
            if ((marcas & (Permanente | ResumenDeGrupo)) != 0) continue;
            string titulo = Extra(bloque, "title"), texto = Extra(bloque, "text");
            if (titulo == "" && texto == "") continue;
            var hora = long.TryParse(Campo(bloque, "mUpdateTimeMs="), out var ms) ? ms : 0;
            leidas.Add(new(Campo(bloque, "key="), registros[i].Groups[1].Value, titulo, texto, DateTimeOffset.FromUnixTimeMilliseconds(hora).ToLocalTime()));
        }
        return leidas.DistinctBy(n => n.Clave).OrderByDescending(n => n.Hora).ToList();
    }

    static string Campo(string bloque, string nombre) =>
        Regex.Match(bloque, "^ +" + nombre + "(.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();

    // El valor puede ocupar varias líneas: termina en ")" antes del próximo campo o de la llave
    static string Extra(string bloque, string nombre) =>
        Regex.Match(bloque, @"^ +android\." + nombre + @"=\w+ \((.*?)\)$(?=\n +(?:[\w.]+=|\}))", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value.Trim();

    /// <summary>Lee "scrcpy --list-apps". Si el nombre es largo, el paquete viene en la línea siguiente.</summary>
    public static List<AppCelular> Apps(string salida)
    {
        var apps = new List<AppCelular>();
        string? pendiente = null;
        foreach (var linea in salida.Split('\n').Select(l => l.TrimEnd()))
        {
            var fila = Regex.Match(linea, @"^ [-*] (.+)$");
            if (fila.Success)
            {
                var partes = Regex.Match(fila.Groups[1].Value, @"^(.+?)\s+(\w+(?:\.\w+)+)$");
                if (partes.Success) apps.Add(new(partes.Groups[1].Value, partes.Groups[2].Value));
                pendiente = partes.Success ? null : fila.Groups[1].Value;
            }
            else if (pendiente != null)
            {
                if (Regex.IsMatch(linea, @"^\s+\w+(\.\w+)+$")) apps.Add(new(pendiente, linea.Trim()));
                pendiente = null;
            }
        }
        return apps.OrderBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Lee el modelo, el número de serie y "dumpsys battery", en ese orden.</summary>
    public static InfoCelular Info(string salida)
    {
        var lineas = salida.Split('\n').Select(l => l.Trim()).ToList();
        var nivel = Regex.Match(salida, @"^\s*level: (\d+)", RegexOptions.Multiline);
        return new(lineas[0], lineas.ElementAtOrDefault(1) ?? "",
            nivel.Success ? int.Parse(nivel.Groups[1].Value) : null,
            Regex.IsMatch(salida, @"powered: true"));
    }
}
