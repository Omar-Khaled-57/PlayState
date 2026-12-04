using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PlayState.App.Infrastructure;

/// <summary>
/// Loads a local image file into a frozen <see cref="ImageSource"/> without
/// locking it on disk (so it can be replaced/removed). Returns null when the
/// path is empty, missing, or not a renderable image.
/// </summary>
public static class PfpImageLoader
{
    public static ImageSource? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            // OnLoad reads + decodes eagerly; UriSource doesn't hold a file lock.
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            // A missing, locked, or corrupt image falls back to generated initials.
            return null;
        }
    }
}
