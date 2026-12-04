using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PlayState.App.Views;

/// <summary>
/// 1:1 circular cropper. Loads a local image, lets the user drag + zoom to
/// align inside a square circle frame, and renders a square (with circular
/// transparent corners) PNG to a temp file. <see cref="CroppedImagePath"/>
/// is set when the dialog returns true.
/// </summary>
public partial class PfpCropWindow : Window
{
    private const double FrameSize = 320;
    private const int OutputSize = 1024;

    private readonly BitmapSource _source;
    private readonly double _sourceWidth;
    private readonly double _sourceHeight;

    private double _scale = 1;
    private double _tx;
    private double _ty;
    private double _minScale = 0.1;
    private double _maxScale = 8;

    private bool _dragging;
    private Point _dragStart;
    private double _dragStartTx;
    private double _dragStartTy;
    private bool _suppressZoom;

    public PfpCropWindow(string imagePath)
    {
        InitializeComponent();

        _source = LoadSource(imagePath);
        _sourceWidth = Math.Max(1, _source.PixelWidth);
        _sourceHeight = Math.Max(1, _source.PixelHeight);

        Pic.Source = _source;
        Pic.Width = _sourceWidth;
        Pic.Height = _sourceHeight;

        // Start "cover" so the image fills the 1:1 circle, centered.
        _scale = Math.Max(FrameSize / _sourceWidth, FrameSize / _sourceHeight);
        // Keep the source covering the square crop at every zoom level.
        // A smaller scale reveals transparent bands at the top/bottom or sides.
        _minScale = _scale;
        _maxScale = _scale * 8;
        _tx = (FrameSize - _sourceWidth * _scale) / 2;
        _ty = (FrameSize - _sourceHeight * _scale) / 2;

        _suppressZoom = true;
        Zoom.Minimum = _minScale;
        Zoom.Maximum = _maxScale;
        Zoom.Value = _scale;
        _suppressZoom = false;

        ClampOffset();
        ApplyTransform();
    }

    /// <summary>Path to the cropped 1:1 PNG (set when DialogResult == true).</summary>
    public string? CroppedImagePath { get; private set; }

    private static BitmapSource LoadSource(string path)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bitmap.UriSource = new Uri(Path.GetFullPath(path));
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ApplyTransform()
    {
        ScaleT.ScaleX = _scale;
        ScaleT.ScaleY = _scale;
        TranslateT.X = _tx;
        TranslateT.Y = _ty;
    }

    private void ClampOffset()
    {
        // Keep the image covering the frame on every edge.
        var minTx = FrameSize - _sourceWidth * _scale;
        var minTy = FrameSize - _sourceHeight * _scale;
        _tx = Math.Clamp(_tx, Math.Min(minTx, 0), 0);
        _ty = Math.Clamp(_ty, Math.Min(minTy, 0), 0);
    }

    private void SetScale(double value)
    {
        var old = _scale;
        if (old <= 0)
        {
            return;
        }

        var newScale = Math.Clamp(value, _minScale, _maxScale);
        var cx = FrameSize / 2;
        var cy = FrameSize / 2;

        // Zoom around the frame center.
        _tx = cx + (_tx - cx) * (newScale / old);
        _ty = cy + (_ty - cy) * (newScale / old);
        _scale = newScale;

        ClampOffset();
        ApplyTransform();
    }

    private void TopBar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch (InvalidOperationException) { /* not a real drag */ }
        }
    }

    // ---- drag pan ----

    private void Frame_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _dragStart = e.GetPosition(Frame);
        _dragStartTx = _tx;
        _dragStartTy = _ty;
        Frame.CaptureMouse();
    }

    private void Frame_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        Frame.ReleaseMouseCapture();
    }

    private void Frame_OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        var pos = e.GetPosition(Frame);
        _tx = _dragStartTx + (pos.X - _dragStart.X);
        _ty = _dragStartTy + (pos.Y - _dragStart.Y);
        ClampOffset();
        ApplyTransform();
    }

    private void Frame_OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        StepZoom(e.Delta > 0 ? 1.12 : 1 / 1.12);
        e.Handled = true;
    }

    // ---- zoom ----

    private void Zoom_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressZoom)
        {
            return;
        }

        SetScale(e.NewValue);
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => StepZoom(1.2);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => StepZoom(1 / 1.2);

    private void StepZoom(double factor)
    {
        _suppressZoom = true;
        Zoom.Value = Math.Clamp(_scale * factor, _minScale, _maxScale);
        _suppressZoom = false;
        SetScale(Zoom.Value);
    }

    // ---- output ----

    private void UsePicture_Click(object sender, RoutedEventArgs e)
    {
        CroppedImagePath = RenderCroppedPng();
        // Setting DialogResult also closes a ShowDialog window; fall back to
        // Close() if (defensively) not shown modally.
        try
        {
            DialogResult = true;
        }
        catch (InvalidOperationException)
        {
            Close();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            DialogResult = false;
        }
        catch (InvalidOperationException)
        {
            Close();
        }
    }

    /// <summary>
    /// Computes the 1:1 source rect from the current transform and renders a
    /// square PNG with circular transparent corners.
    /// </summary>
    private string RenderCroppedPng()
    {
        // Render the same _scale/_tx/_ty transform shown on screen, clipped
        // to a square output, then masked to a circle. No source-rect clamping
        // needed: anything outside the source simply renders transparent.
        var bitmap = new RenderTargetBitmap(OutputSize, OutputSize, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        var k = OutputSize / FrameSize; // frame units -> output pixels
        var rect = new Rect(
            _tx * k,
            _ty * k,
            _sourceWidth * _scale * k,
            _sourceHeight * _scale * k);

        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, OutputSize, OutputSize)));
            dc.PushClip(new EllipseGeometry(new Rect(0, 0, OutputSize, OutputSize)));
            dc.DrawImage(_source, rect);
            dc.Pop();
            dc.Pop();
        }

        bitmap.Render(visual);

        var temp = Path.Combine(Path.GetTempPath(), $"PlayState-crop-{Guid.NewGuid():N}.png");
        using (var stream = File.Create(temp))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(stream);
        }

        return temp;
    }
}
