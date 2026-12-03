using System.Windows;

namespace PlayState.App.Infrastructure;

public static class ThemeManager
{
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
