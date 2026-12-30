using System.Text.RegularExpressions;
namespace PuenteMoto.Core;

public enum Nivel { Bien, Dudoso, Falta }
public record Requisito(string Nombre, Nivel Nivel, string Detalle);

/// <summary>Revisa si el celular se podría manejar desde esta PC con la pantalla rota.</summary>
public static class Emergencia
{
    public const string Consulta = "settings get global adb_allowed_connection_time; dumpsys lock_settings | grep -m1 CredentialType; dumpsys adb";

    /// <param name="salida">Respuesta del celular a <see cref="Consulta"/>.</param>
    /// <param name="clavePc">Clave pública de adb de esta PC, si se pudo leer.</param>
    /// <param name="porCable">Si el celular está conectado por USB en este momento.</param>
    public static List<Requisito> Evaluar(string salida, string? clavePc, bool porCable)
    {
        var vencimiento = salida.Split('\n')[0].Trim();
        var bloqueo = Regex.Match(salida, @"CredentialType: *(\w+)").Groups[1].Value.ToLowerInvariant();
        var autorizada = clavePc is { Length: > 100 } && salida.Contains(clavePc);
        return
        [
            // Si no estuviera activada, no habría respuesta
            new("Depuración USB activada", Nivel.Bien, "No la desactives: con la pantalla rota no podrías volver a activarla."),
            autorizada
                ? new("Esta PC tiene permiso permanente", Nivel.Bien, "El celular la recuerda y no va a volver a preguntar.")
                : new("Permiso permanente para esta PC", Nivel.Dudoso, "No pude confirmarlo. Si el celular pregunta al conectar, tildá \"Permitir siempre desde esta computadora\"."),
            vencimiento == "0"
                ? new("El permiso no vence", Nivel.Bien, "Va a servir aunque pases meses sin conectarlo.")
                : new("El permiso puede vencer", Nivel.Falta, "Android lo olvida si pasás varios días sin conectarte. En Opciones para desarrolladores, activá la opción que inhabilita el tiempo de espera de autorización de adb."),
            bloqueo switch
            {
                "pin" or "password" or "passwordorpin" => new("Se desbloquea con el teclado", Nivel.Bien, "Tenés que saber tu PIN o contraseña de memoria: después de reiniciar, la huella no alcanza."),
                "none" => new("Sin bloqueo de pantalla", Nivel.Bien, "No hay nada que desbloquear."),
                "pattern" => new("Se desbloquea con un patrón", Nivel.Falta, "Es difícil de dibujar desde la PC, y peor si esa pantalla se ve negra. Conviene cambiarlo por un PIN."),
                _ => new("Tipo de bloqueo", Nivel.Dudoso, "No pude leerlo. Conviene usar un PIN, que se escribe con el teclado.")
            },
            porCable
                ? new("El cable y el puerto funcionan", Nivel.Bien, "Está conectado por USB ahora mismo. Guardá este cable.")
                : new("Cable USB", Nivel.Dudoso, "Conectalo por cable para confirmar que funciona: tras un reinicio, el Wi-Fi puede no volver solo.")
        ];
    }
}
