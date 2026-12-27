using System.Globalization;
using System.Resources;

namespace Caveat.App.Localization;

/// <summary>Access to UI strings in Resources/Strings/AppResources*.resx. The UI language follows the system.</summary>
public static class AppText
{
    private static readonly ResourceManager Manager =
        new("Caveat.App.Resources.Strings.AppResources", typeof(AppText).Assembly);

    public static string Get(string key) =>
        Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}

public static class LocalizedTextExtensions
{
    /// <summary>Picks the text for the UI language: Czech for a Czech system, English for everything else.</summary>
    public static string ForUi(this Caveat.Core.LocalizedText text) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "cs" ? text.Cs : text.En;
}

/// <summary>XAML: <c>Text="{loc:Text PickImage}"</c>.</summary>
[ContentProperty(nameof(Key))]
[AcceptEmptyServiceProvider]
public sealed class TextExtension : IMarkupExtension<string>
{
    public string Key { get; set; } = string.Empty;

    public string ProvideValue(IServiceProvider serviceProvider) => AppText.Get(Key);

    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
