using System.Text.Json.Nodes;
using PcMonitor.Protocol;

namespace PcMonitor.Tests;

public class ModelCacheTests
{
    private static JsonObject Layout(int w) => JsonNode.Parse("{\"models\":{\"a\":{\"w\":" + w + "},\"b\":{\"w\":9}}}")!.AsObject();

    [Fact]
    public void SoloViajanLosInstrumentosNuevosOCambiados()
    {
        var known = new HashSet<string>();
        Assert.Equal((2, 2), ModelCache.Trim(Layout(1), known));
        var again = Layout(1);
        Assert.Equal((0, 2), ModelCache.Trim(again, known));
        Assert.Equal(2, again["modelIds"]!.AsObject().Count);
        Assert.Equal((1, 2), ModelCache.Trim(Layout(3), known));
    }
}
