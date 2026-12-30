using System.Diagnostics;

namespace PuenteMoto;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Principal());
    }
}

class Principal : Form
{
    // adb.exe y scrcpy.exe van en la subcarpeta "scrcpy", junto al .exe
    static readonly string Carpeta = Path.Combine(AppContext.BaseDirectory, "scrcpy");
    static readonly string Adb = Path.Combine(Carpeta, "adb.exe");
    static readonly string Scrcpy = Path.Combine(Carpeta, "scrcpy.exe");

    readonly ComboBox equipos = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox apps = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox registro = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Width = 420, Height = 160 };

    public Principal()
    {
        Text = "Puente Moto";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(450, 560);
        AllowDrop = true;

        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12), AutoScroll = true };
        Controls.Add(panel);

        panel.Controls.Add(equipos);
        panel.Controls.Add(Boton("Buscar celular", BuscarEquipos));
        panel.Controls.Add(Boton("Conectar por Wi-Fi (con el cable puesto)", ConectarWifi));
        panel.Controls.Add(Boton("Desactivar Wi-Fi", async () => { await Correr(Adb, Con("usb")); await BuscarEquipos(); }));
        panel.Controls.Add(Boton("Ver y controlar pantalla", () => Espejo("--window-title=Edge 20 Lite")));
        panel.Controls.Add(Boton("Usar como cámara", () => Espejo("--video-source=camera", "--camera-facing=front", "--camera-size=1280x720", "--no-audio", "--window-title=Camara")));
        panel.Controls.Add(apps);
        panel.Controls.Add(Boton("Cargar mis apps", CargarApps));
        panel.Controls.Add(Boton("Abrir app en ventana aparte", AbrirApp));
        panel.Controls.Add(Boton("Enviar archivos (o arrastralos acá)", ElegirArchivos));
        panel.Controls.Add(registro);

        DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => await Seguro(() => Enviar((string[])e.Data.GetData(DataFormats.FileDrop)));
        Shown += async (_, _) => await Seguro(BuscarEquipos);
    }

    Button Boton(string texto, Func<Task> accion)
    {
        var b = new Button { Text = texto, Width = 300, Height = 34 };
        b.Click += async (_, _) => await Seguro(accion);
        return b;
    }

    async Task Seguro(Func<Task> accion)
    {
        try { await accion(); }
        catch (Exception ex) { Anotar(ex.Message); }
    }

    void Anotar(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto) || IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => Anotar(texto)); return; }
        registro.AppendText(texto.Trim() + Environment.NewLine);
    }

    string[] Con(params string[] args)
    {
        var serie = equipos.SelectedItem as string ?? throw new Exception("No hay celular. Conectalo y tocá Buscar celular.");
        return new[] { "-s", serie }.Concat(args).ToArray();
    }

    static ProcessStartInfo Info(string exe, string[] args)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        info.Environment["ADB"] = Adb;
        return info;
    }

    async Task<string> Correr(string exe, string[] args)
    {
        using var p = Process.Start(Info(exe, args));
        var salida = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new Exception(await error + await salida);
        return await salida;
    }

    // scrcpy queda abierto: su salida se muestra en el registro
    Task Espejo(params string[] args)
    {
        var p = new Process { StartInfo = Info(Scrcpy, Con(args)) };
        p.OutputDataReceived += (_, e) => Anotar(e.Data);
        p.ErrorDataReceived += (_, e) => Anotar(e.Data);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        return Task.CompletedTask;
    }

    async Task BuscarEquipos()
    {
        var salida = await Correr(Adb, new[] { "devices" });
        equipos.Items.Clear();
        foreach (var linea in salida.Split('\n'))
        {
            var partes = linea.Trim().Split('\t');
            if (partes.Length != 2) continue;
            if (partes[1] == "device") equipos.Items.Add(partes[0]);
            else Anotar($"{partes[0]}: {partes[1]} (revisá el permiso en el celular)");
        }
        if (equipos.Items.Count > 0) equipos.SelectedIndex = 0;
        Anotar($"Celulares encontrados: {equipos.Items.Count}");
    }

    async Task ConectarWifi()
    {
        var rutas = await Correr(Adb, Con("shell", "ip", "-f", "inet", "addr", "show", "wlan0"));
        var ip = System.Text.RegularExpressions.Regex.Match(rutas, @"inet (\d+\.\d+\.\d+\.\d+)").Groups[1].Value;
        if (ip == "") throw new Exception("El celular no está conectado a una red Wi-Fi.");
        await Correr(Adb, Con("tcpip", "5555"));
        await Task.Delay(2000);
        Anotar(await Correr(Adb, new[] { "connect", ip + ":5555" }));
        await BuscarEquipos();
        equipos.SelectedItem = ip + ":5555";
    }

    async Task CargarApps()
    {
        var salida = await Correr(Adb, Con("shell", "pm", "list", "packages", "-3"));
        apps.Items.Clear();
        apps.Items.AddRange(salida.Split('\n').Select(l => l.Trim().Replace("package:", "")).Where(l => l != "").Order().ToArray());
        if (apps.Items.Count > 0) apps.SelectedIndex = 0;
    }

    Task AbrirApp()
    {
        var app = apps.SelectedItem as string ?? throw new Exception("Primero cargá las apps y elegí una.");
        return Espejo("--new-display=1280x720/160", "--start-app=" + app, "--no-audio", "--window-title=" + app);
    }

    async Task ElegirArchivos()
    {
        using var dialogo = new OpenFileDialog { Multiselect = true };
        if (dialogo.ShowDialog() == DialogResult.OK) await Enviar(dialogo.FileNames);
    }

    async Task Enviar(string[] rutas)
    {
        foreach (var ruta in rutas)
        {
            Anotar("Enviando " + Path.GetFileName(ruta) + "...");
            await Correr(Adb, Con("push", ruta, "/sdcard/Download/"));
            Anotar("Listo: quedó en Descargas.");
        }
    }
}
