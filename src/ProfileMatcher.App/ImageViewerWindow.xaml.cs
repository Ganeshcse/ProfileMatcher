using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace ProfileMatcher.App;

/// <summary>The image in a window of its own. Esc closes it.</summary>
public partial class ImageViewerWindow : Window
{
    public ImageViewerWindow(BitmapSource image, string title)
    {
        InitializeComponent();
        Title = title;
        Viewer.SetImage(image);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
    }
}
