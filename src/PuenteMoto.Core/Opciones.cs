using System.Text.Json;
namespace PuenteMoto.Core;

/// <summary>Preferencias que se recuerdan entre usos.</summary>
public record Opciones
{
    public string Tema { get; init; } = "Hebras";
    public bool WifiAutomatico { get; init; } = true;
    public bool Animaciones { get; init; } = true;
    public bool CamaraTrasera { get; init; }
    public int GiroCamara { get; init; }
    public bool SonidoApps { get; init; }
    public bool ApagarPantalla { get; init; }

    public string[] ArgumentosCamara() =>
        ["--video-source=camera", "--camera-facing=" + (CamaraTrasera ? "back" : "front"), "--camera-size=1280x720", "--orientation=" + GiroCamara, "--no-audio"];

    public static Opciones Leer(string archivo)
    {
        try
        {
            var o = JsonSerializer.Deserialize<Opciones>(File.ReadAllText(archivo)) ?? new();
            return o.GiroCamara is 0 or 90 or 180 or 270 ? o : o with { GiroCamara = 0 };
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Guardar(string archivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
        File.WriteAllText(archivo, JsonSerializer.Serialize(this));
    }
}
