using System.Windows;
using System.Windows.Controls;
using AffiliateFactory.Desktop.ViewModels;
using Microsoft.Win32;

namespace AffiliateFactory.Desktop.Views;

public partial class ProductsView : UserControl
{
    public ProductsView() => InitializeComponent();

    private async void OnPickLocalImageClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ProductsViewModel vm) return;
        var dialog = new OpenFileDialog
        {
            Title = "Chọn ảnh sản phẩm (PNG, JPG, WEBP ≤ 5 MB)",
            Filter = "Tệp ảnh (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
            Multiselect = true
        };

        if (dialog.ShowDialog() == true)
        {
            foreach (var file in dialog.FileNames)
                await vm.AddLocalImageAsync(file);
        }
    }

    private void OnRemoveLocalImageClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProductsViewModel vm && sender is Button { Tag: string path })
            vm.RemoveLocalImage(path);
    }
}
