using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace PcMonitor.Protocol;

/// <summary>El celular guarda los instrumentos: la PC le manda solo los que no tiene o cambiaron.</summary>
public static class ModelCache
{
    /// <summary>Agrega `modelIds` (nombre → huella) con todos y deja en `models` solo los desconocidos. Devuelve cuántos van y cuántos hay.</summary>
    public static (int Sent, int Total) Trim(JsonObject layout, HashSet<string> known)
    {
        if (layout["models"] is not JsonObject models) return (0, 0);
        var ids = new JsonObject();
        var total = models.Count;
        foreach (var (name, model) in models.ToList())
        {
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(model?.ToJsonString() ?? "")))[..16];
            ids[name] = id;
            if (!known.Add(id)) models.Remove(name);
        }
        layout["modelIds"] = ids;
        return (models.Count, total);
    }
}
