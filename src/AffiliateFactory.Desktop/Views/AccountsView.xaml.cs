using System.Windows;
using System.Windows.Controls;
using AffiliateFactory.Desktop.ViewModels;

namespace AffiliateFactory.Desktop.Views;

public partial class AccountsView : UserControl
{
    public AccountsView() => InitializeComponent();

    private async void OnSaveGeminiKeyClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountsViewModel vm) return;
        var key = GeminiApiKeyBox.Password;
        GeminiApiKeyBox.Clear();
        await vm.SaveGeminiApiKeyFromBoxAsync(key);
    }

    private async void OnCompleteThreadsOAuthClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountsViewModel vm) return;
        var callback = ThreadsCallbackBox.Password;
        var secret = ThreadsSecretBox.Password;
        ThreadsCallbackBox.Clear();
        ThreadsSecretBox.Clear();
        await vm.CompleteThreadsOAuthFromBoxesAsync(callback, secret);
    }

    private async void OnDiscoverFacebookPagesClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountsViewModel vm) return;
        var userToken = FacebookUserTokenBox.Password;
        FacebookUserTokenBox.Clear();
        await vm.DiscoverFacebookPagesFromBoxAsync(userToken);
    }
}
