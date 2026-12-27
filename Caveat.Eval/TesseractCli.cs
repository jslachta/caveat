using System.Diagnostics;
using System.Globalization;
using Caveat.Core;

namespace Caveat.Eval;

/// <summary>
/// OCR for the evaluation: the installed <c>tesseract</c> program with the same language data as the app.
/// Its TSV output is kept next to the image and reused, so samples can also be evaluated without the program.
/// </summary>
public sealed class TesseractCli(string executable, string tessdataDirectory)
{
    /// <summary>Same traineddata names as the app uses.</summary>
    private const string Languages = "ces+eng";

    /// <summary>Returns the OCR page of an image, or null when there is neither a cached TSV nor a readable image.</summary>
    public OcrPage? Recognize(string imagePath, bool refresh, out string? problem)
    {
        problem = null;
        var outputBase = Path.Combine(
            Path.GetDirectoryName(imagePath) ?? string.Empty,
            Path.GetFileNameWithoutExtension(imagePath));
        var tsvPath = outputBase + ".tsv";

        if ((refresh || !File.Exists(tsvPath)) && File.Exists(imagePath))
        {
            problem = Run(imagePath, outputBase);
            if (problem is not null)
            {
                return null;
            }
        }

        if (!File.Exists(tsvPath))
        {
            problem = $"neither {Path.GetFileName(tsvPath)} nor {Path.GetFileName(imagePath)} exists";
            return null;
        }

        return ParseTsv(File.ReadLines(tsvPath));
    }

    private string? Run(string imagePath, string outputBase)
    {
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { imagePath, outputBase, "--tessdata-dir", tessdataDirectory, "-l", Languages, "tsv" })
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return $"'{executable}' could not be started";
            }

            var stderr = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? null : $"'{executable}' failed ({process.ExitCode}): {stderr.Result.Trim()}";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            return $"'{executable}' was not found; install Tesseract 5 or pass --tesseract <path>";
        }
    }

    /// <summary>
    /// Tesseract TSV: level, page_num, block_num, par_num, line_num, word_num, left, top, width, height, conf, text.
    /// Level 1 is the page, level 5 a word; confidence is 0–100.
    /// </summary>
    public static OcrPage ParseTsv(IEnumerable<string> lines)
    {
        var (width, height) = (0, 0);
        var grouped = new List<((int Block, int Paragraph, int Line) Key, List<OcrToken> Words)>();

        foreach (var line in lines.Skip(1))
        {
            var cells = line.Split('\t');
            if (cells.Length < 12 || !int.TryParse(cells[0], out var level))
            {
                continue;
            }

            int Cell(int index) => int.Parse(cells[index], CultureInfo.InvariantCulture);

            if (level == 1)
            {
                (width, height) = (Cell(8), Cell(9));
                continue;
            }

            var text = cells[11].Trim();
            if (level != 5 || text.Length == 0)
            {
                continue;
            }

            var key = (Cell(2), Cell(3), Cell(4));
            if (grouped.Count == 0 || grouped[^1].Key != key)
            {
                grouped.Add((key, []));
            }

            var confidence = float.Parse(cells[10], CultureInfo.InvariantCulture) / 100f;
            grouped[^1].Words.Add(new OcrToken(
                text,
                Math.Clamp(confidence, 0f, 1f),
                new BoundingBox(Cell(6), Cell(7), Cell(8), Cell(9)),
                Language: null));
        }

        return new OcrPage(width, height, [.. grouped.Select(g => new OcrLine(g.Words, g.Key.Block))]);
    }
}
