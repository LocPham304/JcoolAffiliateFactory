using System.Collections.ObjectModel;
using System.Globalization;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class ProductRowViewModel(CatalogProductItem item)
{
    public CatalogProductItem Item { get; } = item;
    public string Id => Item.Product.Id;
    public string ProductKey => Item.Product.ProductKey;
    public string Marketplace => Item.Product.Marketplace;
    public string TitleDisplay => Item.Product.Title ?? "(Chưa rõ tiêu đề)";
    public string CategoryDisplay => Item.Product.Category ?? "Chưa phân loại";
    public string PriceDisplay => Item.Product.CurrentPriceVnd is { } p ? $"{p:N0} ₫" : "Chưa rõ";
    public string OriginalPriceDisplay => Item.Product.OriginalPriceVnd is { } p ? $"{p:N0} ₫" : "Không có";
    public string EstimatedCommissionDisplay => Item.BestEstimatedCommissionVnd is { } c ? $"{c:N0} ₫" : "Chưa rõ";
    public string AffiliateBadge => Item.HasAffiliateLink ? $"{Item.AffiliateLinkCount} link" : "Chưa có";
    public string EligibilityDisplay => Item.HasAffiliateLink ? Item.BestEligibilityStatus.ToString() : "Blocked";
    public string StatusDisplay => Item.Product.IsArchived ? "Đã lưu trữ" : Item.Product.MetadataStatus == MetadataStatus.ManualVerified ? "Đã rà soát" : "Chưa rà soát";
    public string? ThumbnailPath => Item.PrimaryThumbnailPath;
    public bool HasThumbnail => !string.IsNullOrWhiteSpace(ThumbnailPath);
    public string LocalImageCountText => Item.Product.LocalImagePaths is { Count: > 0 } list
        ? $"{list.Count} ảnh cục bộ"
        : string.IsNullOrWhiteSpace(Item.Product.ImageUrl) ? "Chưa có ảnh" : "1 URL ảnh";
}

public sealed class ProductsViewModel : PageViewModelBase
{
    private readonly ProductService productService;
    private readonly AffiliateLinkService affiliateLinkService;
    private readonly INavigationService navigationService;
    private readonly IShellFeedbackService feedback;
    private int activeTabIndex;

    private string searchQuery = "";
    private string selectedMarketplace = "Tất cả sàn";
    private string selectedCategory = "Tất cả danh mục";
    private string selectedAffiliateFilter = "Tất cả liên kết";
    private string selectedSortOption = "Mới nhất";
    private bool includeArchived;

    private int totalActiveCount;
    private int withAffiliateCount;
    private int withoutAffiliateCount;
    private int archivedCount;

    private ProductRowViewModel? selectedProduct;

    // Editor dialog state
    private bool isEditorOpen;
    private bool isEditingExisting;
    private string? editingProductId;
    private string editorTitleHeading = "Thêm sản phẩm mới";
    private string formSourceUrl = "";
    private string formMarketplace = "Tự nhận diện";
    private string formTitle = "";
    private string formDescription = "";
    private string formCategory = "";
    private string formCurrentPrice = "";
    private string formOriginalPrice = "";
    private string formShopName = "";
    private string formImageUrl = "";
    private string formSpecifications = "";
    private string formNotes = "";
    private bool formMarkVerified = true;
    private string? formValidationError;

    public ProductsViewModel(
        ProductService productService,
        AffiliateLinkService affiliateLinkService,
        ProductHunterService productHunterService,
        ScoringViewModel scoring,
        INavigationService navigationService,
        IShellFeedbackService feedback)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Products))
    {
        this.productService = productService;
        this.affiliateLinkService = affiliateLinkService;
        this.navigationService = navigationService;
        this.feedback = feedback;
        Hunter = new ProductHunterViewModel(productHunterService, feedback);
        Scoring = scoring;
        productHunterService.CandidatesChanged += (_, _) => _ = RefreshAsync();

        Products = [];
        Categories = ["Tất cả danh mục"];
        FormLocalImages = [];

        Marketplaces = ["Tất cả sàn", "Shopee", "TikTokShop", "Lazada", "Other"];
        EditorMarketplaces = ["Tự nhận diện", "Shopee", "TikTokShop", "Lazada", "Other"];
        AffiliateFilters = ["Tất cả liên kết", "Đã có link Affiliate", "Chưa có link Affiliate"];
        SortOptions = ["Mới nhất", "Giá tăng dần", "Giá giảm dần", "Hoa hồng ước tính cao nhất"];

        OpenAddDialogCommand = new RelayCommand(OpenAddDialog);
        OpenEditDialogCommand = new RelayCommand(OpenEditDialog, () => SelectedProduct != null);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        SaveProductCommand = new AsyncRelayCommand(SaveProductAsync);
        ToggleArchiveCommand = new AsyncRelayCommand(ToggleArchiveSelectedAsync, () => SelectedProduct != null);
        RequestDeleteCommand = new RelayCommand(RequestDeleteSelected, () => SelectedProduct != null);
        OpenInAffiliateScreenCommand = new RelayCommand(OpenSelectedInAffiliateScreen, () => SelectedProduct != null);

        this.productService.CatalogChanged += (_, _) => _ = RefreshAsync();
        this.affiliateLinkService.LinksChanged += (_, _) => _ = RefreshAsync();
    }

    public ScoringViewModel Scoring { get; }

    public async Task FocusAsync(Core.Entities.ScoreTarget target)
    {
        if (target.Hunter)
        {
            Hunter.SelectedMarketplace = Hunter.Marketplaces[0];
            Hunter.SelectedStatusFilter = Hunter.StatusFilters[0];
            Hunter.SelectedSourceFilter = "Tất cả nguồn";
            Hunter.SelectedDuplicateFilter = Hunter.DuplicateFilters[0];
            Hunter.SearchQuery = "";
            await Hunter.LoadAsync();
            Hunter.SelectedCandidate = Hunter.Candidates.FirstOrDefault(x => x.Id == target.Id);
            ActiveTabIndex = 1;
        }
        else
        {
            SelectedMarketplace = Marketplaces[0];
            SelectedAffiliateFilter = AffiliateFilters[0];
            SelectedCategory = Categories[0];
            SearchQuery = "";
            await ReloadQueryAsync();
            SelectedProduct = Products.FirstOrDefault(x => x.Id == target.Id);
            ActiveTabIndex = 0;
        }
    }

    public ProductHunterViewModel Hunter { get; }
    public int ActiveTabIndex { get => activeTabIndex; set => SetProperty(ref activeTabIndex, value); }

    public ObservableCollection<ProductRowViewModel> Products { get; }
    public ObservableCollection<string> Categories { get; }
    public ObservableCollection<string> FormLocalImages { get; }

    public IReadOnlyList<string> Marketplaces { get; }
    public IReadOnlyList<string> EditorMarketplaces { get; }
    public IReadOnlyList<string> AffiliateFilters { get; }
    public IReadOnlyList<string> SortOptions { get; }

    public RelayCommand OpenAddDialogCommand { get; }
    public RelayCommand OpenEditDialogCommand { get; }
    public RelayCommand CloseEditorCommand { get; }
    public AsyncRelayCommand SaveProductCommand { get; }
    public AsyncRelayCommand ToggleArchiveCommand { get; }
    public RelayCommand RequestDeleteCommand { get; }
    public RelayCommand OpenInAffiliateScreenCommand { get; }

    public int TotalActiveCount { get => totalActiveCount; private set => SetProperty(ref totalActiveCount, value); }
    public int WithAffiliateCount { get => withAffiliateCount; private set => SetProperty(ref withAffiliateCount, value); }
    public int WithoutAffiliateCount { get => withoutAffiliateCount; private set => SetProperty(ref withoutAffiliateCount, value); }
    public int ArchivedCount { get => archivedCount; private set => SetProperty(ref archivedCount, value); }

    public string SearchQuery
    {
        get => searchQuery;
        set { if (SetProperty(ref searchQuery, value)) _ = ReloadQueryAsync(); }
    }

    public string SelectedMarketplace
    {
        get => selectedMarketplace;
        set { if (SetProperty(ref selectedMarketplace, value)) _ = ReloadQueryAsync(); }
    }

    public string SelectedCategory
    {
        get => selectedCategory;
        set { if (SetProperty(ref selectedCategory, value)) _ = ReloadQueryAsync(); }
    }

    public string SelectedAffiliateFilter
    {
        get => selectedAffiliateFilter;
        set { if (SetProperty(ref selectedAffiliateFilter, value)) _ = ReloadQueryAsync(); }
    }

    public string SelectedSortOption
    {
        get => selectedSortOption;
        set { if (SetProperty(ref selectedSortOption, value)) _ = ReloadQueryAsync(); }
    }

    public bool IncludeArchived
    {
        get => includeArchived;
        set { if (SetProperty(ref includeArchived, value)) _ = ReloadQueryAsync(); }
    }

    public ProductRowViewModel? SelectedProduct
    {
        get => selectedProduct;
        set
        {
            if (SetProperty(ref selectedProduct, value))
            {
                OnPropertyChanged(nameof(HasSelectedProduct));
                OnPropertyChanged(nameof(ArchiveActionLabel));
                OpenEditDialogCommand.NotifyCanExecuteChanged();
                ToggleArchiveCommand.NotifyCanExecuteChanged();
                RequestDeleteCommand.NotifyCanExecuteChanged();
                OpenInAffiliateScreenCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedProduct => SelectedProduct != null;
    public bool IsEmpty => Products.Count == 0;
    public string ArchiveActionLabel => SelectedProduct?.Item.Product.IsArchived == true ? "Khôi phục" : "Lưu trữ";

    // Editor Properties
    public bool IsEditorOpen { get => isEditorOpen; set => SetProperty(ref isEditorOpen, value); }
    public string EditorTitleHeading { get => editorTitleHeading; private set => SetProperty(ref editorTitleHeading, value); }
    public string FormSourceUrl { get => formSourceUrl; set => SetProperty(ref formSourceUrl, value); }
    public string FormMarketplace { get => formMarketplace; set => SetProperty(ref formMarketplace, value); }
    public string FormTitle { get => formTitle; set => SetProperty(ref formTitle, value); }
    public string FormDescription { get => formDescription; set => SetProperty(ref formDescription, value); }
    public string FormCategory { get => formCategory; set => SetProperty(ref formCategory, value); }
    public string FormCurrentPrice { get => formCurrentPrice; set => SetProperty(ref formCurrentPrice, value); }
    public string FormOriginalPrice { get => formOriginalPrice; set => SetProperty(ref formOriginalPrice, value); }
    public string FormShopName { get => formShopName; set => SetProperty(ref formShopName, value); }
    public string FormImageUrl { get => formImageUrl; set => SetProperty(ref formImageUrl, value); }
    public string FormSpecifications { get => formSpecifications; set => SetProperty(ref formSpecifications, value); }
    public string FormNotes { get => formNotes; set => SetProperty(ref formNotes, value); }
    public bool FormMarkVerified { get => formMarkVerified; set => SetProperty(ref formMarkVerified, value); }

    public string? FormValidationError
    {
        get => formValidationError;
        private set
        {
            if (SetProperty(ref formValidationError, value))
                OnPropertyChanged(nameof(HasFormValidationError));
        }
    }

    public bool HasFormValidationError => !string.IsNullOrWhiteSpace(FormValidationError);

    public async Task AddLocalImageAsync(string sourceFilePath)
    {
        FormValidationError = null;
        try
        {
            var id = editingProductId ??= Guid.NewGuid().ToString("N");
            var stored = await productService.ImportLocalImageAsync(id, sourceFilePath);
            FormLocalImages.Add(stored);
        }
        catch (Exception ex)
        {
            FormValidationError = ex.Message;
        }
    }

    public void RemoveLocalImage(string path)
    {
        FormLocalImages.Remove(path);
        productService.RemoveLocalImageFile(path);
    }

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var summary = await productService.GetSummaryMetricsAsync(ct);
        TotalActiveCount = summary.TotalActiveProducts;
        WithAffiliateCount = summary.ProductsWithAffiliateLinks;
        WithoutAffiliateCount = summary.ProductsWithoutAffiliateLinks;
        ArchivedCount = summary.ArchivedProducts;

        var categories = await productService.GetDistinctCategoriesAsync(ct);
        var prevCategory = SelectedCategory;
        Categories.Clear();
        Categories.Add("Tất cả danh mục");
        foreach (var cat in categories)
            Categories.Add(cat);
        if (!Categories.Contains(prevCategory))
            SelectedCategory = "Tất cả danh mục";

        await ReloadQueryAsync(ct);
        await Hunter.LoadAsync(ct);
        await Scoring.LoadAsync(ct);
    }

    private async Task ReloadQueryAsync(CancellationToken ct = default)
    {
        bool? hasAffiliate = SelectedAffiliateFilter switch
        {
            "Đã có link Affiliate" => true,
            "Chưa có link Affiliate" => false,
            _ => null
        };

        var sort = SelectedSortOption switch
        {
            "Giá tăng dần" => ProductSortBy.PriceAsc,
            "Giá giảm dần" => ProductSortBy.PriceDesc,
            "Hoa hồng ước tính cao nhất" => ProductSortBy.EstimatedCommissionDesc,
            _ => ProductSortBy.CreatedDesc
        };

        var items = await productService.QueryProductsAsync(
            SearchQuery, SelectedMarketplace, SelectedCategory, hasAffiliate, IncludeArchived, sort, ct);

        var prevId = SelectedProduct?.Id;
        Products.Clear();
        foreach (var item in items)
            Products.Add(new ProductRowViewModel(item));

        SelectedProduct = Products.FirstOrDefault(p => p.Id == prevId) ?? Products.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void OpenAddDialog()
    {
        isEditingExisting = false;
        editingProductId = Guid.NewGuid().ToString("N");
        EditorTitleHeading = "Thêm sản phẩm mới vào kho";
        FormSourceUrl = "";
        FormMarketplace = "Tự nhận diện";
        FormTitle = "";
        FormDescription = "";
        FormCategory = "";
        FormCurrentPrice = "";
        FormOriginalPrice = "";
        FormShopName = "";
        FormImageUrl = "";
        FormSpecifications = "";
        FormNotes = "";
        FormMarkVerified = true;
        FormLocalImages.Clear();
        FormValidationError = null;
        IsEditorOpen = true;
    }

    private void OpenEditDialog()
    {
        if (SelectedProduct == null) return;
        var p = SelectedProduct.Item.Product;
        isEditingExisting = true;
        editingProductId = p.Id;
        EditorTitleHeading = $"Chỉnh sửa sản phẩm · {p.ProductKey}";
        FormSourceUrl = p.SourceUrl;
        FormMarketplace = p.Marketplace == "Other" ? "Other" : "Tự nhận diện";
        FormTitle = p.Title ?? "";
        FormDescription = p.Description ?? "";
        FormCategory = p.Category ?? "";
        FormCurrentPrice = p.CurrentPriceVnd?.ToString(CultureInfo.InvariantCulture) ?? "";
        FormOriginalPrice = p.OriginalPriceVnd?.ToString(CultureInfo.InvariantCulture) ?? "";
        FormShopName = p.ShopName ?? "";
        FormImageUrl = p.ImageUrl ?? "";
        FormSpecifications = p.Specifications ?? "";
        FormNotes = p.Notes ?? "";
        FormMarkVerified = p.MetadataStatus == MetadataStatus.ManualVerified;
        FormLocalImages.Clear();
        if (p.LocalImagePaths != null)
        {
            foreach (var img in p.LocalImagePaths)
                FormLocalImages.Add(img);
        }
        FormValidationError = null;
        IsEditorOpen = true;
    }

    private async Task SaveProductAsync()
    {
        FormValidationError = null;
        if (!TryParseOptionalDecimal(FormCurrentPrice, out var currentPrice))
        {
            FormValidationError = "Giá hiện tại (VND) không hợp lệ. Nhập số dương hoặc để trống nếu chưa rõ.";
            return;
        }
        if (!TryParseOptionalDecimal(FormOriginalPrice, out var originalPrice))
        {
            FormValidationError = "Giá gốc (VND) không hợp lệ. Nhập số dương hoặc để trống.";
            return;
        }

        var request = new ProductUpsertRequest(
            Id: editingProductId,
            SourceUrl: FormSourceUrl,
            ExplicitMarketplace: FormMarketplace == "Other" ? "Other" : null,
            Title: FormTitle,
            Description: FormDescription,
            Category: FormCategory,
            CurrentPriceVnd: currentPrice,
            OriginalPriceVnd: originalPrice,
            ShopName: FormShopName,
            ImageUrl: FormImageUrl,
            LocalImagePaths: FormLocalImages.ToArray(),
            Specifications: FormSpecifications,
            Notes: FormNotes,
            MetadataSource: "OperatorManual",
            MarkVerified: FormMarkVerified);

        try
        {
            var saved = isEditingExisting
                ? await productService.UpdateProductAsync(request)
                : await productService.CreateProductAsync(request);
            IsEditorOpen = false;
            await RefreshAsync();
            SelectedProduct = Products.FirstOrDefault(x => x.Id == saved.Id);
            feedback.ShowToast(
                isEditingExisting ? "Đã cập nhật sản phẩm" : "Đã thêm sản phẩm mới",
                $"{saved.Marketplace} · {saved.Title ?? saved.ProductKey}",
                "Success");
        }
        catch (Exception ex)
        {
            FormValidationError = ex.Message;
        }
    }

    private async Task ToggleArchiveSelectedAsync()
    {
        if (SelectedProduct == null) return;
        var p = SelectedProduct.Item.Product;
        var nextArchived = !p.IsArchived;
        await productService.SetArchivedAsync(p.Id, nextArchived);
        await RefreshAsync();
        feedback.ShowToast(
            nextArchived ? "Đã lưu trữ sản phẩm" : "Đã khôi phục sản phẩm",
            p.Title ?? p.ProductKey,
            "Info");
    }

    private void RequestDeleteSelected()
    {
        if (SelectedProduct == null) return;
        var p = SelectedProduct.Item.Product;
        feedback.ShowConfirmation(
            "Xác nhận xóa sản phẩm",
            $"Xóa vĩnh viễn sản phẩm '{p.Title ?? p.ProductKey}' cùng các liên kết affiliate và ảnh cục bộ đi kèm?",
            "Xóa sản phẩm",
            async () =>
            {
                await productService.DeleteProductAsync(p.Id);
                await RefreshAsync();
                feedback.ShowToast("Đã xóa sản phẩm", p.Title ?? p.ProductKey, "Warning");
            },
            isDestructive: true);
    }

    private void OpenSelectedInAffiliateScreen()
    {
        if (SelectedProduct == null) return;
        var targetProductId = SelectedProduct.Id;
        navigationService.NavigateTo(NavigationSection.AffiliateLinks);
        if (navigationService.CurrentViewModel is AffiliateLinksViewModel affVm)
            _ = affVm.SelectProductByIdAsync(targetProductId);
    }

    private static bool TryParseOptionalDecimal(string raw, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        var clean = raw.Trim().Replace(",", "").Replace("_", "");
        if (decimal.TryParse(clean, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0)
        {
            value = parsed;
            return true;
        }
        return false;
    }
}
