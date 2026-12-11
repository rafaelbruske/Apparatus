using Apparatus.Core.Capture;

namespace Apparatus.Core.Tests;

public sealed class RedactionTests
{
    private const int Width = 120, Height = 60;

    /// <summary>A white picture with black "letters": vertical strokes between x = 20 and the given end, from y = 20 to 39.</summary>
    private static byte[] Text(int inkEnd)
    {
        var picture = new byte[Width * Height * 4];
        Array.Fill(picture, (byte)0xFF);
        for (int y = 20; y < 40; y++)
        {
            for (int x = 20; x < inkEnd; x += 4)
            {
                int i = (y * Width + x) * 4;
                picture[i] = picture[i + 1] = picture[i + 2] = 0;
            }
        }
        return picture;
    }

    private static readonly PixelRect Around = new(10, 10, 100, 40);

    [Fact]
    public void TheAreaCoversEveryPixelItTouches()
    {
        Assert.Equal(new PixelRect(10, 20, 30, 40), PixelRect.Covering(new RectD(10, 20, 30, 40), 1.0, 1920, 1080));
        Assert.Equal(new PixelRect(12, 25, 39, 51), PixelRect.Covering(new RectD(10, 20.4, 30.2, 40), 1.25, 1920, 1080));
        Assert.Equal(new PixelRect(0, 0, 10, 20), PixelRect.Covering(new RectD(-5, -5, 15, 25), 1.0, 1920, 1080));
        Assert.True(PixelRect.Covering(default, 1.0, 1920, 1080).IsEmpty);
        Assert.True(PixelRect.Covering(new RectD(3000, 0, 10, 10), 1.0, 1920, 1080).IsEmpty);
    }

    [Fact]
    public void TheStrengthSetsTheSizeOfTheSquares()
    {
        Assert.Equal(3, Redaction.CellSize(1, 1.0));
        Assert.Equal(6, Redaction.CellSize(10, 1.0));
        Assert.Equal(20, Redaction.CellSize(60, 1.0));
        Assert.Equal(32, Redaction.CellSize(100, 1.0));
        Assert.Equal(41, Redaction.CellSize(60, 2.0));
        Assert.Equal(Redaction.CellSize(1, 1.0), Redaction.CellSize(-50, 1.0));
        Assert.Equal(Redaction.CellSize(100, 1.0), Redaction.CellSize(900, 1.0));
    }

    [Fact]
    public void TheBlurLeavesNoSharpDetail()
    {
        var blurred = Redaction.Blur(Text(100), Width, Around, 20);

        Assert.Equal(Around.Width * Around.Height * 4, blurred.Length);
        // The original goes from black to white between neighbouring pixels; the blurred one only drifts.
        int biggestStep = 0;
        for (int y = 0; y < Around.Height; y++)
        {
            for (int x = 1; x < Around.Width; x++)
                biggestStep = Math.Max(biggestStep, Math.Abs(blurred[(y * Around.Width + x) * 4] - blurred[(y * Around.Width + x - 1) * 4]));
        }
        Assert.InRange(biggestStep, 0, 20);
    }

    [Fact]
    public void TheBlurOfAFlatColourIsThatColour()
    {
        var picture = new byte[Width * Height * 4];
        for (int i = 0; i < picture.Length; i += 4) { picture[i] = 10; picture[i + 1] = 120; picture[i + 2] = 200; picture[i + 3] = 255; }

        var blurred = Redaction.Blur(picture, Width, Around, 7);

        for (int i = 0; i < blurred.Length; i += 4)
            Assert.Equal(new byte[] { 10, 120, 200, 255 }, blurred.AsSpan(i, 4).ToArray());
    }

    [Fact]
    public void TheProtectedCoverSaysNothingAboutWhatIsUnderIt()
    {
        // A short "password", a long one and no text at all, on the same background, come out exactly alike.
        var shortOne = Redaction.Conceal(Text(30), Width, Around, 8);
        var longOne = Redaction.Conceal(Text(100), Width, Around, 8);
        var empty = Redaction.Conceal(Text(20), Width, Around, 8);

        Assert.Equal(shortOne, longOne);
        Assert.Equal(shortOne, empty);
        Assert.NotEqual(shortOne[0], shortOne[8 * 4]);   // and still looks like a mosaic, not a flat box
    }

    [Fact]
    public void TheCoverIsLighterThanADarkBackgroundAndDarkerThanALightOne()
    {
        var dark = new byte[Width * Height * 4];
        var light = Text(20);

        Assert.All(Pixels(Redaction.Conceal(dark, Width, Around, 8)), v => Assert.InRange(v, 0, 71));
        Assert.All(Pixels(Redaction.Conceal(light, Width, Around, 8)), v => Assert.InRange(v, 255 - 71, 255));

        static IEnumerable<int> Pixels(byte[] bgra) => Enumerable.Range(0, bgra.Length / 4).Select(i => (int)bgra[i * 4]);
    }

    [Fact]
    public void ErasingPaintsOnlyTheAreaWithTheBackground()
    {
        var picture = Text(100);
        picture[0] = 7;   // outside the area: must stay

        Redaction.Erase(picture, Width, Around);

        Assert.Equal(7, picture[0]);
        for (int y = Around.Y; y < Around.Y + Around.Height; y++)
        {
            for (int x = Around.X; x < Around.X + Around.Width; x++)
                Assert.Equal(0xFF, picture[(y * Width + x) * 4]);
        }
    }
}

public sealed class ColorCodesTests
{
    [Theory]
    [InlineData("#FF0000", "rgb(255, 0, 0)", "hsl(0, 100%, 50%)", "hsv(0, 100%, 100%)", "cmyk(0%, 100%, 100%, 0%)")]
    [InlineData("#1E5BFF", "rgb(30, 91, 255)", "hsl(224, 100%, 56%)", "hsv(224, 88%, 100%)", "cmyk(88%, 64%, 0%, 0%)")]
    [InlineData("#000000", "rgb(0, 0, 0)", "hsl(0, 0%, 0%)", "hsv(0, 0%, 0%)", "cmyk(0%, 0%, 0%, 100%)")]
    [InlineData("#FFFFFF", "rgb(255, 255, 255)", "hsl(0, 0%, 100%)", "hsv(0, 0%, 100%)", "cmyk(0%, 0%, 0%, 0%)")]
    [InlineData("#808080", "rgb(128, 128, 128)", "hsl(0, 0%, 50%)", "hsv(0, 0%, 50%)", "cmyk(0%, 0%, 0%, 50%)")]
    public void EveryCodeOfAColour(string hex, string rgb, string hsl, string hsv, string cmyk)
    {
        Assert.True(Rgb.TryParse(hex, out var color));

        Assert.Equal(new[] { hex, rgb, hsl, hsv, cmyk }, ColorCodes.All(color).Select(c => c.Value));
        Assert.Equal(new[] { "HEX", "RGB", "HSL", "HSV", "CMYK" }, ColorCodes.All(color).Select(c => c.Name));
    }

    [Theory]
    [InlineData("#FFFFFF", true)]
    [InlineData("#FFD400", true)]
    [InlineData("#000000", false)]
    [InlineData("#1E5BFF", false)]
    public void LightColoursTakeDarkWriting(string hex, bool light)
    {
        Assert.True(Rgb.TryParse(hex, out var color));

        Assert.Equal(light, color.IsLight);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("#12345")]
    [InlineData("#GG0000")]
    public void WhatIsNotAColourIsRefused(string? text) => Assert.False(Rgb.TryParse(text, out _));

    [Fact]
    public void TheEyedropperReadsThePixelUnderThePoint()
    {
        var picture = new byte[3 * 2 * 4];
        picture[(1 * 3 + 2) * 4] = 30;       // blue
        picture[(1 * 3 + 2) * 4 + 1] = 20;   // green
        picture[(1 * 3 + 2) * 4 + 2] = 10;   // red

        Assert.Equal(new Rgb(10, 20, 30), ScreenColor.At(picture, 3, 2, 2, 1));
        Assert.Equal(new Rgb(10, 20, 30), ScreenColor.At(picture, 3, 2, 99, 99));   // past the edge: the nearest pixel
    }

    [Fact]
    public void TheMagnifierEnlargesTheSurroundingsWithThePointInTheMiddle()
    {
        var picture = new byte[3 * 3 * 4];
        picture[(1 * 3 + 1) * 4 + 2] = 200;   // the centre pixel is red

        var around = ScreenColor.Magnify(picture, 3, 3, 1, 1, radius: 1, zoom: 4);

        Assert.Equal(12 * 12 * 4, around.Length);
        Assert.Equal(200, around[(4 * 12 + 4) * 4 + 2]);   // first pixel of the middle square
        Assert.Equal(200, around[(7 * 12 + 7) * 4 + 2]);   // last one
        Assert.Equal(0, around[(8 * 12 + 8) * 4 + 2]);
    }

    [Fact]
    public void TheMagnifierPaintsBlackWhatIsOffTheScreen()
    {
        var picture = new byte[2 * 2 * 4];
        Array.Fill(picture, (byte)0xFF);

        var around = ScreenColor.Magnify(picture, 2, 2, 0, 0, radius: 1, zoom: 1);

        Assert.Equal(0, around[0]);            // above and left of the screen
        Assert.Equal(0xFF, around[(1 * 3 + 1) * 4]);
    }
}

public sealed class AnnotationBoardTests
{
    private static readonly RectD Box = new(100, 100, 80, 40);

    [Fact]
    public void TheNewestItemIsTheSelectedOne()
    {
        var board = new AnnotationBoard();
        var first = board.Add("a", Box);
        Assert.Same(first, board.Selected);
        var second = board.Add("b", Box);

        Assert.Same(second, board.Selected);
        Assert.Equal(new[] { first, second }, board.Items);
    }

    [Fact]
    public void UndoTakesBackOneStepAtATime_AddMoveAndDelete()
    {
        var board = new AnnotationBoard();
        var item = board.Add("a", Box);
        var moved = Box with { X = 300 };
        board.Drag(item, Box with { X = 200 });   // the way there is not a step of its own
        board.Drag(item, moved);
        board.EndDrag(item, Box);
        board.Remove(item);
        Assert.Empty(board.Items);
        Assert.Null(board.Selected);

        Assert.Equal(AnnotationChange.Removed, board.Undo()!.Undone);
        Assert.Equal(moved, Assert.Single(board.Items).Bounds);
        Assert.Equal(AnnotationChange.Moved, board.Undo()!.Undone);
        Assert.Equal(Box, item.Bounds);
        Assert.Equal(AnnotationChange.Added, board.Undo()!.Undone);
        Assert.Empty(board.Items);
        Assert.Null(board.Undo());
    }

    [Fact]
    public void ADeletedItemComesBackToItsPlaceInTheDrawingOrder()
    {
        var board = new AnnotationBoard();
        var first = board.Add("a", Box);
        var second = board.Add("b", Box);
        var third = board.Add("c", Box);

        board.Remove(second);
        Assert.Same(third, board.Selected);
        var undone = board.Undo()!;

        Assert.Equal(1, undone.Index);
        Assert.Equal(new[] { first, second, third }, board.Items);
    }

    [Fact]
    public void ADragThatEndsWhereItStartedIsNotAStep()
    {
        var board = new AnnotationBoard();
        var item = board.Add("a", Box);
        board.Drag(item, Box);
        board.EndDrag(item, Box);

        Assert.Equal(AnnotationChange.Added, board.Undo()!.Undone);
    }

    [Fact]
    public void OnlyTheBorderOfTheFrameCatchesTheMouse()
    {
        var board = new AnnotationBoard();
        var item = board.Add("a", new RectD(100, 100, 200, 100));   // frame with 4 of room: 96..304 x 96..204

        Assert.Same(item, board.FrameAt(96, 150, 4, 6));
        Assert.Same(item, board.FrameAt(200, 204, 4, 6));
        Assert.Same(item, board.FrameAt(308, 208, 4, 6));
        Assert.Null(board.FrameAt(200, 150, 4, 6));   // inside: one draws there
        Assert.Null(board.FrameAt(50, 150, 4, 6));
    }

    [Fact]
    public void TheFrameShowsAnywhereOverAnItem()
    {
        var board = new AnnotationBoard();
        var large = board.Add("large", new RectD(0, 0, 400, 300));
        var small = board.Add("small", new RectD(100, 100, 50, 50));
        board.Select(large);

        Assert.Same(large, board.HoverAt(300, 200, 4, 6));     // the middle of the large one
        Assert.Same(small, board.HoverAt(125, 125, 4, 6));     // where both are, the smaller
        Assert.Same(large, board.HoverAt(0, 150, 4, 6));       // on a border, the one that would be dragged
        Assert.Null(board.HoverAt(500, 500, 4, 6));
        Assert.Null(board.FrameAt(300, 200, 4, 6));            // inside still does not drag
    }

    [Fact]
    public void AFlatLineCanBeCaughtAnywhereAlongIt()
    {
        var board = new AnnotationBoard();
        var line = board.Add("line", AnnotationBoard.StrokeBounds(new[] { (100.0, 100.0), (300.0, 100.0) }, 3));

        Assert.Same(line, board.FrameAt(200, 100, 4, 6));
    }

    [Fact]
    public void WhereFramesOverlap_TheSelectedItemWins()
    {
        var board = new AnnotationBoard();
        var below = board.Add("a", Box);
        var above = board.Add("b", Box);
        Assert.Same(above, board.FrameAt(Box.X, Box.Y, 4, 6));

        board.Select(below);

        Assert.Same(below, board.FrameAt(Box.X, Box.Y, 4, 6));
    }

    [Fact]
    public void AnItemCannotBeDraggedOutOfSight()
    {
        var area = new RectD(0, 0, 500, 400);

        Assert.Equal(new RectD(110, 120, 80, 40), AnnotationBoard.Moved(Box, 10, 20, area));
        Assert.Equal(new RectD(-40, -20, 80, 40), AnnotationBoard.Moved(Box, -900, -900, area));
        Assert.Equal(new RectD(460, 380, 80, 40), AnnotationBoard.Moved(Box, 900, 900, area));
    }

    [Fact]
    public void TheBoundsOfAStrokeTakeItsThicknessIn() =>
        Assert.Equal(new RectD(8, 18, 44, 14), AnnotationBoard.StrokeBounds(new[] { (50.0, 20.0), (10.0, 30.0) }, 4));

    [Fact]
    public void TheSavedOcrLanguageIsUsedOnlyWhileItIsInstalled()
    {
        var installed = new[] { "en-US", "pt-BR" };

        Assert.Equal("pt-BR", OcrText.PickLanguage("PT-br", installed));
        Assert.Equal("", OcrText.PickLanguage("de-DE", installed));
        Assert.Equal("", OcrText.PickLanguage("", installed));
        Assert.Equal("", OcrText.PickLanguage(null, installed));
    }
}
