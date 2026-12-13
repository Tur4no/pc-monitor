using System.Security.Cryptography;
using System.Text.Json;

namespace PcMonitor.Server;

public enum PairResult { Ok, CodeInvalid, CodeExpired, CodeUsed }

/// <summary>Códigos de un solo uso (120 s) y tokens de sesión. Del token solo se guarda el hash SHA-256.</summary>
public sealed class PairingStore
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(120);

    public sealed record Device(byte[] Hash, string Name, string? Ssid, DateTimeOffset PairedAt);

    private readonly string _path;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _gate = new();
    private readonly Dictionary<string, (DateTimeOffset Expires, bool Used)> _codes = new();
    private readonly List<Device> _devices;

    public PairingStore(string path, Func<DateTimeOffset>? clock = null)
    {
        _path = path;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
        _devices = File.Exists(path)
            ? JsonSerializer.Deserialize<List<Device>>(File.ReadAllText(path)) ?? []
            : [];
    }

    public string NewCode()
    {
        lock (_gate)
        {
            foreach (var old in _codes.Where(c => c.Value.Expires < _now() - TimeSpan.FromMinutes(10)).Select(c => c.Key).ToList())
                _codes.Remove(old);
            string code;
            do code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            while (_codes.ContainsKey(code));
            _codes[code] = (_now() + CodeLifetime, false);
            return code;
        }
    }

    public (PairResult Result, string? Token) Pair(string code, string deviceName, string? ssid)
    {
        lock (_gate)
        {
            if (!_codes.TryGetValue(code, out var c)) return (PairResult.CodeInvalid, null);
            if (c.Used) return (PairResult.CodeUsed, null);
            if (_now() > c.Expires) return (PairResult.CodeExpired, null);
            _codes[code] = (c.Expires, true);
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            _devices.Add(new Device(Hash(token), deviceName, ssid, _now()));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_devices));
            return (PairResult.Ok, token);
        }
    }

    public bool IsValidToken(string token)
    {
        var hash = Hash(token);
        lock (_gate)
        {
            var found = false;
            foreach (var d in _devices) found |= CryptographicOperations.FixedTimeEquals(hash, d.Hash); // sin cortocircuito
            return found;
        }
    }

    /// <summary>Olvida códigos y celulares, en memoria y en disco: para volver hay que emparejar de nuevo.</summary>
    public void Forget()
    {
        lock (_gate) { _codes.Clear(); _devices.Clear(); Wipe(_path); }
    }

    /// <summary>Borra los celulares emparejados del disco: al cerrar la PC no queda ninguna clave guardada.</summary>
    public static void Wipe(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { } // ya no existe o está en uso: no hay nada más que hacer al cerrar
        catch (UnauthorizedAccessException) { }
    }

    private static byte[] Hash(string token) => SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
}
