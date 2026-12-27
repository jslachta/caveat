using Caveat.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics.Platform;
using TesseractOcrMaui;
using TesseractOcrMaui.Enums;
using TesseractOcrMaui.Tessdata;

namespace Caveat.App.Services;

/// <summary>Local OCR with Tesseract. No platform types here, so the same code serves Android and iOS.</summary>
public sealed class TesseractOcrEngine(ITesseract tesseract, ILogger<TesseractOcrEngine> logger) : IOcrEngine
{
    /// <summary>Traineddata names; both models run together, Tesseract picks per word.</summary>
    private const string Languages = "ces+eng";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _dataLoaded;

    public async Task<OcrPage?> RecognizeAsync(Stream image, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await image.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_dataLoaded)
            {
                // Copies the bundled traineddata files from the app package to app data on first use.
                var load = await tesseract.LoadTraineddataAsync();
                if (load.State.NotSuccess())
                {
                    throw new InvalidOperationException($"Tesseract language data could not be loaded: {load.Message}");
                }

                _dataLoaded = true;
            }

            return await Task.Run(() => Recognize(bytes), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Only PNG, JPEG and TIFF are compiled into the native library. Anything else (typically WebP) is decoded
    /// by the platform and re-encoded as PNG. Throws when the platform cannot decode it either.
    /// </summary>
    private static byte[] ToSupportedFormat(byte[] bytes)
    {
        ReadOnlySpan<byte> head = bytes.AsSpan(0, Math.Min(bytes.Length, 4));
        var supported =
            head.SequenceEqual<byte>([0x89, 0x50, 0x4E, 0x47])      // PNG
            || head.StartsWith<byte>([0xFF, 0xD8, 0xFF])            // JPEG
            || head.SequenceEqual<byte>([0x49, 0x49, 0x2A, 0x00])   // TIFF, little endian
            || head.SequenceEqual<byte>([0x4D, 0x4D, 0x00, 0x2A]);  // TIFF, big endian
        if (supported)
        {
            return bytes;
        }

        using var input = new MemoryStream(bytes);
        using var image = PlatformImage.FromStream(input);
        using var output = new MemoryStream();
        image.Save(output, Microsoft.Maui.Graphics.ImageFormat.Png);
        return output.ToArray();
    }

    private OcrPage? Recognize(byte[] bytes)
    {
        Pix pix;
        try
        {
            pix = Pix.LoadFromMemory(ToSupportedFormat(bytes));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Image could not be decoded.");
            return null;
        }

        using (pix)
        {
            // One engine per image: the library allows an engine to process a single image only.
            using var engine = new TessEngine(Languages, tesseract.TessDataFolder, logger);
            var lines = new List<OcrLine>();
            try
            {
                using var words = engine.GetResultIterator(pix, PageIteratorLevel.Word);
                // Shares the native iterator with `words`; this call only leaves its "before first" state.
                using var layout = words.AsPageIterator();
                layout.MoveNext();

                List<OcrToken>? current = null;
                var block = -1;
                while (words.MoveNext())
                {
                    if (layout.IsAtBeginningOf(PageIteratorLevel.Block))
                    {
                        block++;
                    }

                    if (current is null || layout.IsAtBeginningOf(PageIteratorLevel.TextLine))
                    {
                        current = [];
                        lines.Add(new OcrLine(current, Math.Max(block, 0)));
                    }

                    var span = words.Current;
                    var text = span.Text.Trim();
                    if (text.Length == 0)
                    {
                        continue;
                    }

                    var box = layout.GetCurrentBoundingBox();
                    current.Add(new OcrToken(
                        text,
                        Math.Clamp(span.Confidence / 100f, 0f, 1f),
                        new BoundingBox(box.X1, box.Y1, box.X2 - box.X1, box.Y2 - box.Y1),
                        words.GetCurrentRecognizedLanguage()));
                }
            }
            catch (Exception ex)
            {
                // Tesseract throws when the page has no recognizable text; that is a legitimate "no text" result.
                logger.LogWarning(ex, "Recognition ended early; treating what was read so far as the result.");
            }

            return new OcrPage(pix.Width, pix.Height, lines);
        }
    }
}
