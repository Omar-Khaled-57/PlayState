using System.Windows;

namespace PlayState.App.Infrastructure;

/// <summary>Swaps the app's merged theme dictionary (Salt &amp; Pepper / Light / Dark).</summary>
public static class ThemeManager
{
    /// <summary>
    /// Normalizes <paramref name="theme"/> to a known name, removes any existing
    /// merged dictionary under `Themes/`, and adds `Themes/&lt;name&gt;.xaml`, so
    /// `{DynamicResource}` brushes re-evaluate app-wide. Unknown -> SaltPepper.
    /// </summary>
    public static void Apply(string theme)
    {
        var name = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase)
            ? "Light"
            : string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase)
                ? "Dark"
                : "SaltPepper";

        var resources = Application.Current.Resources;
        var existing = resources.MergedDictionaries
            .FirstOrDefault(dictionary => dictionary.Source?.OriginalString.StartsWith("Themes/", StringComparison.OrdinalIgnoreCase) == true);

        if (existing is not null)
        {
            resources.MergedDictionaries.Remove(existing);
        }

        resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri($"Themes/{name}.xaml", UriKind.Relative)
        });
    }
}
