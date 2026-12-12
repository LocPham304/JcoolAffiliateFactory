using System.Windows;
using System.Windows.Media;
using AffiliateFactory.Desktop.ViewModels;

namespace AffiliateFactory.Desktop;

public partial class MainWindow : Window
{
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        StateChanged += OnWindowStateChanged;
        UpdateWindowChromeState();
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateWindowChromeState();

    private void UpdateWindowChromeState()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        // Compensate Windows invisible resize margin when maximized so content never clips off-screen
        RootFrame.Padding = isMaximized ? new Thickness(7) : new Thickness(0);
        RootFrame.BorderThickness = isMaximized ? new Thickness(0) : new Thickness(1);
        if (TryFindResource(isMaximized ? "IconRestore" : "IconMaximize") is Geometry icon)
            MaxRestoreIcon.Data = icon;
    }
}
