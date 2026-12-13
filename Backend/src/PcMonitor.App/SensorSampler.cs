using PcMonitor.Protocol;

namespace PcMonitor.App;

/// <summary>
/// Lee el hardware cada segundo en un hilo de fondo y guarda la última muestra. Leer sensores puede tardar y, en la
/// ventana, esa espera se notaba como tirones. La UI y el servidor solo leen <see cref="Latest"/>.
/// </summary>
sealed class SensorSampler : IDisposable
{
    readonly Func<IReadOnlyList<HardwareDto>> _read;
    readonly Thread _thread;
    volatile IReadOnlyList<HardwareDto> _latest;
    volatile bool _stop;

    public SensorSampler(Func<IReadOnlyList<HardwareDto>> read)
    {
        _read = read;
        _latest = read(); // la primera muestra antes de arrancar, para que nadie vea una lista vacía
        _thread = new Thread(Loop) { IsBackground = true, Name = "sensores" };
        _thread.Start();
    }

    /// <summary>Pedirla mantiene viva la lectura; sin pedidos (ni celular ni editor a la vista) el hardware no se toca.</summary>
    public IReadOnlyList<HardwareDto> Latest { get { Interlocked.Exchange(ref _asked, Environment.TickCount64); return _latest; } }
    long _asked;

    void Loop()
    {
        while (!_stop)
        {
            Thread.Sleep(1000);
            if (Environment.TickCount64 - Interlocked.Read(ref _asked) > 3000) continue;
            try { _latest = _read(); }
            catch (Exception e) { Console.WriteLine($"Sensores: no pude leer ({e.Message}); sigo con la última muestra."); }
        }
    }

    public void Dispose() => _stop = true;
}
