using System.IO;
using Microsoft.Win32;
namespace PuenteMoto.App;

/// <summary>Arranque junto con Windows, para el usuario actual.</summary>
static class Inicio
{
    public const string SegundoPlano = "--segundo-plano";
    const string Arranque = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
    const string Propia = @"HKEY_CURRENT_USER\Software\PuenteMoto";
    const string Nombre = "PuenteMoto";
    static string Orden => $"\"{Environment.ProcessPath}\" {SegundoPlano}";

    public static bool Activo
    {
        get => Registry.GetValue(Arranque, Nombre, null) is string;
        set
        {
            if (value) Registry.SetValue(Arranque, Nombre, Orden);
            else
            {
                using var clave = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
                clave?.DeleteValue(Nombre, throwOnMissingValue: false);
            }
        }
    }

    /// <summary>La primera vez lo activa; después respeta lo que se elija. Si se movió la carpeta, corrige la ruta.</summary>
    public static void Preparar()
    {
        if (PrimeraVez("InicioElegido")) Activo = true;
        else if (Registry.GetValue(Arranque, Nombre, null) is string orden && orden != Orden && !File.Exists(orden.Split('"').ElementAtOrDefault(1))) Activo = true;
    }

    /// <summary>Devuelve true solo la primera vez que se pregunta por esa marca.</summary>
    public static bool PrimeraVez(string marca)
    {
        if (Registry.GetValue(Propia, marca, null) != null) return false;
        Registry.SetValue(Propia, marca, 1);
        return true;
    }
}
