using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class AffiliateLinkRowViewModel(AffiliateLinkViewItem item)
{
    public AffiliateLinkViewItem Item { get; } = item;
    public string Id => Item.Link.Id;
    public string ProductTitle => Item.ProductTitle;
    public string Marketplace => Item.Marketplace;
    public string ProviderName => Item.Link.ProviderName;
    public string ConvertedUrl => Item.Link.ConvertedUrl ?? "";
    public string CommissionPercentDisplay => Item.Link.CommissionPercent is { } p ? $"{p:0.##}%" : "Chưa rõ";
    public string EstimatedCommissionDisplay => Item.DisplayEstimatedCommissionVnd is { } v ? $"{v:N0} ₫" : "Chưa khả dụng";
    public string EligibilityDisplay => Item.Link.EligibilityStatus.ToString();
    public string MethodDisplay => Item.Link.IsArchived ? "Đã lưu trữ" : $"{Item.Link.ConversionMethod} · {Item.Link.VerificationStatus}";
    public string NotesDisplay => Item.Link.Notes ?? "";
}

public sealed class AffiliateLinksViewModel : PageViewModelBase
{
    private readonly AffiliateLinkService linkService;
    private readonly ProductService productService;
    private readonly IShellFeedbackService feedback;

    private Product? selectedProduct;
    private string? editingLinkId;
    private string convertedUrlInput = "";
    private string commissionPercentInput = "";
    private string estimatedCommissionInput = "";
    private string notesInput = "";
    private string? formError;

    private string searchQuery = "";
    private string selectedEligibilityFilter = "Tất cả trạng thái";
    private bool includeArchived;
    private AffiliateLinkRowViewModel? selectedLink;

    private string grossCommissionPreview = "Chưa khả dụng (cần Giá SP và Hoa hồng %)";
    private string providerEstimatePreview = "Chưa nhập";

    public AffiliateLinksViewModel(
        AffiliateLinkService linkService,
        ProductService productService,
        IShellFeedbackService feedback)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.AffiliateLinks))
    {
        this.linkService = linkService;
        this.productService = productService;
        this.feedback = feedback;

        CatalogProducts = [];
        Links = [];
        EligibilityFilters = ["Tất cả trạng thái", "Blocked", "Unverified", "Confirmed"];

        OpenMuasamLinksCommand = new RelayCommand(OpenMuasamWebsite);
        CopyOriginalUrlCommand = new RelayCommand(CopyOriginalUrl, () => SelectedProduct != null);
        PasteConvertedUrlCommand = new RelayCommand(PasteConvertedUrlFromClipboard);
        SaveLinkCommand = new AsyncRelayCommand(SaveLinkAsync, () => SelectedProduct != null);
        CancelEditCommand = new RelayCommand(ResetForm, () => IsEditingLink);
        CopySelectedAffiliateUrlCommand = new RelayCommand(CopySelectedAffiliateUrl, () => SelectedLink != null);
        EditSelectedLinkCommand = new RelayCommand(LoadSelectedIntoForm, () => SelectedLink != null);
        ToggleArchiveLinkCommand = new AsyncRelayCommand(ToggleArchiveSelectedAsync, () => SelectedLink != null);

        this.productService.CatalogChanged += (_, _) => _ = RefreshAsync();
        this.linkService.LinksChanged += (_, _) => _ = RefreshAsync();
    }

    public ObservableCollection<Product> CatalogProducts { get; }
    public ObservableCollection<AffiliateLinkRowViewModel> Links { get; }
    public IReadOnlyList<string> EligibilityFilters { get; }

    public RelayCommand OpenMuasamLinksCommand { get; }
    public RelayCommand CopyOriginalUrlCommand { get; }
    public RelayCommand PasteConvertedUrlCommand { get; }
    public AsyncRelayCommand SaveLinkCommand { get; }
    public RelayCommand CancelEditCommand { get; }
    public RelayCommand CopySelectedAffiliateUrlCommand { get; }
    public RelayCommand EditSelectedLinkCommand { get; }
    public AsyncRelayCommand ToggleArchiveLinkCommand { get; }

    public string ProviderUrl => linkService.ProviderCapabilities.ProviderUrl;
    public string CapabilitiesSummary => linkService.ProviderCapabilities.StatusSummary;

    public Product? SelectedProduct
    {
        get => selectedProduct;
        set
        {
            if (SetProperty(ref selectedProduct, value))
            {
                OnPropertyChanged(nameof(SelectedProductOriginalUrl));
                OnPropertyChanged(nameof(SelectedProductPriceText));
                CopyOriginalUrlCommand.NotifyCanExecuteChanged();
                SaveLinkCommand.NotifyCanExecuteChanged();
                UpdateCommissionPreview();
            }
        }
    }

    public string SelectedProductOriginalUrl => SelectedProduct?.SourceUrl ?? "";
    public string SelectedProductPriceText => SelectedProduct?.CurrentPriceVnd is { } p
        ? $"Giá sản phẩm: {p:N0} ₫"
        : "Giá sản phẩm: Chưa rõ (sẽ giữ ước tính gộp ở trạng thái Chưa khả dụng)";

    public bool IsEditingLink => !string.IsNullOrWhiteSpace(editingLinkId);
    public string SaveButtonLabel => IsEditingLink ? "Cập nhật liên kết" : "Lưu liên kết Affiliate";

    public string ConvertedUrlInput { get => convertedUrlInput; set => SetProperty(ref convertedUrlInput, value); }

    public string CommissionPercentInput
    {
        get => commissionPercentInput;
        set { if (SetProperty(ref commissionPercentInput, value)) UpdateCommissionPreview(); }
    }

    public string EstimatedCommissionInput
    {
        get => estimatedCommissionInput;
        set { if (SetProperty(ref estimatedCommissionInput, value)) UpdateCommissionPreview(); }
    }

    public string NotesInput { get => notesInput; set => SetProperty(ref notesInput, value); }

    public string? FormError
    {
        get => formError;
        private set
        {
            if (SetProperty(ref formError, value))
                OnPropertyChanged(nameof(HasFormError));
        }
    }

    public bool HasFormError => !string.IsNullOrWhiteSpace(FormError);

    public string GrossCommissionPreview { get => grossCommissionPreview; private set => SetProperty(ref grossCommissionPreview, value); }
    public string ProviderEstimatePreview { get => providerEstimatePreview; private set => SetProperty(ref providerEstimatePreview, value); }

    public string SearchQuery
    {
        get => searchQuery;
        set { if (SetProperty(ref searchQuery, value)) _ = ReloadLinksAsync(); }
    }

    public string SelectedEligibilityFilter
    {
        get => selectedEligibilityFilter;
        set { if (SetProperty(ref selectedEligibilityFilter, value)) _ = ReloadLinksAsync(); }
    }

    public bool IncludeArchived
    {
        get => includeArchived;
        set { if (SetProperty(ref includeArchived, value)) _ = ReloadLinksAsync(); }
    }

    public AffiliateLinkRowViewModel? SelectedLink
    {
        get => selectedLink;
        set
        {
            if (SetProperty(ref selectedLink, value))
            {
                OnPropertyChanged(nameof(HasSelectedLink));
                OnPropertyChanged(nameof(ArchiveLinkLabel));
                CopySelectedAffiliateUrlCommand.NotifyCanExecuteChanged();
                EditSelectedLinkCommand.NotifyCanExecuteChanged();
                ToggleArchiveLinkCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedLink => SelectedLink != null;
    public bool IsEmpty => Links.Count == 0;
    public string ArchiveLinkLabel => SelectedLink?.Item.Link.IsArchived == true ? "Khôi phục" : "Lưu trữ";

    public async Task SelectProductByIdAsync(string productId)
    {
        await EnsureLoadedAsync();
        SelectedProduct = CatalogProducts.FirstOrDefault(p => p.Id == productId) ?? SelectedProduct;
    }

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var items = await productService.QueryProductsAsync(includeArchived: false, ct: ct);
        var prevProductId = SelectedProduct?.Id;
        CatalogProducts.Clear();
        foreach (var item in items)
            CatalogProducts.Add(item.Product);

        SelectedProduct = CatalogProducts.FirstOrDefault(p => p.Id == prevProductId) ?? CatalogProducts.FirstOrDefault();
        await ReloadLinksAsync(ct);
    }

    private async Task ReloadLinksAsync(CancellationToken ct = default)
    {
        var rows = await linkService.QueryLinksAsync(SearchQuery, null, SelectedEligibilityFilter, IncludeArchived, ct);
        var prevId = SelectedLink?.Id;
        Links.Clear();
        foreach (var row in rows)
            Links.Add(new AffiliateLinkRowViewModel(row));
        SelectedLink = Links.FirstOrDefault(l => l.Id == prevId) ?? Links.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void OpenMuasamWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ProviderUrl) { UseShellExecute = true });
        }
        catch
        {
            FormError = $"Không thể mở trình duyệt mặc định. Hãy truy cập thủ công {ProviderUrl}.";
        }
    }

    private void CopyOriginalUrl()
    {
        if (SelectedProduct == null) return;
        try
        {
            Clipboard.SetText(SelectedProduct.SourceUrl);
            feedback.ShowToast("Đã sao chép URL gốc", "Hãy dán vào trang vyto.muasam.pro/app/links để chuyển đổi thủ công.", "Info");
        }
        catch
        {
            FormError = "Không thể truy cập Clipboard hệ thống.";
        }
    }

    private void PasteConvertedUrlFromClipboard()
    {
        try
        {
            if (Clipboard.ContainsText())
                ConvertedUrlInput = Clipboard.GetText().Trim();
        }
        catch
        {
            FormError = "Không thể đọc nội dung từ Clipboard.";
        }
    }

    private void CopySelectedAffiliateUrl()
    {
        if (SelectedLink == null || string.IsNullOrWhiteSpace(SelectedLink.ConvertedUrl)) return;
        try
        {
            Clipboard.SetText(SelectedLink.ConvertedUrl);
            feedback.ShowToast("Đã sao chép URL Affiliate", $"Giữ nguyên đầy đủ tham số phân bổ cho '{SelectedLink.ProductTitle}'.", "Success");
        }
        catch
        {
            FormError = "Không thể truy cập Clipboard hệ thống.";
        }
    }

    private async Task SaveLinkAsync()
    {
        FormError = null;
        if (SelectedProduct == null)
        {
            FormError = "Vui lòng chọn sản phẩm trong kho trước khi lưu liên kết affiliate.";
            return;
        }
        if (!TryParseDecimal(CommissionPercentInput, out var pct))
        {
            FormError = "Phần trăm hoa hồng không hợp lệ (nhập 0 đến 100 hoặc để trống).";
            return;
        }
        if (!TryParseDecimal(EstimatedCommissionInput, out var estVnd))
        {
            FormError = "Hoa hồng ước tính (VND) không hợp lệ (nhập số không âm hoặc để trống).";
            return;
        }

        try
        {
            var wasEdit = IsEditingLink;
            var saved = await linkService.SaveLinkAsync(new AffiliateLinkUpsertRequest(
                Id: editingLinkId,
                ProductId: SelectedProduct.Id,
                ProviderName: AffiliateLinkService.DefaultProviderName,
                ConvertedUrl: ConvertedUrlInput,
                CommissionPercent: pct,
                ProviderReportedEstimatedVnd: estVnd,
                Notes: NotesInput));

            ResetForm();
            await ReloadLinksAsync();
            SelectedLink = Links.FirstOrDefault(l => l.Id == saved.Id);
            feedback.ShowToast(
                wasEdit ? "Đã cập nhật liên kết Affiliate" : "Đã lưu liên kết Affiliate",
                $"Giữ nguyên URL chuyển đổi · Trạng thái công khai: {saved.EligibilityStatus} (ManualOnly).",
                "Success");
        }
        catch (Exception ex)
        {
            FormError = ex.Message;
        }
    }

    private void LoadSelectedIntoForm()
    {
        if (SelectedLink == null) return;
        var link = SelectedLink.Item.Link;
        editingLinkId = link.Id;
        SelectedProduct = CatalogProducts.FirstOrDefault(p => p.Id == link.ProductId) ?? SelectedProduct;
        ConvertedUrlInput = link.ConvertedUrl ?? "";
        CommissionPercentInput = link.CommissionPercent?.ToString(CultureInfo.InvariantCulture) ?? "";
        EstimatedCommissionInput = link.EstimatedCommissionVnd?.ToString(CultureInfo.InvariantCulture) ?? "";
        NotesInput = link.Notes ?? "";
        FormError = null;
        OnPropertyChanged(nameof(IsEditingLink));
        OnPropertyChanged(nameof(SaveButtonLabel));
        CancelEditCommand.NotifyCanExecuteChanged();
        UpdateCommissionPreview();
    }

    private void ResetForm()
    {
        editingLinkId = null;
        ConvertedUrlInput = "";
        CommissionPercentInput = "";
        EstimatedCommissionInput = "";
        NotesInput = "";
        FormError = null;
        OnPropertyChanged(nameof(IsEditingLink));
        OnPropertyChanged(nameof(SaveButtonLabel));
        CancelEditCommand.NotifyCanExecuteChanged();
        UpdateCommissionPreview();
    }

    private async Task ToggleArchiveSelectedAsync()
    {
        if (SelectedLink == null) return;
        var link = SelectedLink.Item.Link;
        await linkService.SetArchivedAsync(link.Id, !link.IsArchived);
        await ReloadLinksAsync();
        feedback.ShowToast(link.IsArchived ? "Đã khôi phục liên kết" : "Đã lưu trữ liên kết", SelectedLink?.ProductTitle ?? "", "Info");
    }

    private void UpdateCommissionPreview()
    {
        if (!TryParseDecimal(CommissionPercentInput, out var pct) || !TryParseDecimal(EstimatedCommissionInput, out var rep))
        {
            GrossCommissionPreview = "Đầu vào số chưa hợp lệ";
            ProviderEstimatePreview = "Đầu vào số chưa hợp lệ";
            return;
        }

        try
        {
            var calc = linkService.PreviewCommission(SelectedProduct?.CurrentPriceVnd, pct, rep);
            GrossCommissionPreview = calc.EstimatedGrossCommissionVnd is { } gross
                ? $"{gross:N0} ₫ (Giá × {pct:0.##}% · ước tính gộp)"
                : "Chưa khả dụng (cần Giá SP và Hoa hồng %)";
            ProviderEstimatePreview = calc.ProviderReportedEstimatedVnd is { } prov
                ? $"{prov:N0} ₫ (nhập tay từ nhà cung cấp)"
                : "Chưa nhập";
        }
        catch (InvalidDataException ex)
        {
            GrossCommissionPreview = ex.Message;
            ProviderEstimatePreview = "Kiểm tra lại giá trị";
        }
    }

    private static bool TryParseDecimal(string raw, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        var clean = raw.Trim().Replace(",", "").Replace("_", "");
        if (decimal.TryParse(clean, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            value = parsed;
            return true;
        }
        return false;
    }
}
