using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PcMonitor.Server;

/// <summary>5 intentos fallidos desde una IP la bloquean 60 s.</summary>
public sealed class RateLimiter
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan BlockTime = TimeSpan.FromSeconds(60);
    private readonly Func<DateTimeOffset> _now;
    private readonly object _gate = new();
    private readonly Dictionary<IPAddress, (int Fails, DateTimeOffset BlockedUntil)> _state = new();

    public RateLimiter(Func<DateTimeOffset>? clock = null) => _now = clock ?? (() => DateTimeOffset.UtcNow);

    public bool IsBlocked(IPAddress ip)
    {
        lock (_gate) return _state.TryGetValue(ip, out var s) && s.BlockedUntil > _now();
    }

    public void Fail(IPAddress ip)
    {
        lock (_gate)
        {
            _state.TryGetValue(ip, out var s);
            var fails = s.Fails + 1;
            _state[ip] = fails >= MaxFailures ? (0, _now() + BlockTime) : (fails, s.BlockedUntil);
        }
    }

    public void Success(IPAddress ip)
    {
        lock (_gate) _state.Remove(ip);
    }
}

public static class SubnetGuard
{
    /// <summary>Loopback (USB con adb reverse) pasa; el resto debe estar en alguna de las subredes locales.</summary>
    public static bool Allows(IPAddress remote, IEnumerable<(IPAddress Address, IPAddress Mask)> locals)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (IPAddress.IsLoopback(remote)) return true;
        var r = remote.GetAddressBytes();
        foreach (var (address, mask) in locals)
        {
            var a = address.GetAddressBytes();
            var m = mask.GetAddressBytes();
            if (a.Length == r.Length && Enumerable.Range(0, r.Length).All(i => (r[i] & m[i]) == (a[i] & m[i])))
                return true;
        }
        return false;
    }

    /// <summary>Interfaces reales: Ethernet o Wi-Fi, activas, con puerta de enlace IPv4; se ignoran VPN, Hyper-V, Docker, etc.</summary>
    public static IEnumerable<(IPAddress Address, IPAddress Mask)> RealInterfaces()
    {
        string[] virtualNames = ["virtual", "hyper-v", "vpn", "vmware", "tap", "docker", "wsl"];
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)) continue;
            if (virtualNames.Any(v => nic.Description.Contains(v, StringComparison.OrdinalIgnoreCase))) continue;
            var props = nic.GetIPProperties();
            if (!props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
            foreach (var u in props.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork))
                yield return (u.Address, u.IPv4Mask);
        }
    }
}
