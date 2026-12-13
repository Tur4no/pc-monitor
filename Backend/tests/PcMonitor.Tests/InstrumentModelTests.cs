using PcMonitor.Protocol;

namespace PcMonitor.Tests;

public class InstrumentModelTests
{
    [Fact]
    public void UnModeloViajaDentroDelDiseño()
    {
        var model = InstrumentModel.Parse("""{ "w": 2, "h": 1, "shapes": [ { "t": "arc", "x": 50, "y": 50, "r": 40, "color": "#FF8800", "bind": "value" }, ], }""", out var error);
        Assert.True(model is not null, error);
        var doc = new LayoutDoc { Models = new() { ["mio"] = model! } };
        var back = LayoutDoc.FromJson(doc.ToJson());
        Assert.Equal("#FF8800", back.Models!["mio"].Shapes[0].Color);
    }

    [Fact]
    public void ElAspectoDeUnCuadroViajaEnElDiseño()
    {
        var doc = new LayoutDoc { Images = new() { ["AB12"] = "eA==" }, Widgets = [new() { Type = "value", Card = "#101010", Warn = "#202020", TextColor = "#303030", CardImage = "AB12" }] };
        var back = LayoutDoc.FromJson(doc.ToJson());
        Assert.Equal(("#101010", "#202020", "#303030", "AB12"), (back.Widgets[0].Card, back.Widgets[0].Warn, back.Widgets[0].TextColor, back.Widgets[0].CardImage));
        Assert.Equal("eA==", back.Images!["AB12"]);
    }

    [Theory]
    [InlineData("""{ "shapes": [] }""")]
    [InlineData("""{ "shapes": [ { "t": "cubo" } ] }""")]
    [InlineData("""{ "shapes": [ { "t": "arc", "color": "#zz" } ] }""")]
    [InlineData("""{ "w": 9, "shapes": [ { "t": "arc" } ] }""")]
    [InlineData("no es json")]
    public void UnModeloMalEscritoSeRechaza(string json) => Assert.Null(InstrumentModel.Parse(json, out _));

    [Fact]
    public void LosEjemplosCarganEnSuSeccion()
    {
        var dir = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "..", "Docs", "pruebas", "instrumentos-ejemplo");
        var groups = Directory.GetFiles(dir, "*.json").Order().Select(f => InstrumentModel.Parse(File.ReadAllText(f), out _)?.Group);
        Assert.Equal(["Medidores", "Gráficos", "Relojes"], groups);
        Assert.Null(InstrumentModel.Parse("""{ "tipo": "cosa", "shapes": [ { "t": "circle" } ] }""", out _));
    }

    [Fact]
    public void ElDisenoDeFabricaNoTrae_SensoresNiImagenes()
    {
        var file = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "PcMonitor.App", "Predeterminado", "layout.json");
        var text = File.ReadAllText(file);
        Assert.Equal(10, System.Text.Json.Nodes.JsonNode.Parse(text)!["widgets"]!.AsArray().Count);
        foreach (var banned in new[] { "\"id\"", "\"ids\"", "cardImage", "background", "imageX", "amdcpu", "gpu-nvidia", "/lpc/" })
            Assert.DoesNotContain(banned, text);
    }

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
