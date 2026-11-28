using System.Globalization;
using Twp.Core.Settings;

namespace Twp.App;

public static class Localization
{
    public static readonly string[] Supported = ["en", "uk"];

    /// <summary>Applies the UI language: explicit uk/en, or the system language (uk → uk, anything else → en).</summary>
    public static void Apply(UiLanguage language)
    {
        var lang = language switch
        {
            UiLanguage.Uk => "uk",
            UiLanguage.En => "en",
            _ => CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "uk"
                 || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en",
        };
        var culture = CultureInfo.GetCultureInfo(lang);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        T.Culture = culture;
    }
}
