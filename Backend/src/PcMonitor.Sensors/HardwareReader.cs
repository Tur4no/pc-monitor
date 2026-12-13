using LibreHardwareMonitor.Hardware;

namespace PcMonitor.Sensors;

/// <summary>Lee los sensores de la PC con LibreHardwareMonitorLib. Requiere administrador.</summary>
public sealed class HardwareReader : IDisposable
{
    private readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true,
        IsMotherboardEnabled = true,
        IsStorageEnabled = true,
    };

    public HardwareReader() => _computer.Open();

    public IReadOnlyList<SensorSample> Read()
    {
        var samples = new List<SensorSample>();
        foreach (var hw in _computer.Hardware) Collect(hw, samples);
        return samples;
    }

    private static void Collect(IHardware hw, List<SensorSample> into)
    {
        hw.Update();
        var kind = HardwareKind(hw.HardwareType);
        if (kind is not null)
        {
            foreach (var s in hw.Sensors)
            {
                if (SensorSample.Normalize(s.SensorType.ToString(), s.Value) is not { } n) continue;
                into.Add(new SensorSample(hw.Identifier.ToString(), hw.Name, kind,
                    s.Identifier.ToString(), s.Name, n.Kind, n.Value, n.Unit));
            }
        }
        foreach (var sub in hw.SubHardware) Collect(sub, into);
    }

    // Los chips de la placa (SuperIO, controlador embebido) cuelgan de la placa y cuentan como "motherboard".
    private static string? HardwareKind(HardwareType t) => t switch
    {
        HardwareType.Cpu => "cpu",
        HardwareType.Memory => "memory",
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "gpu",
        HardwareType.Storage => "storage",
        HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.EmbeddedController => "motherboard",
        _ => null,
    };

    public void Dispose() => _computer.Close();
}
