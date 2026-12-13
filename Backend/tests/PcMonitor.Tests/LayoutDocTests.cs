using PcMonitor.Protocol;

namespace PcMonitor.Tests;

public class LayoutDocTests
{
    [Fact]
    public void Ida_y_vuelta_conserva_widgets_y_omite_los_campos_vacios()
    {
        var doc = new LayoutDoc();
        doc.Widgets.Add(new WidgetSpec { Type = "bar", Hw = "cpu", Name = "CPU Total", Label = "Carga", Max = 100 });
        doc.Widgets.Add(new WidgetSpec { Type = "clock", Style = "analog", Col = 2, Row = 1, W = 2, H = 2 });

        var json = doc.ToJson();
        var back = LayoutDoc.FromJson(json);

        Assert.Equal(["bar", "clock"], back.Widgets.Select(w => w.Type));
        Assert.Equal(100, back.Widgets[0].Max);
        Assert.Equal(("analog", 2, 1, 2, 2), (back.Widgets[1].Style, back.Widgets[1].Col, back.Widgets[1].Row, back.Widgets[1].W, back.Widgets[1].H));
        Assert.Equal((4, "portrait"), (back.Cols, back.Orientation));
        Assert.DoesNotContain("\"unit\"", json); // los null no se escriben
        Assert.Contains("\"hw\": \"cpu\"", json); // camelCase, como lo espera el celular
    }

    [Fact]
    public void Un_archivo_con_tema_parcial_se_completa_con_los_colores_por_defecto()
    {
        var doc = LayoutDoc.FromJson("""{"theme":{"accent":"#E0709A"},"widgets":[{"type":"title","text":"CPU"}]}""");

        Assert.Equal("#E0709A", doc.Theme["accent"]);
        Assert.Equal(LayoutDoc.DefaultTheme()["bg"], doc.Theme["bg"]);
        Assert.Equal(LayoutDoc.ThemeKeys.Length, doc.Theme.Count);
    }
}
