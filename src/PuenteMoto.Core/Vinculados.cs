namespace PuenteMoto.Core;

/// <summary>Celular vinculado sin cable. El nombre es el que anuncia en la red; la dirección, la última conocida.</summary>
public record Vinculado(string Nombre, string? Direccion);

/// <summary>Recuerda los celulares vinculados en un archivo de texto: nombre, tabulación y dirección.</summary>
public class Vinculados(string archivo)
{
    public List<Vinculado> Leer() => !File.Exists(archivo) ? [] :
        File.ReadAllLines(archivo).Select(l => l.Split('\t')).Where(p => p[0] != "")
            .Select(p => new Vinculado(p[0], p.ElementAtOrDefault(1) is { Length: > 0 } d ? d : null)).ToList();

    public void Guardar(Vinculado nuevo)
    {
        var lista = Leer();
        if (lista.Contains(nuevo)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
        File.WriteAllLines(archivo, lista.Where(v => v.Nombre != nuevo.Nombre).Append(nuevo).Select(v => $"{v.Nombre}\t{v.Direccion}"));
    }
}
