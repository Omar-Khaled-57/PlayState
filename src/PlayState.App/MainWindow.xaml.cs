using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PlayState.App.ViewModels;

namespace PlayState.App;

public partial class MainWindow : Window
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 2;

    public MainWindow()
    {
        InitializeComponent();
        FitToWorkArea();
        DataContext = new MainViewModel();
        WindowState = WindowState.Maximized;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }

    /// <summary>
    /// Windows maximizes a WindowStyle=None window to the whole monitor, including
    /// the taskbar, and offsets its frame by the invisible resize border. Borrow
    /// that border size from Windows' own maximized bounds and apply it to the
    /// monitor's work area so the visible window fills all available width and
    /// height without covering the taskbar or leaving a gap at the edges.
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmGetMinMaxInfo)
        {
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref monitorInfo))
            {
                var maxInfo = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                var borderX = Math.Max(0, (maxInfo.MaxSize.X - (monitorInfo.Monitor.Right - monitorInfo.Monitor.Left)) / 2);
                var borderY = Math.Max(0, (maxInfo.MaxSize.Y - (monitorInfo.Monitor.Bottom - monitorInfo.Monitor.Top)) / 2);

                maxInfo.MaxPosition.X = monitorInfo.WorkArea.Left - borderX;
                maxInfo.MaxPosition.Y = monitorInfo.WorkArea.Top - borderY;
                maxInfo.MaxSize.X = monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left + borderX * 2;
                maxInfo.MaxSize.Y = monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top + borderY * 2;
                Marshal.StructureToPtr(maxInfo, lParam, false);
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// The shell must never open with its chrome off-screen. The work area is
    /// DPI-aware and excludes the taskbar, so the custom caption stays usable.
    /// No MaxWidth/MaxHeight clamp: WindowChrome's maximized frame is offset by
    /// the invisible resize border, so clamping to the work area leaves a gap
    /// along the right and bottom edges instead of filling the screen width.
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

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point Reserved;
        public Point MaxSize;
        public Point MaxPosition;
        public Point MinTrackSize;
        public Point MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect WorkArea;
        public uint Flags;
    }
}
