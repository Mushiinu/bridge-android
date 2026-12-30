using PuenteMoto.Core;
namespace PuenteMoto.App;

class MainForm : Form
{
    static readonly string Carpeta = Path.Combine(AppContext.BaseDirectory, "scrcpy");
    readonly AdbService adb = new(new ProcessRunner(), Path.Combine(Carpeta, "adb.exe"));
    readonly ScrcpyService scrcpy = new(Path.Combine(Carpeta, "scrcpy.exe"), Path.Combine(Carpeta, "adb.exe"));
    readonly ComboBox equipos = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox apps = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox registro = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Width = 420, Height = 150 };
    readonly FlowLayoutPanel panel = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(12) };

    public MainForm()
    {
        Text = "Puente Moto";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(450, 600);
        AllowDrop = true;
        Controls.Add(panel);
        panel.Controls.Add(equipos);
        Boton("Buscar celular", Buscar);
        Boton("Conectar por Wi-Fi (con el cable puesto)", async () => { try { await adb.ConectarWifi(Serie); } finally { await Buscar(); } });
        Boton("Desactivar Wi-Fi", async () => { try { await adb.DesactivarWifi(Serie); } finally { await Buscar(); } });
        Boton("Ver y controlar pantalla", () => Sesion("pantalla", "--window-title=Puente Moto - Pantalla"));
        Boton("Usar como cámara", () => Sesion("camara", "--video-source=camera", "--camera-facing=front", "--camera-size=1280x720", "--no-audio", "--window-title=Puente Moto - Camara"));
        Boton("Detener pantalla y cámara", () => { scrcpy.DetenerTipo("pantalla"); scrcpy.DetenerTipo("camara"); return Task.CompletedTask; });
        panel.Controls.Add(apps);
        Boton("Cargar mis apps", async () =>
        {
            var lista = await adb.Apps(Serie);
            apps.Items.Clear();
            apps.Items.AddRange([.. lista]);
            if (lista.Count > 0) apps.SelectedIndex = 0;
        });
        Boton("Abrir app en ventana aparte", () =>
        {
            var app = apps.SelectedItem as string ?? throw new InvalidOperationException("Primero cargá las apps y elegí una.");
            return Sesion("app-" + app, "--new-display=1280x720/160", "--start-app=" + app, "--no-audio", "--window-title=" + app);
        });
        Boton("Enviar archivos (o arrastralos acá)", async () =>
        {
            using var d = new OpenFileDialog { Multiselect = true };
            if (d.ShowDialog(this) == DialogResult.OK) await Enviar(d.FileNames);
        });
        panel.Controls.Add(registro);

        scrcpy.Mensaje += Anotar;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] r) await Seguro(() => Enviar(r)); };
        Shown += async (_, _) => await Seguro(Buscar);
        FormClosed += (_, _) => scrcpy.Dispose();
    }

    string Serie => (equipos.SelectedItem as Equipo)?.Serie ?? throw new InvalidOperationException("No hay celular. Conectalo y tocá Buscar celular.");

    void Boton(string texto, Func<Task> accion)
    {
        var b = new Button { Text = texto, Width = 300, Height = 34 };
        b.Click += async (_, _) => { b.Enabled = false; await Seguro(accion); b.Enabled = true; };
        panel.Controls.Add(b);
    }

    async Task Seguro(Func<Task> accion)
    {
        try { await accion(); }
        catch (Exception ex) { Anotar(ex.Message); }
    }

    void Anotar(string texto)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) { BeginInvoke(() => Anotar(texto)); return; }
        registro.AppendText(texto.Trim() + Environment.NewLine);
    }

    Task Sesion(string tipo, params string[] args)
    {
        scrcpy.Iniciar(tipo + ":" + Serie, Serie, args);
        return Task.CompletedTask;
    }

    async Task Buscar()
    {
        var anterior = (equipos.SelectedItem as Equipo)?.Serie;
        var todos = await adb.Equipos();
        equipos.Items.Clear();
        foreach (var e in todos)
            if (e.Listo) equipos.Items.Add(e);
            else Anotar($"{e.Serie}: {e.Estado} ({(e.Estado == "offline" ? "se cortó la conexión" : "revisá el permiso en el celular")})");
        var i = todos.Where(e => e.Listo).ToList().FindIndex(e => e.Serie == anterior);
        if (equipos.Items.Count > 0) equipos.SelectedIndex = Math.Max(i, 0);
        Anotar($"Celulares encontrados: {equipos.Items.Count}");
    }

    async Task Enviar(string[] rutas)
    {
        var serie = Serie;
        foreach (var ruta in rutas)
        {
            Anotar("Enviando " + Path.GetFileName(ruta) + "...");
            await adb.Enviar(serie, ruta);
            Anotar("Listo: quedó en Descargas.");
        }
    }
}
