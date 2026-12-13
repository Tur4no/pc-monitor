using System.Diagnostics;
using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// Conexión por cable a pedido: el botón "Conexión por USB" hace `adb reverse` y abre la app en cada celular
/// conectado con un código nuevo (ver Docs\Protocolo.md §3.2). Un cable recién enchufado no hace nada solo; a los que ya
/// se conectaron con el botón se les repone el enlace si el USB se corta un instante (<see cref="Restore"/>).
/// </summary>
sealed class AdbUsb(string adb, string fingerprint)
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _paired = new(); // los del botón, en esta sesión

    /// <summary>Ruta elegida desde la ventana (botón "Elegir adb.exe").</summary>
    public static readonly string SavedPath = Path.Combine(AppFolders.Root, "Datos", "adb.txt");

    public static string? FindAdb(string? explicitPath = null)
    {
        // El proceso elevado no hereda las variables de la consola: la ruta también se puede dar con `--adb <ruta>`.
        if (explicitPath is not null && File.Exists(explicitPath)) return explicitPath;
        if (File.Exists(SavedPath) && File.ReadAllText(SavedPath).Trim() is var saved && File.Exists(saved)) return saved;
        var roots = new[] { Environment.GetEnvironmentVariable("ANDROID_HOME"), Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk") };
        foreach (var r in roots.Where(r => !string.IsNullOrEmpty(r)))
            if (File.Exists(Path.Combine(r!, "platform-tools", "adb.exe"))) return Path.Combine(r!, "platform-tools", "adb.exe");
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (d.Length > 0 && File.Exists(Path.Combine(d, "adb.exe"))) return Path.Combine(d, "adb.exe");
        return null;
    }

    /// <summary>Botón "Conexión por USB": abre la app en los celulares conectados por cable con este código. Devuelve cuántos encontró.</summary>
    public Task<int> PairNowAsync(string code) => Task.Run(() =>
    {
        var now = Connected();
        foreach (var s in now) { _paired[s] = true; Pair(s, code); }
        return now.Count;
    });

    /// <summary>Al reiniciarse el USB se pierde el `adb reverse` y el celular reintenta para siempre: se repone,
    /// y la app reconecta sola con su token.</summary>
    public void Restore()
    {
        if (_paired.IsEmpty) return;
        foreach (var s in Connected().Where(_paired.ContainsKey))
            if (!Run($"-s {s} reverse --list").Contains($"tcp:{Wire.Port}"))
            {
                var output = Run($"-s {s} reverse tcp:{Wire.Port} tcp:{Wire.Port}");
                Console.WriteLine($"{DateTime.Now:HH:mm:ss} USB: se cortó el enlace con {s}; {(output.Contains("error") ? "no pude reponerlo: " + output.Trim() : "repuesto")}.");
            }
    }

    /// <summary>Con el servidor cerrado ya no hay enlace que cuidar.</summary>
    public void Forget() => _paired.Clear();

    /// <summary>Botón "Instalar APK por USB": instala (o actualiza) la app en los celulares conectados por cable.</summary>
    public Task<string> InstallAsync(string apk) => Task.Run(() =>
    {
        if (!File.Exists(apk)) return "Falta PcMonitor.apk al lado del programa.";
        var phones = Connected();
        if (phones.Count == 0) return "No veo ningún celular conectado por cable. Activá la depuración USB y aceptá el permiso.";
        var errors = phones.Select(s => Run($"-s {s} install -r \"{apk}\"", 120_000)).Where(o => !o.Contains("Success")).ToList();
        return errors.Count == 0 ? "Aplicación instalada en el celular." : $"No pude instalar: {errors[0].Trim()}";
    });

    /// <summary>Solo cable: se ignoran los que ya están por Wi-Fi (ip:puerto) y los que piden autorización ("unauthorized").</summary>
    List<string> Connected() => Run("devices").Split('\n').Select(l => l.Split('\t')).Where(p => p.Length == 2 && p[1].Trim() == "device" && !p[0].Contains(':'))
        .Select(p => p[0]).Distinct().ToList();

    void Pair(string serial, string code)
    {
        Console.WriteLine($"USB: celular {serial}, abriendo la app…");
        var rev = Run($"-s {serial} reverse tcp:{Wire.Port} tcp:{Wire.Port}");
        // El código viaja una sola vez por la línea de comandos local y vence a los 120 s.
        var start = Run($"-s {serial} shell am start -n io.github.tur4no.pcmonitor/.MainActivity --es host 127.0.0.1 --ei port {Wire.Port} --es code {code} --es fp {fingerprint}");
        Console.WriteLine(start.Contains("Error") ? $"USB: no pude abrir la app ({start.Trim()}). ¿Está instalada?" : "USB: app abierta en el celular.");
        if (rev.Contains("error")) Console.WriteLine($"USB: adb reverse falló: {rev.Trim()}");
    }

    string Run(string args, int ms = 8000)
    {
        using var p = Process.Start(new ProcessStartInfo(adb, args) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true })!;
        var output = p.StandardOutput.ReadToEndAsync(); var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(ms)) p.Kill(); // al matarlo se cierran las salidas y las lecturas terminan
        return output.Result + error.Result;
    }
}
