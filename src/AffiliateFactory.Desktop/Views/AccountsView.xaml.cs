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

    private async void OnConnectThreads(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountsViewModel vm || vm.IsBusy) return;
        var secret = ThreadsSecretBox.Password;
        ThreadsSecretBox.Clear();
        ThreadsCallbackBox.Clear();
        await vm.ConnectThreadsAsync(secret);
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

    private async void OnRefreshThreads(object sender, RoutedEventArgs e)
    {
        var token = ThreadsLongBox.Password;
        ThreadsLongBox.Clear();
        if (DataContext is AccountsViewModel vm) await vm.RefreshThreadsAsync(token);
    }

    private void OnManageThreads(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.threads.com/settings/account") { UseShellExecute = true }); }
        catch { MessageBox.Show("Mở Threads → Tài khoản → Quyền trên trang web để thu hồi."); }
    }

    private async void OnFacebookLogin(object sender, RoutedEventArgs e)
    {
        var secret = FacebookSecret.Password;
        FacebookSecret.Clear();
        if (DataContext is AccountsViewModel vm && FacebookValidated.IsChecked == true)
            await vm.ConnectFacebookAsync(secret);
    }

    private async void OnDiscoverFacebookPagesClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountsViewModel vm) return;
        var userToken = FacebookUserTokenBox.Password;
        FacebookUserTokenBox.Clear();
        await vm.DiscoverFacebookPagesFromBoxAsync(userToken);
    }
}
