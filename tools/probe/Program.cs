// Temporary (decision 048): the drawn elements at several moments, in one picture.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nirapotta.App;
internal static class P
{
    [STAThread]
    private static void Main(string[] a)
    {
        var teal = (Brush)new BrushConverter().ConvertFrom("#0F766E")!;
        var green = (Brush)new BrushConverter().ConvertFrom("#15803D")!;
        var row = new WrapPanel { Width = 900, Background = Brushes.White };
        var radar = new RadarSweep { Width = 168, Height = 168, Brush = teal, Margin = new Thickness(20), Visibility = Visibility.Visible };
        row.Children.Add(radar);
        foreach (var p in new[] { 0.1, 0.35, 0.55, 0.7, 0.85, 1.0 }) row.Children.Add(new TickBadge { Width = 72, Height = 72, Progress = p, Brush = green, Margin = new Thickness(20) });
        foreach (var p in new[] { 0.0, 0.3, 0.6, 1.0 }) row.Children.Add(new PulseDot { Width = 48, Height = 48, Beat = p, Brush = green, Margin = new Thickness(20) });
        row.Measure(new Size(900, 600)); row.Arrange(new Rect(0, 0, 900, row.DesiredSize.Height));
        var bmp = new RenderTargetBitmap(900, (int)row.DesiredSize.Height, 96, 96, PixelFormats.Pbgra32); bmp.Render(row);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using var f = File.Create(a[0]); png.Save(f);
    }
}
