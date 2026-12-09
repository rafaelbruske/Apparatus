using Apparatus.Core.Capture;

namespace Apparatus.Core.Tests;

public class OcrTextTests
{
    [Theory]
    [InlineData(300, 200, 1)]      // big enough as it is
    [InlineData(40, 40, 1)]        // exactly the minimum
    [InlineData(300, 39, 2)]       // one line of text, a little too thin
    [InlineData(300, 20, 2)]
    [InlineData(300, 19, 3)]       // 19 x 3 = 57, the first multiple that reaches 40
    [InlineData(1000, 5, 8)]       // 5 x 8 = 40
    [InlineData(5000, 5, 2)]       // the long side may not pass 10000: 5000 x 2
    [InlineData(20000, 5, 1)]      // already beyond the limit: it is left as it is
    [InlineData(0, 0, 1)]
    [InlineData(-3, 50, 1)]
    public void UpscaleFactor_EnlargesOnlyWhatIsTooThin(int width, int height, int expected) =>
        Assert.Equal(expected, OcrText.UpscaleFactor(width, height, maxDimension: 10_000));

    [Fact]
    public void Join_PutsEachLineOnItsOwnLine()
    {
        Assert.Equal("Primeira linha\r\nSegunda linha", OcrText.Join(new[] { "Primeira linha", "Segunda linha" }));
    }

    [Fact]
    public void Join_DropsBlankLinesAndTrimsTheEnds()
    {
        Assert.Equal("a\r\nb", OcrText.Join(new[] { "  a ", "", "   ", null, "\tb" }));
    }

    [Fact]
    public void Join_OfNothing_IsEmpty()
    {
        Assert.Equal("", OcrText.Join(Array.Empty<string>()));
        Assert.Equal("", OcrText.Join(new[] { " ", "" }));
    }

    [Fact]
    public void Join_KeepsTheSpacesInsideAWesternLine() =>
        Assert.Equal("Total:  R$ 10,00 (dez reais)", OcrText.Join(new[] { "Total:  R$ 10,00 (dez reais)" }));

    [Theory]
    [InlineData("日 本 語", "日本語")]
    [InlineData("こ ん に ち は", "こんにちは")]
    [InlineData("東京 Tokyo 2026", "東京 Tokyo 2026")]          // a space next to Latin text stays
    [InlineData("東 京  タ ワ ー", "東京タワー")]
    [InlineData("안녕 하세요", "안녕 하세요")]                      // Korean uses spaces between words
    public void Join_RemovesTheSpacesTheEnginePutsBetweenCjkCharacters(string line, string expected) =>
        Assert.Equal(expected, OcrText.Join(new[] { line }));

    private static OcrText.Word W(string text, double x, double y, double width = 30, double height = 20) => new(text, x, y, width, height);

    [Fact]
    public void Lines_PutsTogetherThePiecesOfALineTheEngineReturnedApart()
    {
        // the engine returned the first word of every line first, then the rest of each one
        var words = new[]
        {
            W("using", 0, 0), W("using", 0, 30), W("using", 0, 60),
            W("NetZ.Cadastro;", 60, 0, 120), W("System;", 60, 30, 70), W("System.Data;", 60, 60, 110),
        };
        Assert.Equal(new[] { "using NetZ.Cadastro;", "using System;", "using System.Data;" }, OcrText.Lines(words));
    }

    [Fact]
    public void Lines_InProportionalText_PutsASpaceBetweenWords()
    {
        var words = new[] { W("(com", 0, 0, 40), W("juros).", 44, 0, 50), W("Fim", 98, 0, 28) };
        Assert.Equal(new[] { "(com juros). Fim" }, OcrText.Lines(words));
    }

    [Fact]
    public void Lines_SeparatesColumnsWithATab()
    {
        var words = new[] { W("esquerda", 0, 0, 80), W("direita", 400, 0, 70) };
        Assert.Equal(new[] { "esquerda	direita" }, OcrText.Lines(words));
    }

    [Fact]
    public void Lines_OrdersLinesTopToBottomAndWordsLeftToRight()
    {
        var words = new[] { W("dois", 50, 40, 40), W("um", 0, 41, 30), W("linha", 0, 0, 50), W("de", 60, 1, 20) };
        Assert.Equal(new[] { "linha de", "um dois" }, OcrText.Lines(words));
    }

    [Fact]
    public void Lines_IgnoresEmptyWords()
    {
        Assert.Empty(OcrText.Lines(new[] { W("  ", 0, 0), W("", 10, 0) }));
        Assert.Empty(OcrText.Lines(Array.Empty<OcrText.Word>()));
    }

    [Theory]
    [InlineData(10, 287, 232, 2)]     // small code text: twice as large (10 x 2.4 rounds to 2)
    [InlineData(8, 287, 232, 3)]      // 24 / 8 = 3
    [InlineData(5, 287, 232, 3)]      // never more than 3
    [InlineData(16, 287, 232, 1)]     // already comfortable
    [InlineData(30, 287, 232, 1)]
    [InlineData(0, 287, 232, 1)]      // nothing was read
    [InlineData(10, 8000, 600, 1)]    // 8000 x 2 would pass the limit: left as it is
    public void ReadAgainFactor_EnlargesOnlySmallText(double medianHeight, int width, int height, int expected) =>
        Assert.Equal(expected, OcrText.ReadAgainFactor(medianHeight, width, height, maxDimension: 10_000));

    [Fact]
    public void MedianHeight_IsTheMiddleWord()
    {
        Assert.Equal(0, OcrText.MedianHeight(Array.Empty<OcrText.Word>()));
        Assert.Equal(12, OcrText.MedianHeight(new[] { W("a", 0, 0, 10, 8), W("b", 0, 0, 10, 12), W("c", 0, 0, 10, 40) }));
    }

    [Fact]
    public void Lines_InMonospacedText_JoinsPiecesCutAtADotButKeepsRealSpaces()
    {
        // 14-pixel letters: "using" and "System." are four letters or more and as wide as 14 per letter
        var words = new[]
        {
            W("using", 0, 0, 70), W("System.", 100, 0, 98), W("Data", 204, 0, 56), W(";", 262, 0, 6),
            W("using", 0, 30, 70), W("System.", 100, 30, 98), W("Linq", 204, 30, 56), W(";", 262, 30, 6),
        };
        Assert.Equal(new[] { "using System.Data;", "using System.Linq;" }, OcrText.Lines(words));
    }

    [Fact]
    public void MonospaceCharWidth_OnlyWhenTheLettersAreAllTheSameWidth()
    {
        var mono = new[] { W("using", 0, 0, 70), W("System", 0, 0, 84), W("Data", 0, 0, 56), W("Linq", 0, 0, 57) };
        Assert.InRange(OcrText.MonospaceCharWidth(mono)!.Value, 13.5, 14.5);
        var prose = new[] { W("Olá", 0, 0, 30), W("mundo", 0, 0, 40), W("illi", 0, 0, 14), W("WWWW", 0, 0, 90) };
        Assert.Null(OcrText.MonospaceCharWidth(prose));
        Assert.Null(OcrText.MonospaceCharWidth(Array.Empty<OcrText.Word>()));
    }
}
