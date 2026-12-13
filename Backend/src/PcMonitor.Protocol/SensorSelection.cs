using System.Text.Json;

namespace PcMonitor.Protocol;

/// <summary>
/// Los sensores que eligió el usuario en el asistente (sensors.json). El servidor manda solo estos al celular y el
/// editor solo ofrece estos. Sin archivo, o con un archivo roto, no se filtra nada.
/// </summary>
public sealed class SensorSelection
{
    public List<string> Ids { get; set; } = [];
    /// <summary>Nombres que le puso el usuario, por id de sensor. Reemplazan al nombre que trae el sensor.</summary>
    public Dictionary<string, string> Names { get; set; } = [];

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
        File.Move(tmp, path, true);
    }

    public static SensorSelection? Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<SensorSelection>(File.ReadAllText(path), JsonSerializerOptions.Web) : null; }
        catch (Exception e) when (e is IOException or JsonException) { return null; }
    }

    /// <summary>Deja solo los sensores elegidos; un hardware sin ninguno desaparece.</summary>
    public IReadOnlyList<HardwareDto> Apply(IReadOnlyList<HardwareDto> all)
    {
        var chosen = Ids.ToHashSet();
        return all.Select(h => h with
            {
                Sensors = h.Sensors.Where(s => chosen.Contains(s.Id) && s.Value is not null)
                    .Select(s => Names.TryGetValue(s.Id, out var alias) && alias.Length > 0 ? s with { Name = alias } : s).ToList(),
            })
            .Where(h => h.Sensors.Count > 0).ToList();
    }

    /// <summary>Junta los módulos de RAM en un solo grupo "Memoria RAM", en el lugar del primero: así sus sensores quedan juntos.</summary>
    public static IReadOnlyList<HardwareDto> MergeMemory(IReadOnlyList<HardwareDto> all)
    {
        var mem = all.Where(h => h.Kind == "memory").ToList();
        if (mem.Count == 0) return all;
        var merged = new HardwareDto(mem[0].Id, "Memoria RAM", "memory", mem.SelectMany(h => h.Sensors).ToList());
        var rest = all.Where(h => h.Kind != "memory").ToList();
        rest.Insert(all.ToList().FindIndex(h => h.Kind == "memory"), merged);
        return rest;
    }

    /// <summary>Un filtro que relee el archivo cuando cambia (al terminar el asistente) y no filtra mientras no exista.</summary>
    public static Func<IReadOnlyList<HardwareDto>, IReadOnlyList<HardwareDto>> Watch(string path)
    {
        SensorSelection? current = null; var seen = DateTime.MinValue;
        return all =>
        {
            var stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (stamp != seen) { seen = stamp; current = Load(path); }
            return MergeMemory(current?.Apply(all) ?? all);
        };
    }
}
