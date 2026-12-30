using System.Runtime.InteropServices;
namespace PuenteMoto.App;

/// <summary>Consulta las ventanas de otros procesos, como las que abre scrcpy.</summary>
static class Ventanas
{
    /// <summary>De esos procesos, el que tiene la ventana más al frente, o null si ninguno muestra una.</summary>
    public static int? AlFrente(ICollection<int> procesos) => Buscar(procesos)?.Proceso;

    /// <summary>La ventana visible de ese proceso, o null si todavía no la abrió.</summary>
    public static IntPtr? De(int proceso) => Buscar([proceso])?.Ventana;

    static (int Proceso, IntPtr Ventana)? Buscar(ICollection<int> procesos)
    {
        (int, IntPtr)? encontrado = null;
        // Windows las recorre de adelante hacia atrás
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var proceso);
            if (!IsWindowVisible(h) || !procesos.Contains(proceso)) return true;
            encontrado = (proceso, h);
            return false;
        }, IntPtr.Zero);
        return encontrado;
    }

    delegate bool PorVentana(IntPtr h, IntPtr dato);
    [DllImport("user32.dll")] static extern bool EnumWindows(PorVentana f, IntPtr dato);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int proceso);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
}
