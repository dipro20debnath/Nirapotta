using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Nirapotta.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
    }
}
