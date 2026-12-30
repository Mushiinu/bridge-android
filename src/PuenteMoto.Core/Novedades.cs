namespace PuenteMoto.Core;

/// <summary>Compara cada lectura con la anterior para saber qué notificaciones son nuevas.</summary>
public class Novedades
{
    string? celular;
    HashSet<(string, string, string)> vistas = [];

    /// <summary>La primera lectura de cada celular solo sirve de referencia: no devuelve nada.</summary>
    public List<Notificacion> Nuevas(string idCelular, List<Notificacion> leidas)
    {
        var nuevas = idCelular == celular ? leidas.Where(n => !vistas.Contains(Huella(n))).OrderBy(n => n.Hora).ToList() : [];
        celular = idCelular;
        vistas = leidas.Select(Huella).ToHashSet();
        return nuevas;
    }

    // Sin la hora: hay apps que vuelven a publicar lo mismo cada tanto
    static (string, string, string) Huella(Notificacion n) => (n.Clave, n.Titulo, n.Texto);
}
