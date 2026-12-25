using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace ProfileMatcher.App;

/// <summary>
/// Shows an image. By default it is fitted into the space that is available. "Enlarge" shows it at full size
/// with horizontal and vertical scroll bars; +/- and Ctrl + mouse wheel zoom. The same control is used in the
/// Original tab and in the popup window.
/// </summary>
public partial class ImageViewerControl : UserControl
{
    private const double MinZoom = 0.1;
    private const double MaxZoom = 8.0;

    private BitmapSource? _source;
    /// <summary>null = fit to the available space.</summary>
    private double? _zoom;

    public ImageViewerControl()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateZoomText();
    }

    /// <summary>Raised by the "Open in popup window" button.</summary>
    public event EventHandler? PopupRequested;

    public BitmapSource? Source => _source;

    public bool ShowPopupButton
    {
        get => PopupButton.Visibility == Visibility.Visible;
        set => PopupButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Shows the image (fitted), or the message when there is no image.</summary>
    public void SetImage(BitmapSource? image, string message = "")
    {
        _source = image;
        Img.Source = image;
        Message.Text = image is null ? message : "";
        Bar.IsEnabled = image is not null;
        ShowFit();
    }

    public void Clear() => SetImage(null);

    private void ShowFit()
    {
        _zoom = null;
        Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Img.Stretch = System.Windows.Media.Stretch.Uniform;
        Img.StretchDirection = System.Windows.Controls.StretchDirection.DownOnly;
        Img.ClearValue(WidthProperty);
        Img.ClearValue(HeightProperty);
        UpdateZoomText();
    }

    private void ShowZoom(double zoom)
    {
        if (_source is null)
            return;
        _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Img.Stretch = System.Windows.Media.Stretch.Fill;
        Img.StretchDirection = System.Windows.Controls.StretchDirection.Both;
        Img.Width = _source.PixelWidth * _zoom.Value;
        Img.Height = _source.PixelHeight * _zoom.Value;
        UpdateZoomText();
    }

    /// <summary>The scale at which the whole image fits (never above 100%).</summary>
    private double FitScale()
    {
        if (_source is null || Scroller.ActualWidth < 1 || Scroller.ActualHeight < 1)
            return 1.0;
        return Math.Min(1.0, Math.Min(Scroller.ActualWidth / _source.PixelWidth, Scroller.ActualHeight / _source.PixelHeight));
    }

    private void UpdateZoomText() =>
        ZoomText.Text = _source is null ? "" : _zoom is null ? $"Fit ({FitScale():P0})" : $"{_zoom.Value:P0}";

    private void Fit_Click(object sender, RoutedEventArgs e) => ShowFit();

    private void Actual_Click(object sender, RoutedEventArgs e) => ShowZoom(1.0);

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ShowZoom((_zoom ?? FitScale()) * 1.25);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ShowZoom((_zoom ?? FitScale()) * 0.8);

    private void Popup_Click(object sender, RoutedEventArgs e) => PopupRequested?.Invoke(this, EventArgs.Empty);

    private void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_source is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return; // a plain wheel scrolls
        e.Handled = true;
        ShowZoom((_zoom ?? FitScale()) * (e.Delta > 0 ? 1.15 : 1 / 1.15));
    }
}
