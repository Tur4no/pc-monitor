using PcMonitor.Protocol;
using Xunit;

namespace PcMonitor.Tests;

public class SensorSelectionTests
{
    static readonly IReadOnlyList<HardwareDto> All =
    [
        new("/cpu", "Ryzen", "cpu", [new("/cpu/load", "CPU Total", "load", 10, "%"), new("/cpu/temp", "Core", "temperature", 50, "°C")]),
        new("/gpu", "RTX", "gpu", [new("/gpu/load", "GPU Core", "load", 5, "%")]),
    ];

    [Fact]
    public void Apply_keeps_only_chosen_sensors_and_drops_empty_hardware()
    {
        var chosen = new SensorSelection { Ids = ["/cpu/temp"] }.Apply(All);
        var hw = Assert.Single(chosen);
        Assert.Equal("cpu", hw.Kind);
        Assert.Equal(["/cpu/temp"], hw.Sensors.Select(s => s.Id));
    }

    [Fact]
    public void Watch_does_not_filter_without_a_file_and_filters_after_it_is_saved()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sensors-{Guid.NewGuid():N}.json");
        try
        {
            var filter = SensorSelection.Watch(path);
            Assert.Equal(2, filter(All).Count);
            new SensorSelection { Ids = ["/gpu/load"] }.Save(path);
            Assert.Equal("gpu", Assert.Single(filter(All)).Kind);
        }
        finally { File.Delete(path); }
    }
}
