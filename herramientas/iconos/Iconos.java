import java.io.FileOutputStream;
import java.lang.reflect.Constructor;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/**
 * Corre en el celular con app_process, sin instalar nada. Dibuja el ícono de cada app y los guarda en un ZIP.
 * Uso: Iconos archivo.zip tamaño paquete...
 * Llama a Android por reflexión, así se compila con cualquier Java, sin el SDK de Android.
 */
public class Iconos {
    public static void main(String[] args) throws Exception {
        int lado = Integer.parseInt(args[1]);
        Object contexto = contexto();
        Object paquetes = Class.forName("android.content.Context").getMethod("getPackageManager").invoke(contexto);

        Class<?> bitmap = Class.forName("android.graphics.Bitmap");
        Class<?> config = Class.forName("android.graphics.Bitmap$Config");
        Class<?> formato = Class.forName("android.graphics.Bitmap$CompressFormat");
        Class<?> lienzo = Class.forName("android.graphics.Canvas");
        Class<?> dibujo = Class.forName("android.graphics.drawable.Drawable");
        Object argb = config.getField("ARGB_8888").get(null);
        Object png = formato.getField("PNG").get(null);
        Method icono = Class.forName("android.content.pm.PackageManager").getMethod("getApplicationIcon", String.class);
        Method crear = bitmap.getMethod("createBitmap", int.class, int.class, config);
        Method comprimir = bitmap.getMethod("compress", formato, int.class, java.io.OutputStream.class);
        Method medidas = dibujo.getMethod("setBounds", int.class, int.class, int.class, int.class);
        Method dibujar = dibujo.getMethod("draw", lienzo);

        int listos = 0;
        Throwable primero = null;
        try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(args[0]))) {
            for (int i = 2; i < args.length; i++) {
                try {
                    Object d = icono.invoke(paquetes, args[i]);
                    Object b = crear.invoke(null, lado, lado, argb);
                    medidas.invoke(d, 0, 0, lado, lado);
                    dibujar.invoke(d, lienzo.getConstructor(bitmap).newInstance(b));
                    java.io.ByteArrayOutputStream datos = new java.io.ByteArrayOutputStream();
                    comprimir.invoke(b, png, 100, datos);
                    zip.putNextEntry(new ZipEntry(args[i] + ".png"));
                    zip.write(datos.toByteArray());
                    zip.closeEntry();
                    listos++;
                } catch (Throwable e) {
                    // Esa app queda con su inicial
                    if (primero == null) primero = e;
                }
            }
        }
        if (primero != null) primero.printStackTrace();
        System.out.println("listos=" + listos);
        System.exit(0);
    }

    // Un proceso suelto no tiene contexto: se arma el del sistema
    static Object contexto() throws Exception {
        Class.forName("android.os.Looper").getMethod("prepareMainLooper").invoke(null);
        Class<?> hilo = Class.forName("android.app.ActivityThread");
        Constructor<?> c = hilo.getDeclaredConstructor();
        c.setAccessible(true);
        Object h = c.newInstance();
        poner(hilo, null, "sCurrentActivityThread", h);
        poner(hilo, h, "mSystemThread", true);
        Method m = hilo.getDeclaredMethod("getSystemContext");
        m.setAccessible(true);
        Object contexto = m.invoke(h);
        // Los íconos adaptables toman su forma de los recursos de la aplicación actual
        Class<?> aplicacion = Class.forName("android.app.Application");
        Object a = Class.forName("android.app.Instrumentation").getMethod("newApplication", Class.class, Class.forName("android.content.Context")).invoke(null, aplicacion, contexto);
        poner(hilo, h, "mInitialApplication", a);
        return contexto;
    }

    static void poner(Class<?> clase, Object objeto, String campo, Object valor) throws Exception {
        Field f = clase.getDeclaredField(campo);
        f.setAccessible(true);
        f.set(objeto, valor);
    }
}
