using PcMonitor.Protocol;

namespace PcMonitor.Sensors;

public static class SensorMapper
{
    /// <summary>Agrupa las lecturas por hardware, con la forma del mensaje `sensors` del protocolo.</summary>
    public static IReadOnlyList<HardwareDto> ToHardware(IEnumerable<SensorSample> samples) =>
        samples.GroupBy(s => s.HardwareId)
            .Select(g => new HardwareDto(
                g.Key, g.First().HardwareName, g.First().HardwareKind,
                g.Select(s => new SensorDto(s.SensorId, s.SensorName, s.SensorKind, s.Value, s.Unit)).ToList()))
            .ToList();
}
