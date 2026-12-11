using Verein.Core.Hafen;

namespace Verein.Tests.Unit;

public class PolardiagrammTests
{
    [Fact]
    public void Liest_Semikolon_mit_Dezimalkomma_und_leeren_Zellen()
    {
        var p = Polardiagramm.Lesen("TWA/TWS;6;8;10\n52;4,8;5,6;6,1\n# Kommentar\n90;5,5;;7,0;\n150;0;5,9;6,8");
        Assert.Equal([6.0, 8, 10], p.Winde);
        Assert.Equal(3, p.Zeilen.Count);
        Assert.Equal(4.8, p.Zeilen[0].Fahrt[0]);
        Assert.Null(p.Zeilen[1].Fahrt[1]);
        Assert.Null(p.Zeilen[2].Fahrt[0]); // 0 = kein Wert
    }

    [Fact]
    public void Liest_Tabulator_und_Leerzeichen()
    {
        var tab = Polardiagramm.Lesen("twa/tws\t6\t12\n45\t4.5\t6.2\n90\t5.9\t7.3");
        var leer = Polardiagramm.Lesen("0  6   12\n45 4.5 6.2\n90 5.9 7.3");
        Assert.Equal(tab.Text(), leer.Text());
        Assert.Equal("TWA/TWS;6;12\n45;4.5;6.2\n90;5.9;7.3", tab.Text());
    }

    [Fact]
    public void Text_laesst_sich_wieder_lesen()
    {
        var p = Polardiagramm.Lesen("TWA/TWS;6;8\n52;4.8;\n90;5.5;6.3");
        Assert.Equal(p.Text(), Polardiagramm.Lesen(p.Text()).Text());
    }

    [Theory]
    [InlineData("TWA;6;8")]
    [InlineData("TWA;8;6\n52;4;5")]
    [InlineData("TWA;6;8\n200;4;5")]
    [InlineData("TWA;6;8\n52;4;x")]
    [InlineData("TWA;6;8\n90;4;5\n52;4;5")]
    [InlineData("TWA;6;8\n52;4;5;6")]
    [InlineData("TWA;6;8\n52;0;0")]
    public void Lehnt_Ungueltiges_ab(string text) =>
        Assert.Throws<FormatException>(() => Polardiagramm.Lesen(text));
}
