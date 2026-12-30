namespace PuenteMoto.Core;

/// <summary>Convierte una imagen BGRA al formato NV12 (BT.601) que usan las cámaras.</summary>
public static class CuadroNv12
{
    public static void Convertir(int[] bgra, byte[] nv12, int ancho, int alto)
    {
        for (var y = 0; y < alto; y++)
        {
            var fila = bgra.AsSpan(y * ancho, ancho);
            var luz = nv12.AsSpan(y * ancho, ancho);
            for (var x = 0; x < fila.Length; x++)
            {
                var p = fila[x];
                luz[x] = (byte)((66 * (p >> 16 & 255) + 129 * (p >> 8 & 255) + 25 * (p & 255) + 128 >> 8) + 16);
            }
        }
        // Un color cada cuatro puntos
        for (var y = 0; y < alto; y += 2)
        {
            var arriba = bgra.AsSpan(y * ancho, ancho);
            var abajo = bgra.AsSpan((y + 1) * ancho, ancho);
            var color = nv12.AsSpan(ancho * alto + y / 2 * ancho, ancho);
            for (var x = 0; x < ancho; x += 2)
            {
                int a = arriba[x], b = arriba[x + 1], c = abajo[x], d = abajo[x + 1];
                var rojo = (a >> 16 & 255) + (b >> 16 & 255) + (c >> 16 & 255) + (d >> 16 & 255) >> 2;
                var verde = (a >> 8 & 255) + (b >> 8 & 255) + (c >> 8 & 255) + (d >> 8 & 255) >> 2;
                var azul = (a & 255) + (b & 255) + (c & 255) + (d & 255) >> 2;
                color[x] = (byte)((-38 * rojo - 74 * verde + 112 * azul + 128 >> 8) + 128);
                color[x + 1] = (byte)((112 * rojo - 94 * verde - 18 * azul + 128 >> 8) + 128);
            }
        }
    }
}
