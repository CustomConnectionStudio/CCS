using System.Windows;
using Ccs.Desktop.ViewModels;

namespace Ccs.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        Loaded += async (_, _) => await _vm.StartAsync();
        Closed += (_, _) => _vm.Dispose();
    }
}
