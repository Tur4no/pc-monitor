namespace PcMonitor.App;

/// <summary>Carpetas del programa. Instalado, el .exe queda afuera y todo lo demás en bin\; compilando, está todo junto.</summary>
static class AppFolders
{
    /// <summary>Donde están Datos, Instrumentos, Skins y Textos. Predeterminado y la APK van junto a los .dll (BaseDirectory).</summary>
    public static readonly string Root = Find(AppContext.BaseDirectory);

    static string Find(string baseDir)
    {
        var dir = Path.TrimEndingDirectorySeparator(baseDir);
        return Path.GetFileName(dir).Equals("bin", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(dir)! : dir;
    }
}
