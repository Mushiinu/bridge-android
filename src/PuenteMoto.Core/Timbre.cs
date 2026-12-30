namespace PuenteMoto.Core;

/// <summary>Hace sonar el celular para encontrarlo, aunque esté en silencio.</summary>
public class Timbre(IProcessRunner runner, string adb, string serie)
{
    public const int Segundos = 30;
    const string Marca = "/data/local/tmp/bridge_sonando";

    // Usa el temporizador del reloj: suena como alarma, también con la pantalla bloqueada. Corre en el celular,
    // así repone el volumen y No molestar aunque se corte la conexión. No puede llevar comillas simples.
    static readonly string Guion = string.Join("; ",
        $"if [ -e {Marca} ]; then rm {Marca}; sleep 3; fi",
        $"touch {Marca}",
        "z=$(settings get global zen_mode)",
        // Primero No molestar: mientras calla las alarmas, el volumen se lee como 0
        "if [ \"$z\" != 0 ]; then cmd notification set_dnd alarms; sleep 1; fi",
        "v=$(cmd media_session volume --stream 4 --get)",
        "antes=$(echo \"$v\" | grep -o \"is [0-9]*\" | cut -c4-)",
        "maximo=$(echo \"$v\" | grep -o \"\\.\\.[0-9]*\" | cut -c3-)",
        "cmd media_session volume --stream 4 --set $maximo",
        "am start -a android.intent.action.SET_TIMER --ei android.intent.extra.alarm.LENGTH 1 --ez android.intent.extra.alarm.SKIP_UI true",
        $"i=0; while [ $i -lt {Segundos} ] && [ -e {Marca} ]; do sleep 1; i=$((i+1)); done",
        "am start -a android.intent.action.DISMISS_TIMER",
        "sleep 1",
        "cmd media_session volume --stream 4 --set $antes",
        "case $z in 1) cmd notification set_dnd priority;; 2) cmd notification set_dnd none;; esac",
        $"rm -f {Marca}");

    Task<Resultado> Shell(string orden) => runner.Ejecutar(adb, ["-s", serie, "shell", orden], TimeSpan.FromSeconds(15));

    /// <summary>Empieza a sonar. Devuelve false si a los pocos segundos no se escucha nada.</summary>
    public async Task<bool> Sonar()
    {
        await Shell($"nohup sh -c '{Guion}' >/dev/null 2>&1 &");
        var r = await Shell("for i in 1 2 3 4 5 6 7 8; do sleep 1; if dumpsys audio | grep state:started | grep -q USAGE_ALARM; then echo suena; break; fi; done");
        return r.Salida.Contains("suena");
    }

    public Task Callar() => Shell("rm -f " + Marca);
}
