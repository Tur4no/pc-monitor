using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace PcMonitor.App;

/// <summary>"Abrir con Windows": una tarea programada al iniciar sesión. Hace falta una tarea (no la carpeta Inicio)
/// porque el programa corre como administrador.</summary>
static class Autostart
{
    const string Name = "PC Monitor";

    public static bool IsOn => Schtasks($"/query /tn \"{Name}\"") == 0;

    public static bool Set(bool on)
    {
        if (!on) return Schtasks($"/delete /tn \"{Name}\" /f") == 0;
        // En la carpeta de datos y no en %TEMP%: nadie sin permisos debe poder cambiar la tarea antes de crearla.
        var xml = Path.Combine(AppFolders.Root, "Datos", "tarea.xml");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(xml)!);
            File.WriteAllText(xml, Xml(), Encoding.Unicode);
            return Schtasks($"/create /tn \"{Name}\" /xml \"{xml}\" /f") == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { try { File.Delete(xml); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    static string Xml()
    {
        var user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var args = Environment.GetCommandLineArgs();
        var adb = Array.IndexOf(args, "--adb");
        var arguments = "--tray" + (adb > 0 && adb + 1 < args.Length ? $" --adb \"{args[adb + 1]}\"" : "");
        // Sin límite de tiempo y también con batería: por defecto Windows cortaría el programa.
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><LogonTrigger><UserId>{user}</UserId></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(Environment.ProcessPath!)}</Command><Arguments>{SecurityElement.Escape(arguments)}</Arguments></Exec></Actions>
            </Task>
            """;
    }

    static int Schtasks(string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }
}
