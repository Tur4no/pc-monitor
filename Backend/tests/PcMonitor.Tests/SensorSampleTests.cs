using PcMonitor.Sensors;

namespace PcMonitor.Tests;

public class SensorSampleTests
{
    [Fact]
    public void SmallData_se_convierte_de_MB_a_GB()
    {
        var n = SensorSample.Normalize("SmallData", 2048f)!.Value;
        Assert.Equal(("data", "GB", 2.0), (n.Kind, n.Unit, n.Value));
    }

    [Fact]
    public void Sin_dato_sigue_siendo_null_y_no_cero()
    {
        Assert.Null(SensorSample.Normalize("Temperature", null)!.Value.Value);
        Assert.Null(SensorSample.Normalize("SmallData", null)!.Value.Value);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void NaN_e_infinito_pasan_a_sin_dato(float raw)
    {
        Assert.Null(SensorSample.Normalize("Clock", raw)!.Value.Value);
    }

    [Fact]
    public void Tipos_fuera_del_protocolo_se_descartan()
    {
        Assert.Null(SensorSample.Normalize("Current", 1f));
    }
}
