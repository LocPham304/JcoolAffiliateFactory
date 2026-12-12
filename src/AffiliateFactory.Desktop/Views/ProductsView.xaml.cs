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

    private async void OnImportCsvClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ProductsViewModel vm) return;
        var dialog = new OpenFileDialog
        {
            Title = "Chọn tệp CSV danh sách ứng viên sản phẩm (UTF-8 / UTF-8 BOM)",
            Filter = "Tệp CSV (*.csv)|*.csv|Tất cả tệp (*.*)|*.*",
            Multiselect = false
        };

        if (dialog.ShowDialog() == true)
            await vm.Hunter.PreviewCsvFileAsync(dialog.FileName);
    }

    private void OnDownloadCsvTemplateClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ProductsViewModel vm) return;
        var dialog = new SaveFileDialog
        {
            Title = "Lưu tệp mẫu CSV Product Hunter (UTF-8 BOM)",
            Filter = "Tệp CSV (*.csv)|*.csv",
            FileName = "jcool-product-hunter-template.csv"
        };

        if (dialog.ShowDialog() == true)
            vm.Hunter.SaveCsvTemplateToFile(dialog.FileName);
    }
}
