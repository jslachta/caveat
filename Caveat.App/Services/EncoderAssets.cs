using System.Globalization;
using System.Resources;
using Caveat.Core;

namespace Caveat.App.Services;

/// <summary>
/// The sentence classifier's files, shipped inside the app package (Resources/Raw/encoder). The encoder is copied
/// to app data once, because ONNX Runtime opens a file and an asset inside the package is not one.
/// </summary>
public sealed class EncoderAssets
{
    private const string Folder = "encoder";
    private const string EncoderFile = "encoder.int8.onnx";
    private const string TokenizerFile = "sentencepiece.bpe.model";
    private const string HeadsFileName = "heads.json";

    private static readonly ResourceManager Texts =
        new("Caveat.App.Resources.Strings.AppResources", typeof(EncoderAssets).Assembly);

    private static readonly CultureInfo English = CultureInfo.InvariantCulture;
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs");

    /// <summary>Heads from the package; without the files an empty set, so the app still starts.</summary>
    public HeadsFile Heads { get; } = LoadHeads();

    public bool IsAvailable => Heads.Types.Count > 0;

    public async Task<EncoderHeadsFiles> ResolveAsync(CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            throw new ModelNotReadyException();
        }

        // A new model in a new build gets its own directory; the old copy is removed.
        var root = Path.Combine(FileSystem.AppDataDirectory, Folder);
        var directory = Path.Combine(root, Heads.Encoder.Sha256[..16]);
        if (!Directory.Exists(directory))
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }

            var staging = directory + ".part";
            Directory.CreateDirectory(staging);
            foreach (var name in new[] { EncoderFile, TokenizerFile })
            {
                await using var source = await FileSystem.OpenAppPackageFileAsync($"{Folder}/{name}").ConfigureAwait(false);
                await using var target = File.Create(Path.Combine(staging, name));
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }

            Directory.Move(staging, directory);
        }

        return new EncoderHeadsFiles(Path.Combine(directory, EncoderFile), Path.Combine(directory, TokenizerFile));
    }

    /// <summary>Name and one-sentence explanation of a finding type from the resx files, in both UI languages.</summary>
    public static (LocalizedText Name, LocalizedText Explanation)? Describe(string typeId)
    {
        var name = Texts.GetString($"Type_{typeId}_Name", English);
        var explanation = Texts.GetString($"Type_{typeId}_Explanation", English);
        if (name is null || explanation is null)
        {
            return null;
        }

        return (
            new LocalizedText(name, Texts.GetString($"Type_{typeId}_Name", Czech) ?? name),
            new LocalizedText(explanation, Texts.GetString($"Type_{typeId}_Explanation", Czech) ?? explanation));
    }

    private static HeadsFile LoadHeads()
    {
        try
        {
            using var stream = FileSystem.OpenAppPackageFileAsync($"{Folder}/{HeadsFileName}").GetAwaiter().GetResult();
            using var reader = new StreamReader(stream);
            return HeadsFile.Parse(reader.ReadToEnd());
        }
        catch (Exception)
        {
            // A missing asset surfaces as a platform-specific exception type; any failure here means "no model".
            return new HeadsFile("none", new HeadsEncoder("none", string.Empty, string.Empty, "mean", false, 0, 0), []);
        }
    }
}
