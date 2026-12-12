using System.Windows;
using System.Windows.Controls;
using AffiliateFactory.Desktop.ViewModels;

namespace AffiliateFactory.Desktop.Views;

public partial class ContentView : UserControl
{
    public ContentView() => InitializeComponent();

    private void OnSelectVariantButtonClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is ContentViewModel vm && sender is Button { Tag: ContentDraftRowViewModel variant })
        {
            vm.ActiveDraft = variant;
        }
    }
}
