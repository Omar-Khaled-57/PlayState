using System.ComponentModel;
using System.Windows;
using PlayState.App.ViewModels;

namespace PlayState.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        FitToWorkArea();
        DataContext = new MainViewModel();
        WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// The shell must never open with its chrome off-screen. The work area is
    /// DPI-aware and excludes the taskbar, so the custom caption stays usable.
    /// </summary>
    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(900, Math.Max(320, area.Width - 32));
        MinHeight = Math.Min(600, Math.Max(240, area.Height - 32));
        Width = Math.Clamp(1440, MinWidth, Math.Max(MinWidth, area.Width - 48));
        Height = Math.Clamp(900, MinHeight, Math.Max(MinHeight, area.Height - 48));
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        MaxWidth = area.Width;
        MaxHeight = area.Height;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // A failed last save must not silently discard the user's edits.
        var workspace = (DataContext as MainViewModel)?.Workspace;
        if (workspace is not null && !workspace.FlushPendingSave())
        {
            e.Cancel = true;
        }

        base.OnClosing(e);
    }

    private void ProfileButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel main || !main.IsSignedIn)
        {
            return;
        }

        var dialog = new Views.ProfileWindow(main.Auth) { Owner = this };
        dialog.ShowDialog();

        // Refresh the top-corner avatar / name after any edits, then honor sign-out.
        main.RefreshAccount();
        if (dialog.SignOutRequested)
        {
            main.SignOut();
        }
    }

    private void MinimizeButton_OnClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeButton_OnClick(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized
        ? WindowState.Normal
        : WindowState.Maximized;
}
