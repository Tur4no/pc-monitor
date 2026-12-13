using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PcMonitor.Protocol;

namespace PcMonitor.Server;

/// <summary>Servidor WebSocket de la PC: autentica al celular (código o token) y le manda los sensores cada segundo.</summary>
public sealed class MonitorServer : IDisposable
{
    public const int IntervalMs = 1000;
    private static readonly TimeSpan AuthTimeout = TimeSpan.FromSeconds(10);

    private TcpListener? _tcp;
    private readonly X509Certificate2 _cert = CreateCertificate(); // uno nuevo en cada arranque: no se guarda
    private readonly PairingStore _store;
    private readonly RateLimiter _limiter;
    private readonly Func<IReadOnlyList<HardwareDto>> _readSensors;
    private readonly Func<IEnumerable<(IPAddress Address, IPAddress Mask)>> _localNetworks;
    private readonly string _pcName;
    private readonly string? _layoutPath; // layout.json: el diseño de pantalla que la PC le manda al celular
    private CancellationTokenSource? _active; // un solo celular a la vez: el nuevo reemplaza al anterior
    private CancellationTokenSource _bye = new(); // se cancela al cerrar el servidor desde la ventana
    private TaskCompletionSource? _saidBye;

    public MonitorServer(
        PairingStore store,
        Func<IReadOnlyList<HardwareDto>> readSensors,
        string pcName,
        Func<IEnumerable<(IPAddress Address, IPAddress Mask)>> localNetworks,
        RateLimiter? limiter = null,
        string? layoutPath = null)
    {
        _layoutPath = layoutPath;
        _store = store;
        _readSensors = readSensors;
        _pcName = pcName;
        _localNetworks = localNetworks;
        _limiter = limiter ?? new RateLimiter();
    }

    public bool HasClient => _active is not null;

    /// <summary>Huella SHA-256 (hex) del certificado. Viaja en el QR y por USB: el celular solo acepta esta PC.</summary>
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(_cert.RawData));

    /// <summary>Los primeros 64 bits de la huella, para compararlos a ojo cuando se escribe la IP a mano.</summary>
    public string Verification => string.Join(' ', Fingerprint[..16].Chunk(4).Select(c => new string(c)));

    public int Port => ((IPEndPoint)_tcp!.LocalEndpoint).Port;

    /// <summary>IPAddress.Any y el puerto 8787, o Loopback y 0 (cualquiera libre) en las pruebas. Se puede volver a abrir después de cerrar.</summary>
    public void Start(IPEndPoint at)
    {
        _bye = new();
        var tcp = new TcpListener(at);
        tcp.Start();
        _tcp = tcp;
    }

    // Sin persistir la clave privada: Windows la guarda en un contenedor temporal que se borra con el certificado.
    private static X509Certificate2 CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=PC Monitor", key, HashAlgorithmName.SHA256);
        using var self = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        return X509CertificateLoader.LoadPkcs12(self.Export(X509ContentType.Pfx), null);
    }

    /// <summary>Le avisa al celular conectado que el servidor se cierra, para que vuelva a la pantalla principal.</summary>
    public Task GoodbyeAsync()
    {
        var said = _active is null ? null : new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _saidBye = said;
        _bye.Cancel();
        return said?.Task ?? Task.CompletedTask;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var tcp = _tcp!;
        using var stopOnCancel = ct.Register(tcp.Stop);
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await tcp.AcceptTcpClientAsync(ct); }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException) { break; }
            _ = Task.Run(() => HandleAsync(client, ct), ct);
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using var owned = client;
        try
        {
            var ip = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
            await using var tls = new SslStream(client.GetStream());
            using (var opening = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                opening.CancelAfter(AuthTimeout);
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _cert }, opening.Token);
                if (!await UpgradeAsync(tls, opening.Token)) return;
            }
            // shortcut: el keep-alive nativo detecta cortes por los envíos fallidos; no hay corte activo a los 30 s sin pong.
            using var ws = WebSocket.CreateFromStream(tls, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(10) });
            await SessionAsync(ws, ip, ct);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or AuthenticationException or SocketException or ObjectDisposedException) { }
    }

    /// <summary>El pedido HTTP que abre el WebSocket. Se lee de a un byte para no consumir nada de lo que viene después.</summary>
    private static async Task<bool> UpgradeAsync(Stream stream, CancellationToken ct)
    {
        var head = new StringBuilder();
        var one = new byte[1];
        while (head.Length < 4096 && !(head.Length >= 4 && head.ToString(head.Length - 4, 4) == "\r\n\r\n"))
        {
            if (await stream.ReadAsync(one, ct) == 0) return false;
            head.Append((char)one[0]);
        }
        var lines = head.ToString().Split("\r\n");
        var key = lines.FirstOrDefault(l => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))?[18..].Trim();
        var ok = key is { Length: > 0 } && lines[0] == "GET /ws HTTP/1.1";
        var reply = ok
            ? "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " +
              Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))) + "\r\n\r\n"
            : "HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(reply), ct);
        return ok;
    }

    private async Task SessionAsync(WebSocket ws, IPAddress ip, CancellationToken ct)
    {
        if (!SubnetGuard.Allows(ip, _localNetworks())) { await FailAsync(ws, ErrorCodes.SubnetRejected, "La IP está fuera de la subred de la PC."); return; }
        if (_limiter.IsBlocked(ip)) { await FailAsync(ws, ErrorCodes.RateLimited, "Demasiados intentos. Esperá un minuto."); return; }

        // Sin hello ni resume válido en 10 s se cierra, sin mandar ningún dato.
        string? text;
        using (var auth = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            auth.CancelAfter(AuthTimeout);
            try { text = await ReceiveTextAsync(ws, auth.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await ws.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "auth timeout", CancellationToken.None);
                return;
            }
        }

        var msg = text is null ? null : Wire.ParseClient(text);
        if (msg is null) { _limiter.Fail(ip); await FailAsync(ws, ErrorCodes.CodeInvalid, "Mensaje inválido."); return; }
        if (msg.V != Wire.Version) { await FailAsync(ws, ErrorCodes.VersionUnsupported, "Versión de protocolo no soportada."); return; }

        string? newToken = null;
        if (msg.Type == "hello")
        {
            var (result, token) = _store.Pair(msg.Code ?? "", msg.DeviceName ?? "Android", msg.Ssid);
            if (result != PairResult.Ok)
            {
                _limiter.Fail(ip);
                var (code, message) = result switch
                {
                    PairResult.CodeExpired => (ErrorCodes.CodeExpired, "El código venció."),
                    PairResult.CodeUsed => (ErrorCodes.CodeUsed, "El código ya se usó."),
                    _ => (ErrorCodes.CodeInvalid, "El código no existe."),
                };
                await FailAsync(ws, code, message);
                return;
            }
            newToken = token;
        }
        else if (msg.Type == "resume")
        {
            if (msg.Token is null || !_store.IsValidToken(msg.Token))
            {
                _limiter.Fail(ip);
                await FailAsync(ws, ErrorCodes.TokenInvalid, "El token no es válido.");
                return;
            }
        }
        else
        {
            _limiter.Fail(ip);
            await FailAsync(ws, ErrorCodes.CodeInvalid, "Se esperaba hello o resume.");
            return;
        }

        _limiter.Success(ip);
        using var mine = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Interlocked.Exchange(ref _active, mine)?.Cancel();
        var why = "se cortó el envío";
        Log($"celular conectado ({msg.Type})");
        try
        {
            await SendAsync(ws, new Welcome(newToken, _pcName, IntervalMs), mine.Token);
            why = await StreamAsync(ws, msg.Have?.ToHashSet(), mine.Token);
        }
        catch (Exception e)
        {
            why = mine.IsCancellationRequested ? "entró otra conexión o se cerró el servidor" : e.Message;
            throw;
        }
        finally
        {
            Log($"celular desconectado: {why}");
            Interlocked.CompareExchange(ref _active, null, mine);
        }
    }

    private static void Log(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {text}");

    private async Task<string> StreamAsync(WebSocket ws, HashSet<string>? known, CancellationToken ct)
    {
        var closed = DrainAsync(ws, ct);
        var bye = _bye.Token;
        using var tick = CancellationTokenSource.CreateLinkedTokenSource(ct, bye);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(IntervalMs));
        long seq = 0;
        var seen = default(DateTime);
        do
        {
            // El diseño sale al conectar y cada vez que se guarda el archivo; los sensores siguen cada segundo.
            if (_layoutPath is not null && File.GetLastWriteTimeUtc(_layoutPath) is var stamp && stamp != seen)
            {
                seen = stamp;
                if (LoadLayout() is { } layout)
                {
                    if (known is not null) // un celular que no dice qué tiene recibe todo
                    {
                        var (sent, total) = ModelCache.Trim(layout, known);
                        Log($"diseño enviado: {sent} instrumentos nuevos de {total}");
                    }
                    await SendAsync(ws, layout, ct);
                }
            }
            await SendAsync(ws, new SensorsMessage(seq++, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), _readSensors()), ct);
        }
        while (!closed.IsCompleted && !bye.IsCancellationRequested && await NextTickAsync(timer, tick.Token, ct));
        if (bye.IsCancellationRequested && !closed.IsCompleted)
        {
            await SendAsync(ws, new ErrorMessage(ErrorCodes.ServerClosed, "La PC cerró el servidor."), ct);
            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
            await Task.WhenAny(closed, Task.Delay(1000, ct)); // deja que el celular lo lea antes de cortar
            _saidBye?.TrySetResult();
            return "se cerró el servidor";
        }
        return closed.IsCompleted ? await closed : "se detuvo el envío";
    }

    /// <summary>false si lo que cortó la espera fue el cierre del servidor desde la ventana.</summary>
    private static async Task<bool> NextTickAsync(PeriodicTimer timer, CancellationToken tick, CancellationToken session)
    {
        try { return await timer.WaitForNextTickAsync(tick); }
        catch (OperationCanceledException) when (!session.IsCancellationRequested) { return false; }
    }

    /// <summary>El archivo trae `theme` y `widgets`; el servidor le suma `v` y `type`. Un archivo ausente o roto no manda nada.</summary>
    private JsonObject? LoadLayout()
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(_layoutPath!)) is not JsonObject node) return null;
            node["v"] = Wire.Version;
            node["type"] = "layout";
            return node;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Console.WriteLine($"layout.json no se pudo leer: {e.Message}");
            return null;
        }
    }

    /// <summary>Lee hasta que el celular cierra; lo que mande después de autenticar se ignora.</summary>
    private static async Task<string> DrainAsync(WebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[256];
        try
        {
            while (ws.State == WebSocketState.Open)
                if ((await ws.ReceiveAsync(buffer, ct)).MessageType == WebSocketMessageType.Close) return "el celular cerró la conexión";
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { return e.Message; }
        return "la conexión dejó de estar abierta";
    }

    // shortcut: un hello/resume cabe en 4 KB y llega en un solo marco; uno fragmentado se rechaza.
    private static async Task<string?> ReceiveTextAsync(WebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[4096];
        var r = await ws.ReceiveAsync(buffer, ct);
        return r.MessageType == WebSocketMessageType.Text && r.EndOfMessage ? Encoding.UTF8.GetString(buffer, 0, r.Count) : null;
    }

    private static Task SendAsync(WebSocket ws, object message, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(Wire.ToJson(message)), WebSocketMessageType.Text, true, ct);

    private static async Task FailAsync(WebSocket ws, string code, string message)
    {
        await SendAsync(ws, new ErrorMessage(code, message), CancellationToken.None);
        await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        // Se lee lo que el cliente ya mandó y se espera su cierre: cerrar con datos sin leer hace que TCP resetee
        // la conexión y el cliente pierda el error antes de leerlo.
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var junk = new byte[4096];
        try { while ((await ws.ReceiveAsync(junk, wait.Token)).MessageType != WebSocketMessageType.Close) { } }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
    }

    public void Dispose()
    {
        _tcp?.Stop();
        _cert.Dispose();
    }
}
