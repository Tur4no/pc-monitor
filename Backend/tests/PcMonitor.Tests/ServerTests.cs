using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using PcMonitor.Protocol;
using PcMonitor.Sensors;
using PcMonitor.Server;

namespace PcMonitor.Tests;

public class ServerTests : IDisposable
{
    private sealed class Rig : IDisposable
    {
        private readonly MonitorServer _server;
        private readonly CancellationTokenSource _cts = new();
        private readonly Uri _url;

        public Rig(PairingStore store, string? layoutPath = null)
        {
            _server = new MonitorServer(
                store,
                () => [new HardwareDto("/cpu/0", "CPU", "cpu", [new SensorDto("/cpu/0/t", "Temp", "temperature", null, "°C")])],
                "PC-TEST",
                () => [],
                layoutPath: layoutPath);
            _server.Start(new IPEndPoint(IPAddress.Loopback, 0));
            _ = _server.RunAsync(_cts.Token);
            _url = new Uri($"wss://127.0.0.1:{_server.Port}/ws");
        }

        public string Fingerprint => _server.Fingerprint;
        public string Verification => _server.Verification;
        public int Port => _server.Port;

        /// <summary>Conecta, manda un mensaje y devuelve las primeras `replies` respuestas.</summary>
        public async Task<List<JsonElement>> Talk(string json, int replies)
        {
            using var ws = new ClientWebSocket();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            Phone.Pin(ws, _server.Fingerprint);
            await ws.ConnectAsync(_url, cts.Token);
            await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, cts.Token);
            var list = new List<JsonElement>();
            var buffer = new byte[65536];
            while (list.Count < replies)
            {
                var r = await ws.ReceiveAsync(buffer, cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
                list.Add(JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, r.Count)).RootElement.Clone());
            }
            return list;
        }

        public void Dispose()
        {
            _cts.Cancel();
            _server.Dispose();
        }
    }

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pcmon-{Guid.NewGuid():N}.json");
    private readonly List<Rig> _rigs = [];

    private Rig Start(PairingStore store, string? layoutPath = null) { var r = new Rig(store, layoutPath); _rigs.Add(r); return r; }

    public void Dispose()
    {
        foreach (var r in _rigs) r.Dispose();
        File.Delete(_file);
    }

    private static string Hello(string code, int v = 1) =>
        $$"""{"v":{{v}},"type":"hello","code":"{{code}}","deviceName":"Test"}""";

    private static string ErrorCode(List<JsonElement> m) =>
        m[0].GetProperty("type").GetString() == "error" ? m[0].GetProperty("code").GetString()! : "(no error)";

    [Fact]
    public async Task La_conexion_va_cifrada_y_la_huella_es_la_del_certificado()
    {
        var rig = Start(new PairingStore(_file));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using (var plain = new ClientWebSocket())
            await Assert.ThrowsAsync<WebSocketException>(() => plain.ConnectAsync(new Uri($"ws://127.0.0.1:{rig.Port}/ws"), cts.Token));
        using (var otra = new ClientWebSocket())
        {
            Phone.Pin(otra, new string('0', 64)); // el celular emparejado con otra PC
            await Assert.ThrowsAsync<WebSocketException>(() => otra.ConnectAsync(new Uri($"wss://127.0.0.1:{rig.Port}/ws"), cts.Token));
        }
        Assert.Equal(64, rig.Fingerprint.Length);
        Assert.Equal(rig.Fingerprint[..16], rig.Verification.Replace(" ", ""));
    }

    [Fact]
    public async Task Hello_con_codigo_valido_da_token_y_sensores_con_null_intacto()
    {
        var store = new PairingStore(_file);
        var m = await Start(store).Talk(Hello(store.NewCode()), 2);
        Assert.Equal("welcome", m[0].GetProperty("type").GetString());
        Assert.False(string.IsNullOrEmpty(m[0].GetProperty("token").GetString()));
        Assert.Equal("sensors", m[1].GetProperty("type").GetString());
        Assert.Equal(0, m[1].GetProperty("seq").GetInt64());
        Assert.Equal(JsonValueKind.Null, m[1].GetProperty("hardware")[0].GetProperty("sensors")[0].GetProperty("value").ValueKind);
    }

    [Fact]
    public async Task Con_layout_la_PC_lo_manda_tras_welcome_y_antes_de_los_sensores()
    {
        var layout = Path.Combine(Path.GetTempPath(), $"pcmon-layout-{Guid.NewGuid():N}.json");
        File.WriteAllText(layout, """{"theme":{"accent":"#4DD6B0"},"widgets":[{"type":"clock"}]}""");
        try
        {
            var store = new PairingStore(_file);
            var m = await Start(store, layout).Talk(Hello(store.NewCode()), 3);
            Assert.Equal(["welcome", "layout", "sensors"], m.Select(x => x.GetProperty("type").GetString()));
            Assert.Equal(1, m[1].GetProperty("v").GetInt32());
            Assert.Equal("clock", m[1].GetProperty("widgets")[0].GetProperty("type").GetString());
        }
        finally { File.Delete(layout); }
    }

    [Fact]
    public async Task Con_layout_roto_no_manda_layout_y_los_sensores_siguen()
    {
        var layout = Path.Combine(Path.GetTempPath(), $"pcmon-layout-{Guid.NewGuid():N}.json");
        File.WriteAllText(layout, "{ esto no es json");
        try
        {
            var store = new PairingStore(_file);
            var m = await Start(store, layout).Talk(Hello(store.NewCode()), 2);
            Assert.Equal(["welcome", "sensors"], m.Select(x => x.GetProperty("type").GetString()));
        }
        finally { File.Delete(layout); }
    }

    [Fact]
    public async Task Codigo_ya_usado_se_rechaza()
    {
        var store = new PairingStore(_file);
        var rig = Start(store);
        var code = store.NewCode();
        await rig.Talk(Hello(code), 1);
        Assert.Equal(ErrorCodes.CodeUsed, ErrorCode(await rig.Talk(Hello(code), 1)));
    }

    [Fact]
    public async Task Codigo_vencido_se_rechaza()
    {
        var now = DateTimeOffset.UtcNow;
        var store = new PairingStore(_file, () => now);
        var code = store.NewCode();
        now = now.AddSeconds(121);
        Assert.Equal(ErrorCodes.CodeExpired, ErrorCode(await Start(store).Talk(Hello(code), 1)));
    }

    [Fact]
    public async Task Codigo_inexistente_y_version_distinta_se_rechazan()
    {
        var store = new PairingStore(_file);
        var rig = Start(store);
        Assert.Equal(ErrorCodes.CodeInvalid, ErrorCode(await rig.Talk(Hello("000000"), 1)));
        Assert.Equal(ErrorCodes.VersionUnsupported, ErrorCode(await rig.Talk(Hello(store.NewCode(), v: 2), 1)));
    }

    [Fact]
    public async Task Resume_funciona_tras_reiniciar_y_un_token_falso_se_rechaza()
    {
        var store = new PairingStore(_file);
        var token = (await Start(store).Talk(Hello(store.NewCode()), 1))[0].GetProperty("token").GetString();

        var rig = Start(new PairingStore(_file)); // "reinicio": otra instancia leyendo el mismo archivo
        var ok = await rig.Talk($$"""{"v":1,"type":"resume","token":"{{token}}"}""", 2);
        Assert.Equal("welcome", ok[0].GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, ok[0].GetProperty("token").ValueKind);
        Assert.Equal("sensors", ok[1].GetProperty("type").GetString());

        Assert.Equal(ErrorCodes.TokenInvalid, ErrorCode(await rig.Talk("""{"v":1,"type":"resume","token":"falso"}""", 1)));
    }

    [Fact]
    public async Task Cinco_intentos_fallidos_bloquean_a_la_ip()
    {
        var store = new PairingStore(_file);
        var rig = Start(store);
        for (var i = 0; i < 5; i++) await rig.Talk(Hello("000000"), 1);
        Assert.Equal(ErrorCodes.RateLimited, ErrorCode(await rig.Talk(Hello(store.NewCode()), 1)));
    }

    [Fact]
    public void El_bloqueo_dura_60_segundos()
    {
        var now = DateTimeOffset.UtcNow;
        var limiter = new RateLimiter(() => now);
        var ip = IPAddress.Parse("192.168.1.50");
        for (var i = 0; i < 5; i++) limiter.Fail(ip);
        Assert.True(limiter.IsBlocked(ip));
        now = now.AddSeconds(61);
        Assert.False(limiter.IsBlocked(ip));
    }

    [Fact]
    public void Subred_acepta_la_propia_y_loopback_y_rechaza_el_resto()
    {
        (IPAddress, IPAddress)[] nets = [(IPAddress.Parse("192.168.1.20"), IPAddress.Parse("255.255.255.0"))];
        Assert.True(SubnetGuard.Allows(IPAddress.Parse("192.168.1.77"), nets));
        Assert.True(SubnetGuard.Allows(IPAddress.Parse("127.0.0.1"), nets));
        Assert.True(SubnetGuard.Allows(IPAddress.Parse("192.168.1.77").MapToIPv6(), nets));
        Assert.False(SubnetGuard.Allows(IPAddress.Parse("192.168.2.77"), nets));
        Assert.False(SubnetGuard.Allows(IPAddress.Parse("10.0.0.5"), nets));
        Assert.False(SubnetGuard.Allows(IPAddress.Parse("192.168.1.77"), []));
    }

    [Fact]
    public void Mapper_agrupa_por_hardware()
    {
        SensorSample S(string hw, string id) => new(hw, "n", "cpu", id, id, "load", 1.5, "%");
        var result = SensorMapper.ToHardware([S("/a", "1"), S("/b", "2"), S("/a", "3")]);
        Assert.Equal(2, result.Count);
        Assert.Equal(2, result.Single(h => h.Id == "/a").Sensors.Count);
    }
}

/// <summary>Lo que hace el celular: acepta solo el certificado con la huella que recibió por QR o USB.</summary>
internal static class Phone
{
    public static void Pin(ClientWebSocket ws, string fingerprint) =>
        ws.Options.RemoteCertificateValidationCallback = (_, cert, _, _) =>
            cert is not null && Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(cert.GetRawCertData())) == fingerprint;
}
