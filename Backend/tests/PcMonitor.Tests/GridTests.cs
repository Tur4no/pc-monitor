using PcMonitor.Protocol;

namespace PcMonitor.Tests;

public class GridTests
{
    [Fact]
    public void LaGrillaFinaNoMueveNada()
    {
        var doc = new LayoutDoc { Sides = true, Widgets = [new() { Col = 0, Row = 2, W = 3, H = 1 }, new() { Col = 4, Row = 0, W = 2, H = 2 }] };
        doc.Refine(); doc.Refine(); // la segunda vez no cambia nada
        Assert.Equal((0, 4, 5, 2), (doc.Widgets[0].Col, doc.Widgets[0].Row, doc.Widgets[0].W, doc.Widgets[0].H));
        Assert.Equal((7, 0, 3, 4), (doc.Widgets[1].Col, doc.Widgets[1].Row, doc.Widgets[1].W, doc.Widgets[1].H));
        Assert.Null(doc.Sides);
    }
}
