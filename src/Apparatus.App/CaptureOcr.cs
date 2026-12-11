using System.Runtime.InteropServices.WindowsRuntime;
using Apparatus.Core;
using Apparatus.Core.Capture;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Apparatus.App;

/// <summary>What the recognition found, or why it found nothing (<see cref="Text"/> is empty then, and <see cref="Message"/> says why).</summary>
public sealed record OcrOutcome(string Text, string Message)
{
    public bool Found => Text.Length > 0;
}

/// <summary>A language the text can be read in: its tag ("pt-BR") and the name Windows shows.</summary>
public sealed record OcrLanguageOption(string Tag, string Name);

/// <summary>The languages the text recognition can read on this computer, for the settings page.</summary>
/// <param name="Installed">Names of the languages with the recognition installed.</param>
/// <param name="InUse">The language the next reading will use (the chosen one, or the first of the user's Windows languages that has it), or null.</param>
/// <param name="MissingFromProfile">Languages of the user's Windows list that do not have the recognition installed.</param>
/// <param name="NotInProfile">Installed ones that are not in the user's Windows list: "automatic" skips them; they are only used when chosen.</param>
public sealed record OcrLanguages(IReadOnlyList<string> Installed, string? InUse, IReadOnlyList<string> MissingFromProfile,
    IReadOnlyList<string> NotInProfile, string Error = "");

/// <summary>
/// Reads the text of a picture with the engine that comes with Windows (<c>Windows.Media.Ocr</c>). It runs on this computer; the picture
/// is not sent anywhere. It reads in the language the user chose or, by default, in the ones they have in Windows; each one needs its
/// own "optical character recognition" feature installed (Settings, Time and language, Language and region).
/// </summary>
public static class CaptureOcr
{
    /// <summary>The languages that have the recognition installed, for a list to choose from; empty when Windows cannot say.</summary>
    public static IReadOnlyList<OcrLanguageOption> Options()
    {
        try
        {
            return OcrEngine.AvailableRecognizerLanguages.Select(l => new OcrLanguageOption(l.LanguageTag, l.DisplayName))
                .OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex)
        {
            AppLog.Error("Listing the text recognition languages failed", ex);
            return Array.Empty<OcrLanguageOption>();
        }
    }

    /// <summary>The engine of the chosen language; of the user's Windows languages when none is chosen or it was uninstalled.</summary>
    private static OcrEngine? CreateEngine(string chosen)
    {
        string tag = OcrText.PickLanguage(chosen, OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag));
        var engine = tag.Length > 0 ? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(tag)) : null;
        return engine ?? OcrEngine.TryCreateFromUserProfileLanguages();
    }

    /// <summary>What the engine can read here: nothing is read from any picture; only the languages are listed.</summary>
    public static OcrLanguages ListLanguages(string chosen)
    {
        try
        {
            var installed = OcrEngine.AvailableRecognizerLanguages;
            var tags = installed.Select(l => l.LanguageTag).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = Windows.System.UserProfile.GlobalizationPreferences.Languages
                .Where(tag => !tags.Contains(tag))
                .Select(tag => new Windows.Globalization.Language(tag).DisplayName).ToList();
            string? inUse = CreateEngine(chosen)?.RecognizerLanguage.DisplayName;
            var profileBases = Windows.System.UserProfile.GlobalizationPreferences.Languages
                .Select(t => t.Split('-')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var outside = installed.Where(l => !profileBases.Contains(l.LanguageTag.Split('-')[0])).Select(l => l.DisplayName).ToList();
            return new(installed.Select(l => l.DisplayName).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList(), inUse, missing, outside);
        }
        catch (Exception ex)
        {
            AppLog.Error("Listing the text recognition languages failed", ex);
            return new(Array.Empty<string>(), null, Array.Empty<string>(), Array.Empty<string>(), ex.Message);
        }
    }

    public static async Task<OcrOutcome> RecognizeAsync(byte[] bgra, int width, int height, string language)
    {
        OcrEngine? engine;
        try { engine = CreateEngine(language); }
        catch (Exception ex)
        {
            AppLog.Error("Creating the text recognition engine failed", ex);
            return new("", "O reconhecimento de texto do Windows não está disponível: " + ex.Message);
        }
        if (engine is null)
        {
            return new("", "O Windows não tem o reconhecimento de texto instalado para nenhum dos seus idiomas. " +
                "Instale em Configurações, Hora e idioma, Idioma e região (opção de reconhecimento óptico de caracteres).");
        }

        try
        {
            int max = (int)OcrEngine.MaxImageDimension;
            int factor = OcrText.UpscaleFactor(width, height, max);
            using var bitmap = factor == 1
                ? SoftwareBitmap.CreateCopyFromBuffer(bgra.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore)
                : await EnlargeAsync(bgra, width, height, factor);
            if (bitmap.PixelWidth > max || bitmap.PixelHeight > max)
                return new("", "A área é grande demais para o reconhecimento de texto. Escolha uma área menor.");

            var words = await ReadWordsAsync(engine, bitmap);

            // Small text (code in an editor, for example) is misread at its size and much better read enlarged: read again.
            int again = factor == 1 ? OcrText.ReadAgainFactor(OcrText.MedianHeight(words), width, height, max) : 1;
            if (again > 1)
            {
                using var larger = await EnlargeAsync(bgra, width, height, again);
                var wordsAgain = await ReadWordsAsync(engine, larger);
                if (wordsAgain.Count > 0) words = wordsAgain;
            }

            string text = OcrText.Join(OcrText.Lines(words));
            return text.Length > 0
                ? new(text, "")
                : new("", $"Nenhum texto encontrado nesta área (idioma: {engine.RecognizerLanguage.DisplayName}).");
        }
        catch (Exception ex)
        {
            AppLog.Error("Text recognition failed", ex);
            return new("", "Não foi possível ler o texto: " + ex.Message);
        }
    }

    private static async Task<List<OcrText.Word>> ReadWordsAsync(OcrEngine engine, SoftwareBitmap bitmap)
    {
        var result = await engine.RecognizeAsync(bitmap);
        return result.Lines.SelectMany(l => l.Words)
            .Select(w => new OcrText.Word(w.Text, w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height)).ToList();
    }

    /// <summary>The picture <paramref name="factor"/> times larger (a thin strip is too small for the engine).</summary>
    private static async Task<SoftwareBitmap> EnlargeAsync(byte[] bgra, int width, int height, int factor)
    {
        var png = await CaptureImage.EncodeAsync(bgra, width, height, CaptureImageFormat.Png, 100);
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)(width * factor), ScaledHeight = (uint)(height * factor), InterpolationMode = BitmapInterpolationMode.Fant,
        };
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
    }
}
