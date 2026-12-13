using System.Diagnostics;
using System.Text;
using PcMonitor.Protocol;
using PcMonitor.Sensors;
using PcMonitor.Server;

// Uso: PcMonitor                  ventana con el QR y el editor, y servidor para el celular (puerto 8787)
//      PcMonitor --tray           igual, pero escondido junto al reloj (así abre con Windows)
//      PcMonitor --dump [archivo] guarda la lista de sensores (por defecto en Datos\sensores.txt) y sale
//      --adb <ruta>               dónde está adb.exe, si no está en ANDROID_HOME ni en PATH
// Corre siempre como administrador (app.manifest): los sensores usan un driver de bajo nivel.

// Sin consola, un error al arrancar no se vería: se muestra en un cuadro.
AppDomain.CurrentDomain.UnhandledException += (_, e) => MessageBox.Show(((Exception)e.ExceptionObject).Message, "PC Monitor", MessageBoxButtons.OK, MessageBoxIcon.Error);
var dataDir = Path.Combine(PcMonitor.App.AppFolders.Root, "Datos"); // todo lo nuestro vive en la carpeta del programa

if (args.Length > 0 && args[0] == "--dump")
{
    using var once = new HardwareReader();
    once.Read(); // la primera lectura deja en null las cargas; la segunda ya trae datos
    await Task.Delay(1000);
    var file = args.Length > 1 ? args[1] : Path.Combine(dataDir, "sensores.txt");
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
    File.WriteAllText(file, Format(once.Read()), Encoding.UTF8);
    return 0;
}

// Una sola copia abierta: abrirlo de nuevo muestra la ventana que ya estaba.
using var running = new Mutex(false, "PcMonitor.Running"); // el instalador la busca para pedir que se cierre
using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "PcMonitor.Show", out var first);
if (!first) { show.Set(); return 0; }

using var reader = new HardwareReader();
EnsureFirewallRule();
PcMonitor.App.MainWindow.SeedFactoryLayout(dataDir);
var pairingPath = Path.Combine(dataDir, "pairing.json");
var store = new PairingStore(pairingPath);
// Los sensores se leen en un hilo propio: la ventana y el servidor usan la última muestra y nunca esperan al hardware.
using var sampler = new PcMonitor.App.SensorSampler(() => { lock (reader) return SensorMapper.ToHardware(reader.Read()); });
IReadOnlyList<HardwareDto> ReadAll() => sampler.Latest;
var chosen = SensorSelection.Watch(Path.Combine(dataDir, "sensors.json")); // al celular solo van los sensores que eligió el asistente
using var server = new MonitorServer(store, () => chosen(ReadAll()), Environment.MachineName, SubnetGuard.RealInterfaces,
    layoutPath: Path.Combine(dataDir, "layout.json"));
using var stop = new CancellationTokenSource();
// El puerto queda cerrado hasta que se genera un QR o se conecta por USB; se cierra con "Cerrar servidor" o al salir.
PcMonitor.App.AdbUsb? usb = null; // se crea más abajo; cerrar el puerto también lo limpia
var listening = 0;
CancellationTokenSource? open = null;
void OpenPort()
{
    if (Interlocked.Exchange(ref listening, 1) == 1) return;
    server.Start(new System.Net.IPEndPoint(System.Net.IPAddress.Any, Wire.Port));
    Console.WriteLine($"Puerto {Wire.Port} abierto. IP de la PC: {string.Join(", ", SubnetGuard.RealInterfaces().Select(n => n.Address))}");
    open = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
    _ = server.RunAsync(open.Token);
}
// Cerrar servidor: corta al celular, cierra el puerto y borra las claves (hay que emparejar de nuevo).
void ClosePort()
{
    if (Interlocked.Exchange(ref listening, 0) == 0) return;
    server.GoodbyeAsync().Wait(2000); // el celular vuelve a la pantalla principal
    open!.Cancel();
    store.Forget();
    usb?.Forget();
    Console.WriteLine($"Puerto {Wire.Port} cerrado.");
}
var ownIp = SubnetGuard.RealInterfaces().First().Address.ToString();
// Arrastrar y soltar exige un hilo STA; el Main async es MTA, así que toda la ventana corre en su propio hilo.
var adbArg = Array.IndexOf(args, "--adb");
var explicitAdb = adbArg >= 0 && adbArg + 1 < args.Length ? args[adbArg + 1] : null;
// Se busca cada vez que falta: se puede instalar o elegir con el programa ya abierto.
PcMonitor.App.AdbUsb? Usb()
{
    if (usb is null && PcMonitor.App.AdbUsb.FindAdb(explicitAdb) is { } adb) usb = new PcMonitor.App.AdbUsb(adb, server.Fingerprint);
    return usb;
}
Usb();
_ = Task.Run(async () =>
{
    while (!stop.IsCancellationRequested)
    {
        await Task.Delay(3000);
        if (listening != 1 || server.HasClient) continue; // conectado: no se lanza adb
        try { usb?.Restore(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Console.WriteLine($"USB: {e.Message}"); }
    }
});
// La ventana llama a estas dos solo si Usb() encontró adb.
Func<string, Task<int>> pairCable = code => { OpenPort(); return Usb()!.PairNowAsync(code); };
Func<Task<string>> installApk = () => Usb()!.InstallAsync(Path.Combine(AppContext.BaseDirectory, "PcMonitor.apk"));
var ui = new Thread(() => { Application.EnableVisualStyles(); PcMonitor.App.MainWindow.Run(dataDir, args.Contains("--tray"), show, () => new PcMonitor.App.MainWindow(ownIp, server.Fingerprint, server.Verification, store.NewCode, dataDir, ReadAll, stop.Cancel, pairCable, OpenPort, ClosePort, () => listening == 1, installApk, () => Usb() is not null)); });
ui.SetApartmentState(ApartmentState.STA); ui.IsBackground = true; ui.Start();
try { await Task.Delay(Timeout.Infinite, stop.Token); }
catch (OperationCanceledException) { }
finally { PairingStore.Wipe(pairingPath); } // al cerrar, todos los celulares quedan desemparejados: hay que escanear el QR de nuevo
return 0;

// Regla de entrada solo para la subred local; la crea la primera vez que corre el programa.
static void EnsureFirewallRule()
{
    const string name = "PC Monitor";
    if (Netsh($"advfirewall firewall show rule name=\"{name}\"") == 0) return;
    Netsh($"advfirewall firewall add rule name=\"{name}\" dir=in action=allow protocol=TCP localport={Wire.Port} remoteip=localsubnet profile=any");
}

static int Netsh(string arguments)
{
    using var p = Process.Start(new ProcessStartInfo("netsh", arguments) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
    p.StandardOutput.ReadToEnd();
    p.WaitForExit();
    return p.ExitCode;
}

static string Format(IReadOnlyList<SensorSample> samples)
{
    var sb = new StringBuilder();
    foreach (var hw in samples.GroupBy(s => (s.HardwareKind, s.HardwareName)))
    {
        sb.AppendLine($"== {hw.Key.HardwareKind}: {hw.Key.HardwareName}");
        foreach (var s in hw)
            sb.AppendLine($"   {s.SensorKind,-11} {s.SensorName,-28} {(s.Value is { } v ? $"{v:0.##} {s.Unit}" : "sin dato")}");
    }
    return sb.ToString();
}
