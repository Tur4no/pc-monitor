using PcMonitor.Server;

namespace PcMonitor.Tests;

public class ForgetTests
{
    [Fact]
    public void CerrarElServidorOlvidaCodigosYCelulares()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var store = new PairingStore(path);
        var token = store.Pair(store.NewCode(), "cel", null).Token!;
        var pending = store.NewCode();
        store.Forget();
        Assert.False(store.IsValidToken(token));
        Assert.Equal(PairResult.CodeInvalid, store.Pair(pending, "cel", null).Result);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task ElPuertoSeCierraYSeVuelveAAbrir()
    {
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start(); var port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port; free.Stop();
        using var server = new MonitorServer(new PairingStore(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())), () => [], "pc", () => []);
        for (var round = 0; round < 2; round++)
        {
            using var open = new CancellationTokenSource();
            server.Start(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port));
            var run = server.RunAsync(open.Token);
            using (var client = new System.Net.Sockets.TcpClient()) await client.ConnectAsync("127.0.0.1", port);
            open.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
            using var closed = new System.Net.Sockets.TcpClient();
            await Assert.ThrowsAnyAsync<System.Net.Sockets.SocketException>(() => closed.ConnectAsync("127.0.0.1", port));
        }
    }

    [Fact]
    public async Task AlCerrarElCelularRecibeElAviso()
    {
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start(); var port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port; free.Stop();
        var store = new PairingStore(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
        using var server = new MonitorServer(store, () => [], "pc", () => []);
        using var open = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        server.Start(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port));
        _ = server.RunAsync(open.Token);
        using var phone = new System.Net.WebSockets.ClientWebSocket();
        Phone.Pin(phone, server.Fingerprint);
        await phone.ConnectAsync(new Uri($"wss://127.0.0.1:{port}/ws"), open.Token);
        var hello = $$"""{"v":1,"type":"hello","code":"{{store.NewCode()}}","deviceName":"cel"}""";
        await phone.SendAsync(System.Text.Encoding.UTF8.GetBytes(hello), System.Net.WebSockets.WebSocketMessageType.Text, true, open.Token);
        var buffer = new byte[4096];
        async Task<string> Next() => System.Text.Encoding.UTF8.GetString(buffer, 0, (await phone.ReceiveAsync(new ArraySegment<byte>(buffer), open.Token)).Count);
        Assert.Contains("welcome", await Next());
        var bye = server.GoodbyeAsync();
        string got;
        do got = await Next(); while (got.Contains("\"sensors\""));
        Assert.Contains("server_closed", got);
        await phone.CloseOutputAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, null, open.Token);
        await bye.WaitAsync(TimeSpan.FromSeconds(5));
        open.Cancel();
    }
}
