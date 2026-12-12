using System.Windows;
using AffiliateFactory.Desktop.ViewModels;

namespace AffiliateFactory.Desktop;

public partial class MainWindow : Window
{
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
