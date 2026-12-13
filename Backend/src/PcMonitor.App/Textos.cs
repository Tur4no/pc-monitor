namespace PcMonitor.App;

/// <summary>Los textos que vienen con el programa (cómo usar, licencias, privacidad), en una ventana de solo lectura.
/// Van como archivos al lado del .exe: se ven sin internet.</summary>
static class Textos
{
    public static void Show(IWin32Window owner, string title, params string[] files)
    {
        var text = string.Join("\n\n", files.Select(Read));
        using var form = new Form { Text = title, ClientSize = new Size(760, 560), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Padding = new Padding(16), KeyPreview = true };
        var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Text = text.ReplaceLineEndings("\r\n") };
        form.Controls.Add(box);
        form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) form.Close(); };
        Look.Apply(form);
        box.BackColor = Look.Paper;
        form.Shown += (_, _) => box.Select(0, 0);
        form.ShowDialog(owner);
    }

    static string Read(string file)
    {
        var path = Path.Combine(AppFolders.Root, "Textos", file);
        if (!File.Exists(path)) return $"Falta el archivo {file}. Volvé a instalar PC Monitor.";
        var text = File.ReadAllText(path);
        if (!file.EndsWith(".md")) return text;
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\[([^\]]+)\]\(([^)]+)\)", "$1: $2"); // enlaces
        // Lo justo para que un .md se lea como texto: sin numerales, sin la línea de separación de las tablas ni barras.
        return string.Join("\n", text.ReplaceLineEndings("\n").Split('\n')
            .Where(l => !l.StartsWith("|---"))
            .Select(l => l.StartsWith('|') ? l.Trim('|', ' ').Replace(" | ", "   ") : l.TrimStart('#', ' ')));
    }
}
