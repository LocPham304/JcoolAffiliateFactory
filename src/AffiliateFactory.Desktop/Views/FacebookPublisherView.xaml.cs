using System.Windows;
using System.Windows.Controls;
using AffiliateFactory.Desktop.ViewModels;
using Microsoft.Win32;

namespace AffiliateFactory.Desktop.Views;

public partial class FacebookPublisherView : UserControl
{
    public FacebookPublisherView() => InitializeComponent();

    private void ChoosePhoto(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Ảnh JPEG, PNG|*.jpg;*.jpeg;*.png", CheckFileExists = true };
        if (DataContext is FacebookPublisherViewModel vm && dialog.ShowDialog(Window.GetWindow(this)) == true)
            vm.SelectPhoto(dialog.FileName);
    }
}
