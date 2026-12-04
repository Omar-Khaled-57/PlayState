using System.Windows;
using Microsoft.Win32;
using PlayState.App.Views;
using PlayState.Core.Storage;

namespace PlayState.App.Infrastructure;

/// <summary>
/// Picks a local image and then opens the 1:1 circular cropper. Returns the
/// path to a temporary cropped PNG, or null if the user cancelled. Callers
/// import the result (e.g. <c>PfpStorage.Import</c>) and can delete the temp.
/// </summary>
public static class PfpPicker
{
    public static string? PickAndCrop(Window? owner = null, string title = "Choose a profile picture")
    {
        owner ??= Application.Current?.MainWindow;

        var picker = new OpenFileDialog
        {
            Title = title,
            Filter = PfpStorage.ImageDialogFilter,
            CheckFileExists = true
        };

        var ok = owner is not null ? picker.ShowDialog(owner) : picker.ShowDialog();
        if (ok != true)
        {
            return null;
        }

        if (!PfpStorage.IsSupportedImage(picker.FileName))
        {
            throw new ArgumentException(
                "Unsupported image type. Choose a PNG, JPG, BMP, GIF, TIFF, or ICO file.");
        }

        var crop = new PfpCropWindow(picker.FileName)
        {
            Owner = owner,
            Title = "Crop profile picture"
        };

        return crop.ShowDialog() == true ? crop.CroppedImagePath : null;
    }
}
