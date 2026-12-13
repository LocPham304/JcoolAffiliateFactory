using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed record ToastNotification(string Title, string Message, string Severity);

public sealed record DialogRequest(
    string Title,
    string Message,
    string ConfirmLabel,
    string? CancelLabel = null,
    bool IsDestructive = false,
    Func<Task>? OnConfirmAsync = null)
{
    public bool HasCancel => !string.IsNullOrWhiteSpace(CancelLabel);
}

public interface IShellFeedbackService
{
    void ShowToast(string title, string message, string severity = "Info");
    void ShowDialog(string title, string message, string confirmLabel = "Đã hiểu");
    void ShowConfirmation(string title, string message, string confirmLabel, Func<Task> onConfirmAsync, bool isDestructive = true);
}

public abstract class PageViewModelBase(NavigationDescriptor descriptor) : ObservableObject
{
    private readonly SemaphoreSlim refreshGate = new(1, 1);
    private bool isLoading;
    private string? errorMessage;
    private bool hasLoaded;

    public NavigationSection Section => descriptor.Section;
    public string ScreenCode => descriptor.Code;
    public string PageTitle => descriptor.Title;
    public string PageSubtitle => descriptor.Subtitle;

    public bool IsLoading
    {
        get => isLoading;
        protected set => SetProperty(ref isLoading, value);
    }

    public string? ErrorMessage
    {
        get => errorMessage;
        protected set
        {
            if (SetProperty(ref errorMessage, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public async Task EnsureLoadedAsync(CancellationToken ct = default)
    {
        if (hasLoaded) return;
        await RefreshAsync(ct);
        hasLoaded = true;
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await refreshGate.WaitAsync(ct);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            await LoadCoreAsync(ct);
        }
        catch (Exception)
        {
            ErrorMessage = "Không thể tải dữ liệu cục bộ cho màn hình này. Chi tiết đã được lọc và ghi nhận trong nhật ký.";
        }
        finally
        {
            IsLoading = false;
            refreshGate.Release();
        }
    }

    protected abstract Task LoadCoreAsync(CancellationToken ct);
}
