using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// Instala Bridge para el usuario actual, sin permisos de administrador. Se compila con el .NET Framework que ya
// trae Windows (por eso es C# 5). El mismo código hace de desinstalador: es el que no lleva la app adentro.
//   /silencioso       no muestra ventanas
//   /en "carpeta"     instala o desinstala en otra carpeta
//   /datos            al desinstalar, borra también las preferencias
[assembly: AssemblyTitle("Instalador de Bridge")]
[assembly: AssemblyProduct("Bridge")]

static class Programa
{
    public const string Nombre = "Bridge", Ejecutable = "PuenteMoto.exe", Desinstalador = "Desinstalar.exe", Lista = "archivos.txt";
    const string ClaveWindows = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Bridge";
    const string ClaveArranque = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string Carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Bridge");
    static string MenuInicio { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Bridge.lnk"); } }
    static string Escritorio { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Bridge.lnk"); } }
    static Stream App() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("app.zip"); }

    [STAThread]
    static int Main(string[] args)
    {
        var silencioso = args.Contains("/silencioso");
        var instala = App() != null;
        var en = Array.IndexOf(args, "/en");
        if (en >= 0 && en + 1 < args.Length) Carpeta = Path.GetFullPath(args[en + 1]);
        else if (!instala) Carpeta = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');

        Application.EnableVisualStyles();
        try
        {
            // Un programa no puede borrarse a sí mismo: el desinstalador sigue desde una copia temporal
            if (!instala && !args.Contains("/copia")) return SeguirDesdeCopia(args);
            if (silencioso)
            {
                if (instala) Instalar(false, delegate { }); else Desinstalar(args.Contains("/datos"));
                return 0;
            }
            Application.Run(new Ventana(instala));
            return 0;
        }
        catch (Exception e)
        {
            if (silencioso) Console.Error.WriteLine(e.Message);
            else MessageBox.Show(e.Message, Nombre, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    static int SeguirDesdeCopia(string[] args)
    {
        var copia = Path.Combine(Path.GetTempPath(), "Desinstalar Bridge " + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
        File.Copy(Application.ExecutablePath, copia);
        var orden = "/copia /en \"" + Carpeta + "\" " + string.Join(" ", args.Where(a => a == "/silencioso" || a == "/datos").ToArray());
        var p = Process.Start(new ProcessStartInfo(copia, orden) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        if (!args.Contains("/silencioso")) return 0;
        // Esperar acá dejaría en uso el archivo que hay que borrar: quien lo llame en silencio mira la carpeta
        return p == null ? 1 : 0;
    }

    public static void Instalar(bool accesoEscritorio, Action<int> avance)
    {
        if (!Environment.Is64BitOperatingSystem || Environment.OSVersion.Version.Major < 6) throw new InvalidOperationException("Bridge necesita Windows 10 u 11 de 64 bits.");
        Soltar();
        Directory.CreateDirectory(Carpeta);
        var anteriores = LeerLista();
        var nuevos = new List<string>();
        using (var zip = new ZipArchive(App(), ZipArchiveMode.Read))
        {
            var archivos = zip.Entries.Where(e => e.Name != "").ToList();
            foreach (var e in archivos)
            {
                var destino = Path.Combine(Carpeta, e.FullName.Replace('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                e.ExtractToFile(destino, true);
                nuevos.Add(e.FullName.Replace('/', '\\'));
                avance(nuevos.Count * 100 / archivos.Count);
            }
        }
        // De una versión anterior: lo que ya no se usa
        foreach (var viejo in anteriores.Except(nuevos, StringComparer.OrdinalIgnoreCase)) Borrar(viejo);
        File.WriteAllLines(Path.Combine(Carpeta, Lista), nuevos.ToArray());

        Acceso(MenuInicio);
        if (accesoEscritorio) Acceso(Escritorio);
        using (var k = Registry.CurrentUser.CreateSubKey(ClaveWindows))
        {
            var app = Path.Combine(Carpeta, Ejecutable);
            k.SetValue("DisplayName", Nombre);
            k.SetValue("DisplayIcon", app);
            k.SetValue("DisplayVersion", FileVersionInfo.GetVersionInfo(app).FileVersion ?? "1.0");
            k.SetValue("InstallLocation", Carpeta);
            k.SetValue("UninstallString", "\"" + Path.Combine(Carpeta, Desinstalador) + "\"");
            k.SetValue("EstimatedSize", (int)(nuevos.Sum(n => new FileInfo(Path.Combine(Carpeta, n)).Length) / 1024), RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    public static void Desinstalar(bool tambienDatos)
    {
        var archivos = LeerLista();
        if (archivos.Count == 0) throw new InvalidOperationException("No encontré Bridge instalado en " + Carpeta);
        Soltar();
        // Solo lo que se instaló: si alguien guardó otra cosa en la carpeta, queda
        foreach (var a in archivos) Borrar(a);
        Borrar(Lista);
        foreach (var d in Directory.GetDirectories(Carpeta, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Concat(new[] { Carpeta }))
            if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);

        foreach (var acceso in new[] { MenuInicio, Escritorio }) if (File.Exists(acceso) && Apunta(acceso)) File.Delete(acceso);
        using (var k = Registry.CurrentUser.OpenSubKey(ClaveArranque, true))
        {
            var orden = k == null ? null : k.GetValue("PuenteMoto") as string;
            if (orden != null && orden.IndexOf(Carpeta + "\\", StringComparison.OrdinalIgnoreCase) >= 0) k.DeleteValue("PuenteMoto");
        }
        Registry.CurrentUser.DeleteSubKeyTree(ClaveWindows, false);
        if (!tambienDatos) return;
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\PuenteMoto", false);
        var datos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PuenteMoto");
        if (Directory.Exists(datos)) Directory.Delete(datos, true);
    }

    static List<string> LeerLista()
    {
        var lista = Path.Combine(Carpeta, Lista);
        return File.Exists(lista) ? File.ReadAllLines(lista).Where(l => l != "" && !Path.IsPathRooted(l) && !l.Contains("..")).ToList() : new List<string>();
    }

    static void Borrar(string relativo)
    {
        var archivo = Path.Combine(Carpeta, relativo);
        for (var i = 0; File.Exists(archivo); i++)
        {
            try { File.Delete(archivo); }
            catch (Exception) { if (i == 10) throw; Thread.Sleep(300); }   // recién cerrado: Windows tarda en soltarlo
        }
    }

    // Nada de la carpeta puede estar en uso
    static void Soltar()
    {
        if (DeLaCarpeta("PuenteMoto").Count > 0) throw new InvalidOperationException("Bridge está abierta. Cerrala con clic derecho en su ícono, junto al reloj, y Salir. Después probá de nuevo.");
        var adb = Path.Combine(Carpeta, @"scrcpy\adb.exe");
        if (DeLaCarpeta("adb").Count == 0) return;
        // Bridge deja adb funcionando de fondo
        using (var p = Process.Start(new ProcessStartInfo(adb, "kill-server") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(5000);
        foreach (var p in DeLaCarpeta("adb")) { p.Kill(); p.WaitForExit(3000); }
    }

    static List<Process> DeLaCarpeta(string nombre)
    {
        return Process.GetProcessesByName(nombre).Where(delegate(Process p)
        {
            try { return p.MainModule.FileName.StartsWith(Carpeta + "\\", StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }   // de otro usuario
        }).ToList();
    }

    static object Llamar(object o, string miembro, BindingFlags que, params object[] args) { return o.GetType().InvokeMember(miembro, que, null, o, args); }

    static object AbrirAcceso(string archivo)
    {
        return Llamar(Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")), "CreateShortcut", BindingFlags.InvokeMethod, archivo);
    }

    static void Acceso(string archivo)
    {
        var acceso = AbrirAcceso(archivo);
        Llamar(acceso, "TargetPath", BindingFlags.SetProperty, Path.Combine(Carpeta, Ejecutable));
        Llamar(acceso, "WorkingDirectory", BindingFlags.SetProperty, Carpeta);
        Llamar(acceso, "Description", BindingFlags.SetProperty, "Usar el celular desde la PC");
        Llamar(acceso, "Save", BindingFlags.InvokeMethod);
    }

    static bool Apunta(string archivo)
    {
        return ((string)Llamar(AbrirAcceso(archivo), "TargetPath", BindingFlags.GetProperty)).StartsWith(Carpeta + "\\", StringComparison.OrdinalIgnoreCase);
    }
}

class Ventana : Form
{
    static readonly Color Fondo = Color.FromArgb(0x10, 0x16, 0x1B), Texto = Color.FromArgb(0xEE, 0xF2, 0xF3), Suave = Color.FromArgb(0xA3, 0xB1, 0xB7), Acento = Color.FromArgb(0xF3, 0xC0, 0x6F);
    readonly bool instala;
    readonly Label mensaje = new Label();
    readonly CheckBox opcion = new CheckBox();
    readonly Button boton = new Button();
    int avance = 100;     // cuánto del puente está tendido
    bool listo;

    public Ventana(bool instala)
    {
        this.instala = instala;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = instala ? "Instalar Bridge" : "Desinstalar Bridge";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(480, 330);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Fondo;
        ForeColor = Texto;
        Font = new Font("Segoe UI", 10f);
        DoubleBuffered = true;

        mensaje.SetBounds(32, 168, 416, 66);
        mensaje.BackColor = Color.Transparent;
        mensaje.Text = instala
            ? "Usá tu celular Android desde la PC. Se instala solo para tu usuario y no hace falta ser administrador."
            : "Se va a quitar Bridge de esta PC. Las fotos y los archivos que trajiste no se tocan.";
        opcion.SetBounds(32, 236, 416, 26);
        opcion.BackColor = Color.Transparent;
        opcion.Text = instala ? "Crear un acceso directo en el escritorio" : "Borrar también mis preferencias";
        opcion.Checked = instala;
        boton.SetBounds(308, 276, 140, 36);
        boton.Text = instala ? "Instalar" : "Desinstalar";
        boton.FlatStyle = FlatStyle.Flat;
        boton.FlatAppearance.BorderSize = 0;
        boton.BackColor = Acento;
        boton.ForeColor = Color.FromArgb(0x1C, 0x14, 0x06);
        boton.Font = new Font("Segoe UI Semibold", 10f);
        boton.Click += delegate { Avanzar(); };
        Controls.AddRange(new Control[] { mensaje, opcion, boton });
        AcceptButton = boton;
    }

    void Avanzar()
    {
        if (listo)
        {
            if (instala) Process.Start(new ProcessStartInfo(Path.Combine(Programa.Carpeta, Programa.Ejecutable)) { WorkingDirectory = Programa.Carpeta });
            Close();
            return;
        }
        boton.Enabled = opcion.Enabled = false;
        var antes = mensaje.Text;
        mensaje.Text = instala ? "Instalando..." : "Desinstalando...";
        if (instala) Tender(0);
        var marcada = opcion.Checked;
        var trabajo = new BackgroundWorker { WorkerReportsProgress = true };
        trabajo.DoWork += delegate
        {
            if (instala) Programa.Instalar(marcada, p => trabajo.ReportProgress(p)); else Programa.Desinstalar(marcada);
        };
        trabajo.ProgressChanged += (s, e) => Tender(e.ProgressPercentage);
        trabajo.RunWorkerCompleted += (s, e) =>
        {
            boton.Enabled = true;
            if (e.Error != null)
            {
                Tender(100);
                opcion.Enabled = true;
                mensaje.Text = antes;
                MessageBox.Show(this, e.Error.Message, "Bridge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            listo = true;
            opcion.Visible = false;
            mensaje.Text = instala ? "Listo. Conectá el celular por USB con la depuración activada y Bridge lo reconoce solo." : "Bridge se quitó de esta PC.";
            boton.Text = instala ? "Abrir Bridge" : "Cerrar";
        };
        trabajo.RunWorkerAsync();
    }

    void Tender(int cuanto) { avance = cuanto; Invalidate(); }

    // El mismo puente de la app: se tiende a medida que avanza
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var k = ClientSize.Width / 480f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var letra = new Font("Segoe UI Light", 20f))
        using (var pincel = new SolidBrush(Texto))
        using (var centro = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString("B R I D G E", letra, pincel, new RectangleF(0, 18 * k, ClientSize.Width, 50 * k), centro);
        foreach (var h in new[] { new { Caida = 56f, Grosor = 1.8f, Color = Texto }, new { Caida = 66f, Grosor = 1f, Color = Color.FromArgb(150, Acento) }, new { Caida = 47f, Grosor = 1f, Color = Color.FromArgb(110, Texto) } })
        {
            var puntos = Enumerable.Range(0, Math.Max(2, avance * 60 / 100 + 1)).Select(i => i / 60f).Select(u => new PointF((60 + 360 * u) * k, (84 + 4 * u * (1 - u) * h.Caida) * k)).ToArray();
            using (var lapiz = new Pen(h.Color, h.Grosor * k)) g.DrawLines(lapiz, puntos);
        }
        using (var pincel = new SolidBrush(Texto))
        {
            g.FillEllipse(pincel, 56 * k, 80 * k, 8 * k, 8 * k);
            if (avance == 100) g.FillEllipse(pincel, 416 * k, 80 * k, 8 * k, 8 * k);
        }
    }
}
