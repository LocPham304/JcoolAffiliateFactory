using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using AffiliateFactory.Application.Prompts;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed record OptionItem<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed class ContentDraftRowViewModel(ContentDraftViewItem item)
{
    public ContentDraftViewItem Item { get; } = item;
    public ContentDraft Draft => Item.Draft;
    public string Id => Draft.Id;
    public string ProductTitle => Item.ProductTitle;
    public string Marketplace => Item.Marketplace;
    public string ChannelDisplay => Draft.Channel == SocialChannel.Threads ? "Threads" : "Facebook";
    public string TypeAndStyleDisplay => $"{FormatContentType(Draft.ContentType)} · {FormatStyle(Draft.Style)}";
    public string StatusDisplay => FormatReviewStatus(Draft.ReviewStatus);
    public string CharacterCountDisplay => $"{Item.CharacterCount} kt";
    public string ModelDisplay => string.IsNullOrWhiteSpace(Draft.ModelId) ? "Thủ công" : Draft.ModelId;
    public string PromptVersionDisplay => Draft.PromptVersion ?? "—";
    public string ShortHash => Draft.ContentDigestSha256.Length >= 12 ? Draft.ContentDigestSha256[..12] + "…" : Draft.ContentDigestSha256;
    public string CreatedDisplay => Draft.CreatedUtc.ToString("yyyy-MM-dd HH:mm") + " UTC";
    public string VariantBadge => $"Biến thể #{Draft.VariantIndex}";

    public static string FormatReviewStatus(ReviewStatus status) => status switch
    {
        ReviewStatus.Draft => "Bản nháp",
        ReviewStatus.Generated => "Vừa sinh",
        ReviewStatus.NeedsReview or ReviewStatus.Pending => "Chờ duyệt",
        ReviewStatus.ApprovedDryOnly => "Đã duyệt nội bộ",
        ReviewStatus.ApprovedLive => "Đã duyệt đăng",
        ReviewStatus.Rejected => "Từ chối",
        ReviewStatus.Archived => "Lưu trữ",
        _ => status.ToString()
    };

    public static string FormatContentType(ContentType type) => type switch
    {
        ContentType.ThreadsPost => "Bài Threads",
        ContentType.FacebookPagePost => "Bài Facebook Page",
        ContentType.ShortIntroduction => "Giới thiệu ngắn",
        ContentType.DealAnnouncement => "Thông báo giá",
        ContentType.FeatureSummary => "Tóm tắt tính năng",
        ContentType.ProductComparison => "So sánh dữ liệu kho",
        ContentType.ManualReplyDraft => "Nháp trả lời",
        _ => type.ToString()
    };

    public static string FormatStyle(ContentStyle style) => style switch
    {
        ContentStyle.GenZNatural => "Gen Z tự nhiên",
        ContentStyle.FriendlyConversational => "Thân thiện trò chuyện",
        ContentStyle.Informative => "Cung cấp thông tin",
        ContentStyle.Minimal => "Tối giản",
        ContentStyle.Professional => "Chuyên nghiệp",
        ContentStyle.DealFocused => "Tập trung giá trị/deal",
        _ => style.ToString()
    };

    public static string FormatLength(ContentLength length) => length switch
    {
        ContentLength.Short => "Ngắn",
        ContentLength.Medium => "Trung bình",
        ContentLength.Long => "Chi tiết",
        _ => length.ToString()
    };
}

public sealed class ContentViewModel : PageViewModelBase
{
    private readonly AIContentService contentService;
    private readonly ProductService productService;
    private readonly AffiliateLinkService affiliateLinkService;
    private readonly AccountManagerService accountManager;
    private readonly INavigationService navigationService;
    private readonly IShellFeedbackService feedback;

    private readonly List<CatalogProductItem> allCatalogProducts = [];
    private CancellationTokenSource? generationCts;

    private int activeTabIndex;
    private string productSearchQuery = "";
    private CatalogProductItem? selectedCatalogProduct;
    private AffiliateLink? selectedAffiliateLink;
    private OptionItem<SocialChannel> selectedPlatform;
    private OptionItem<ContentType> selectedContentType;
    private OptionItem<ContentStyle> selectedStyle;
    private OptionItem<ContentLength> selectedLength;
    private int selectedVariantCount = 2;
    private string operatorInstructions = "";

    private bool isGenerating;
    private string generationStatusText = "";
    private string? generationError;
    private bool lastResultFromCache;

    // AI Usage header fields
    private string activeModelLabel = "gemini-3.5-flash-lite";
    private string promptVersionLabel = "";
    private bool isFreeTierConfirmed;
    private string freeTierBadgeText = "CHƯA XÁC NHẬN FREE TIER";
    private string usageRequestsText = "0 / 20 lượt";
    private string usageTokensText = "0 / 50,000 token";
    private string usageReservedAndCacheText = "Dự trữ: 0 · Cache hit: 0";
    private int totalDraftsCount;
    private int awaitingReviewCount;
    private int approvedDraftsCount;

    // Active editing draft
    private ContentDraftRowViewModel? activeDraft;
    private string editTitleIntro = "";
    private string editBodyText = "";
    private string editCallToAction = "";
    private string editHashtagsText = "";
    private string editDisclosureText = "";
    private string? editError;

    // Draft history filters
    private string historySearchQuery = "";
    private string selectedHistoryPlatform = "Tất cả kênh";
    private string selectedHistoryStatus = "Tất cả trạng thái";
    private bool includeArchivedHistory;
    private ContentDraftRowViewModel? selectedHistoryDraft;

    public FacebookPublisherViewModel FacebookPublisher { get; }
    public ThreadsPublisherViewModel Publisher { get; }
    public AsyncRelayCommand SendToThreads { get; }

    public ContentViewModel(
        ThreadsPublisherViewModel publisher,
        FacebookPublisherViewModel facebookPublisher,
        AIContentService contentService,
        ProductService productService,
        AffiliateLinkService affiliateLinkService,
        AccountManagerService accountManager,
        INavigationService navigationService,
        IShellFeedbackService feedback)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Content))
    {
        Publisher = publisher;
        FacebookPublisher = facebookPublisher;
        SendToThreads = new AsyncRelayCommand(async () =>
        {
            if (ActiveDraft?.Draft.Channel != SocialChannel.Threads || IsGenerating || !Publisher.Idle) return;
            await SaveEditsAsync();
            if (EditError != null || ActiveDraft == null) return;
            ActiveTabIndex = 2;
        }, () => ActiveDraft?.Draft.Channel == SocialChannel.Threads && !IsGenerating, HandleActionError);
        this.contentService = contentService;
        this.productService = productService;
        this.affiliateLinkService = affiliateLinkService;
        this.accountManager = accountManager;
        this.navigationService = navigationService;
        this.feedback = feedback;

        FilteredProducts = [];
        GeneratedVariants = [];
        DraftHistory = [];
        ActiveWarnings = [];
        ActiveReferencedFacts = [];

        PlatformOptions =
        [
            new(SocialChannel.Threads, "Threads (≤ 500 ký tự)"),
            new(SocialChannel.Facebook, "Facebook Page")
        ];
        ContentTypeOptions =
        [
            new(ContentType.ThreadsPost, "Bài đăng Threads"),
            new(ContentType.FacebookPagePost, "Bài đăng Facebook Page"),
            new(ContentType.ShortIntroduction, "Giới thiệu sản phẩm ngắn"),
            new(ContentType.DealAnnouncement, "Thông báo mức giá tham khảo"),
            new(ContentType.FeatureSummary, "Tóm tắt tính năng đã xác minh"),
            new(ContentType.ProductComparison, "Góc nhìn so sánh dữ liệu kho"),
            new(ContentType.ManualReplyDraft, "Nháp trả lời bình luận thủ công")
        ];
        StyleOptions =
        [
            new(ContentStyle.GenZNatural, "Gen Z tự nhiên"),
            new(ContentStyle.FriendlyConversational, "Thân thiện, trò chuyện"),
            new(ContentStyle.Informative, "Cung cấp thông tin"),
            new(ContentStyle.Minimal, "Tối giản"),
            new(ContentStyle.Professional, "Chuyên nghiệp"),
            new(ContentStyle.DealFocused, "Tập trung giá trị / deal")
        ];
        LengthOptions =
        [
            new(ContentLength.Short, "Ngắn"),
            new(ContentLength.Medium, "Trung bình"),
            new(ContentLength.Long, "Chi tiết (theo giới hạn nền tảng)")
        ];
        VariantCounts = [1, 2, 3];
        HistoryPlatformFilters = ["Tất cả kênh", "Threads", "Facebook"];
        HistoryStatusFilters = ["Tất cả trạng thái", "Chờ duyệt", "Đã duyệt nội bộ", "Từ chối", "Lưu trữ"];

        selectedPlatform = PlatformOptions[0];
        selectedContentType = ContentTypeOptions[0];
        selectedStyle = StyleOptions[1];
        selectedLength = LengthOptions[1];
        promptVersionLabel = contentService.CurrentPromptVersion;

        GenerateCommand = new AsyncRelayCommand(GenerateAsync, CanGenerate, HandleGenerationError);
        CancelGenerationCommand = new RelayCommand(CancelGeneration, () => IsGenerating);
        RegenerateCommand = new AsyncRelayCommand(GenerateAsync, CanGenerate, HandleGenerationError);
        SaveEditsCommand = new AsyncRelayCommand(SaveEditsAsync, () => ActiveDraft != null && !IsGenerating, HandleActionError);
        ApproveDraftCommand = new AsyncRelayCommand(ApproveActiveDraftAsync, () => ActiveDraft != null && !IsGenerating, HandleActionError);
        RejectDraftCommand = new AsyncRelayCommand(RejectActiveDraftAsync, () => ActiveDraft != null && !IsGenerating, HandleActionError);
        ToggleArchiveDraftCommand = new AsyncRelayCommand(ToggleArchiveActiveDraftAsync, () => ActiveDraft != null && !IsGenerating, HandleActionError);
        CopyReviewedContentCommand = new RelayCommand(CopyActiveContent, () => ActiveDraft != null);
        OpenAccountsForFreeTierCommand = new RelayCommand(OpenAccountsScreen);
        OpenProductsScreenCommand = new RelayCommand(() => navigationService.NavigateTo(NavigationSection.Products));
        OpenHistoryDraftInEditorCommand = new RelayCommand(OpenSelectedHistoryInEditor, () => SelectedHistoryDraft != null);

        this.productService.CatalogChanged += (_, _) => _ = RefreshAsync();
        this.affiliateLinkService.LinksChanged += (_, _) => _ = RefreshAsync();
        this.accountManager.AccountsChanged += (_, _) => _ = RefreshUsageHeaderAsync();
    }

    public ObservableCollection<CatalogProductItem> FilteredProducts { get; }
    public ObservableCollection<ContentDraftRowViewModel> GeneratedVariants { get; }
    public ObservableCollection<ContentDraftRowViewModel> DraftHistory { get; }
    public ObservableCollection<string> ActiveWarnings { get; }
    public ObservableCollection<string> ActiveReferencedFacts { get; }

    public IReadOnlyList<OptionItem<SocialChannel>> PlatformOptions { get; }
    public IReadOnlyList<OptionItem<ContentType>> ContentTypeOptions { get; }
    public IReadOnlyList<OptionItem<ContentStyle>> StyleOptions { get; }
    public IReadOnlyList<OptionItem<ContentLength>> LengthOptions { get; }
    public IReadOnlyList<int> VariantCounts { get; }
    public IReadOnlyList<string> HistoryPlatformFilters { get; }
    public IReadOnlyList<string> HistoryStatusFilters { get; }

    public AsyncRelayCommand GenerateCommand { get; }
    public RelayCommand CancelGenerationCommand { get; }
    public AsyncRelayCommand RegenerateCommand { get; }
    public AsyncRelayCommand SaveEditsCommand { get; }
    public AsyncRelayCommand ApproveDraftCommand { get; }
    public AsyncRelayCommand RejectDraftCommand { get; }
    public AsyncRelayCommand ToggleArchiveDraftCommand { get; }
    public RelayCommand CopyReviewedContentCommand { get; }
    public RelayCommand OpenAccountsForFreeTierCommand { get; }
    public RelayCommand OpenProductsScreenCommand { get; }
    public RelayCommand OpenHistoryDraftInEditorCommand { get; }

    public int ActiveTabIndex
    {
        get => activeTabIndex;
        set
        {
            if (!SetProperty(ref activeTabIndex, value)) return;
            if (value == 3) _ = FacebookPublisher.LoadAsync();
            if (value == 2)
                _ = Publisher.LoadAsync(ActiveDraft?.Draft.Channel == SocialChannel.Threads ? ActiveDraft.Id : null);
        }
    }

    public string ProductSearchQuery
    {
        get => productSearchQuery;
        set { if (SetProperty(ref productSearchQuery, value)) ApplyProductFilter(); }
    }

    public CatalogProductItem? SelectedCatalogProduct
    {
        get => selectedCatalogProduct;
        set
        {
            if (SetProperty(ref selectedCatalogProduct, value))
            {
                selectedAffiliateLink = value?.ActiveLinks.FirstOrDefault();
                RaiseProductMetadataChanged();
                GenerateCommand.NotifyCanExecuteChanged();
                RegenerateCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedProduct => SelectedCatalogProduct != null;
    public bool HasNoProducts => allCatalogProducts.Count == 0;

    public string SelectedProductSummary => SelectedCatalogProduct == null
        ? "Chưa chọn sản phẩm. Hãy chọn sản phẩm từ kho D03."
        : $"{SelectedCatalogProduct.Product.Marketplace} · Danh mục: {SelectedCatalogProduct.Product.Category ?? "Chưa rõ"} · Giá: {(SelectedCatalogProduct.Product.CurrentPriceVnd is { } p ? $"{p:N0} ₫" : "Chưa rõ")} · Cửa hàng: {SelectedCatalogProduct.Product.ShopName ?? "Chưa rõ"}";

    public string SelectedProductMetadataStatusText => SelectedCatalogProduct == null
        ? ""
        : SelectedCatalogProduct.Product.MetadataStatus == MetadataStatus.ManualVerified
            ? "Metadata: Đã rà soát thủ công"
            : "Metadata: Chưa rà soát thủ công (Unverified)";

    public string SelectedAffiliateEligibilityBanner
    {
        get
        {
            if (SelectedCatalogProduct == null)
                return "Chưa chọn sản phẩm.";
            if (selectedAffiliateLink == null)
                return "Chưa gắn liên kết Affiliate ở D04 · Trạng thái công khai: BLOCKED (chỉ chuẩn bị nội dung cục bộ).";
            return selectedAffiliateLink.EligibilityStatus == EligibilityStatus.Confirmed
                ? $"Liên kết Affiliate ({selectedAffiliateLink.ProviderName}) đã xác nhận đủ điều kiện công khai."
                : $"{selectedAffiliateLink.ProviderName} · MANUAL ONLY · QUẢNG BÁ CÔNG KHAI: BLOCKED — Chỉ chuẩn bị nội dung cục bộ, link sẽ không được xuất như bài quảng bá công khai.";
        }
    }

    public bool IsSelectedAffiliateBlocked =>
        selectedAffiliateLink == null || selectedAffiliateLink.EligibilityStatus != EligibilityStatus.Confirmed;

    public OptionItem<SocialChannel> SelectedPlatform
    {
        get => selectedPlatform;
        set
        {
            if (SetProperty(ref selectedPlatform, value))
            {
                // Auto-align default post content type when switching platform
                if (value.Value == SocialChannel.Threads && SelectedContentType.Value == ContentType.FacebookPagePost)
                    SelectedContentType = ContentTypeOptions.First(x => x.Value == ContentType.ThreadsPost);
                else if (value.Value == SocialChannel.Facebook && SelectedContentType.Value == ContentType.ThreadsPost)
                    SelectedContentType = ContentTypeOptions.First(x => x.Value == ContentType.FacebookPagePost);
            }
        }
    }

    public OptionItem<ContentType> SelectedContentType { get => selectedContentType; set => SetProperty(ref selectedContentType, value); }
    public OptionItem<ContentStyle> SelectedStyle { get => selectedStyle; set => SetProperty(ref selectedStyle, value); }
    public OptionItem<ContentLength> SelectedLength { get => selectedLength; set => SetProperty(ref selectedLength, value); }
    public int SelectedVariantCount { get => selectedVariantCount; set => SetProperty(ref selectedVariantCount, value); }
    public string OperatorInstructions { get => operatorInstructions; set => SetProperty(ref operatorInstructions, value); }

    public bool IsGenerating
    {
        get => isGenerating;
        private set
        {
            if (SetProperty(ref isGenerating, value))
            {
                GenerateCommand.NotifyCanExecuteChanged();
                CancelGenerationCommand.NotifyCanExecuteChanged();
                RegenerateCommand.NotifyCanExecuteChanged();
                SaveEditsCommand.NotifyCanExecuteChanged();
                SendToThreads.NotifyCanExecuteChanged();
                ApproveDraftCommand.NotifyCanExecuteChanged();
                RejectDraftCommand.NotifyCanExecuteChanged();
                ToggleArchiveDraftCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string GenerationStatusText { get => generationStatusText; private set => SetProperty(ref generationStatusText, value); }
    public string? GenerationError
    {
        get => generationError;
        private set { if (SetProperty(ref generationError, value)) OnPropertyChanged(nameof(HasGenerationError)); }
    }
    public bool HasGenerationError => !string.IsNullOrWhiteSpace(GenerationError);
    public bool LastResultFromCache { get => lastResultFromCache; private set => SetProperty(ref lastResultFromCache, value); }

    public string ActiveModelLabel { get => activeModelLabel; private set => SetProperty(ref activeModelLabel, value); }
    public string PromptVersionLabel { get => promptVersionLabel; private set => SetProperty(ref promptVersionLabel, value); }
    public bool IsFreeTierConfirmed
    {
        get => isFreeTierConfirmed;
        private set
        {
            if (SetProperty(ref isFreeTierConfirmed, value))
            {
                OnPropertyChanged(nameof(NeedsFreeTierConfirmation));
                GenerateCommand.NotifyCanExecuteChanged();
                RegenerateCommand.NotifyCanExecuteChanged();
            }
        }
    }
    public bool NeedsFreeTierConfirmation => !IsFreeTierConfirmed;
    public string FreeTierBadgeText { get => freeTierBadgeText; private set => SetProperty(ref freeTierBadgeText, value); }
    public string UsageRequestsText { get => usageRequestsText; private set => SetProperty(ref usageRequestsText, value); }
    public string UsageTokensText { get => usageTokensText; private set => SetProperty(ref usageTokensText, value); }
    public string UsageReservedAndCacheText { get => usageReservedAndCacheText; private set => SetProperty(ref usageReservedAndCacheText, value); }
    public string HistoryTabHeader => $"Hàng đợi duyệt & Lịch sử ({totalDraftsCount})";
    public string QueueSummaryText => $"Tổng: {totalDraftsCount} · Chờ duyệt: {awaitingReviewCount} · Đã duyệt nội bộ: {approvedDraftsCount}";

    public ContentDraftRowViewModel? ActiveDraft
    {
        get => activeDraft;
        set
        {
            if (SetProperty(ref activeDraft, value))
            {
                LoadEditorFromDraft(value);
                OnPropertyChanged(nameof(HasActiveDraft));
                OnPropertyChanged(nameof(ActiveDraftStatusLabel));
                OnPropertyChanged(nameof(ActiveDraftHashDisplay));
                OnPropertyChanged(nameof(ActiveDraftMetaDisplay));
                OnPropertyChanged(nameof(ActiveAffiliateUrlDisplay));
                OnPropertyChanged(nameof(HasActiveAffiliateUrl));
                OnPropertyChanged(nameof(IsActiveDraftAffiliateBlocked));
                OnPropertyChanged(nameof(ArchiveButtonLabel));
                SaveEditsCommand.NotifyCanExecuteChanged();
                SendToThreads.NotifyCanExecuteChanged();
                ApproveDraftCommand.NotifyCanExecuteChanged();
                RejectDraftCommand.NotifyCanExecuteChanged();
                ToggleArchiveDraftCommand.NotifyCanExecuteChanged();
                CopyReviewedContentCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasActiveDraft => ActiveDraft != null;
    public bool HasGeneratedVariants => GeneratedVariants.Count > 0;
    public bool HasActiveWarnings => ActiveWarnings.Count > 0;
    public bool HasActiveReferencedFacts => ActiveReferencedFacts.Count > 0;

    public string EditTitleIntro
    {
        get => editTitleIntro;
        set { if (SetProperty(ref editTitleIntro, value)) RaiseCharCountChanged(); }
    }

    public string EditBodyText
    {
        get => editBodyText;
        set { if (SetProperty(ref editBodyText, value)) RaiseCharCountChanged(); }
    }

    public string EditCallToAction
    {
        get => editCallToAction;
        set { if (SetProperty(ref editCallToAction, value)) RaiseCharCountChanged(); }
    }

    public string EditHashtagsText
    {
        get => editHashtagsText;
        set { if (SetProperty(ref editHashtagsText, value)) RaiseCharCountChanged(); }
    }

    public string EditDisclosureText
    {
        get => editDisclosureText;
        set { if (SetProperty(ref editDisclosureText, value)) RaiseCharCountChanged(); }
    }

    public string? EditError
    {
        get => editError;
        private set { if (SetProperty(ref editError, value)) OnPropertyChanged(nameof(HasEditError)); }
    }
    public bool HasEditError => !string.IsNullOrWhiteSpace(EditError);

    public int LiveCharacterCount => DomainValidation.ComputePreviewCharacterCount(
        EditTitleIntro, EditBodyText, EditCallToAction, ParseHashtags(EditHashtagsText), EditDisclosureText);

    public int ActivePlatformCharLimit => DomainValidation.GetPlatformCharacterLimit(
        ActiveDraft?.Draft.Channel ?? SelectedPlatform.Value);

    public string CharacterCounterDisplay => $"{LiveCharacterCount} / {ActivePlatformCharLimit} ký tự ({(ActiveDraft?.Draft.Channel ?? SelectedPlatform.Value)})";
    public bool IsOverCharLimit => LiveCharacterCount > ActivePlatformCharLimit;

    public string ActiveDraftStatusLabel => ActiveDraft == null ? "" : ContentDraftRowViewModel.FormatReviewStatus(ActiveDraft.Draft.ReviewStatus);
    public string ActiveDraftHashDisplay => ActiveDraft == null ? "" : $"SHA-256: {ActiveDraft.Draft.ContentDigestSha256}";
    public string ActiveDraftMetaDisplay => ActiveDraft == null
        ? ""
        : $"{ActiveDraft.ChannelDisplay} · {ActiveDraft.ModelDisplay} · Prompt {ActiveDraft.PromptVersionDisplay} · {(ActiveDraft.Draft.ReviewedUtc is { } r ? $"Duyệt lúc {r:HH:mm:ss} UTC" : "Chưa duyệt")}";

    public bool HasActiveAffiliateUrl => !string.IsNullOrWhiteSpace(ActiveDraft?.Draft.AppendedAffiliateUrl);
    public bool IsActiveDraftAffiliateBlocked => ActiveDraft == null || ActiveDraft.Draft.AffiliateEligibilityStatus != EligibilityStatus.Confirmed;
    public string ActiveAffiliateUrlDisplay => ActiveDraft?.Draft.AppendedAffiliateUrl ?? "Chưa gắn liên kết affiliate ở D04";
    public string ArchiveButtonLabel => ActiveDraft?.Draft.IsArchived == true ? "Khôi phục" : "Lưu trữ";

    // History filters
    public string HistorySearchQuery
    {
        get => historySearchQuery;
        set { if (SetProperty(ref historySearchQuery, value)) _ = ReloadHistoryAsync(); }
    }

    public string SelectedHistoryPlatform
    {
        get => selectedHistoryPlatform;
        set { if (SetProperty(ref selectedHistoryPlatform, value)) _ = ReloadHistoryAsync(); }
    }

    public string SelectedHistoryStatus
    {
        get => selectedHistoryStatus;
        set { if (SetProperty(ref selectedHistoryStatus, value)) _ = ReloadHistoryAsync(); }
    }

    public bool IncludeArchivedHistory
    {
        get => includeArchivedHistory;
        set { if (SetProperty(ref includeArchivedHistory, value)) _ = ReloadHistoryAsync(); }
    }

    public ContentDraftRowViewModel? SelectedHistoryDraft
    {
        get => selectedHistoryDraft;
        set
        {
            if (SetProperty(ref selectedHistoryDraft, value))
            {
                OnPropertyChanged(nameof(HasSelectedHistoryDraft));
                OpenHistoryDraftInEditorCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedHistoryDraft => SelectedHistoryDraft != null;
    public bool IsHistoryEmpty => DraftHistory.Count == 0;

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        await RefreshUsageHeaderAsync(ct);
        if (ActiveTabIndex == 3 && FacebookPublisher.Idle) await FacebookPublisher.LoadAsync();
        if (ActiveTabIndex == 2 && Publisher.Idle)
            await Publisher.LoadAsync(Publisher.Source?.Draft?.Id);

        var products = await productService.QueryProductsAsync(includeArchived: false, ct: ct);
        var prevProductId = SelectedCatalogProduct?.Product.Id;
        allCatalogProducts.Clear();
        allCatalogProducts.AddRange(products);
        ApplyProductFilter(prevProductId);
        OnPropertyChanged(nameof(HasNoProducts));

        await ReloadHistoryAsync(ct);
        if (ActiveDraft == null && DraftHistory.Count > 0)
            ActiveDraft = DraftHistory[0];
    }

    private async Task RefreshUsageHeaderAsync(CancellationToken ct = default)
    {
        var usage = await contentService.GetUsageSummaryAsync(ct);
        var metrics = await contentService.GetSummaryMetricsAsync(ct);

        ActiveModelLabel = usage.SelectedModel;
        PromptVersionLabel = contentService.CurrentPromptVersion;
        IsFreeTierConfirmed = usage.FreeTierConfirmed;
        FreeTierBadgeText = !usage.HasApiKey
            ? "CHƯA CÓ KHÓA GEMINI"
            : usage.FreeTierConfirmed
                ? "FREE TIER ĐÃ XÁC NHẬN"
                : "CẦN XÁC NHẬN FREE TIER (D02)";
        UsageRequestsText = $"{usage.GenerationsUsed} / {usage.DailyCallLimit} lượt";
        UsageTokensText = $"{usage.ActualTotalTokens:N0} / {usage.DailyTokenLimit:N0} token";
        UsageReservedAndCacheText = $"Dự trữ: {usage.ReservedTokens:N0} · Cache hit: {usage.CacheHits} · PT {usage.PacificDate}";

        totalDraftsCount = metrics.TotalActiveDrafts;
        awaitingReviewCount = metrics.AwaitingReviewCount;
        approvedDraftsCount = metrics.ApprovedDryOnlyCount;
        OnPropertyChanged(nameof(HistoryTabHeader));
        OnPropertyChanged(nameof(QueueSummaryText));
    }

    private void ApplyProductFilter(string? preferProductId = null)
    {
        var targetId = preferProductId ?? SelectedCatalogProduct?.Product.Id;
        var q = ProductSearchQuery.Trim();
        var matches = string.IsNullOrWhiteSpace(q)
            ? allCatalogProducts
            : allCatalogProducts.Where(x =>
                (x.Product.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Product.Marketplace.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Product.Category?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Product.ProductKey.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        FilteredProducts.Clear();
        foreach (var item in matches)
            FilteredProducts.Add(item);

        SelectedCatalogProduct = FilteredProducts.FirstOrDefault(x => x.Product.Id == targetId)
            ?? FilteredProducts.FirstOrDefault();
    }

    private bool CanGenerate() => !IsGenerating && SelectedCatalogProduct != null;

    private async Task GenerateAsync()
    {
        if (SelectedCatalogProduct == null) return;
        GenerationError = null;
        EditError = null;
        IsGenerating = true;
        GenerationStatusText = $"Đang gọi {ActiveModelLabel} ({PromptVersionLabel}) sinh {SelectedVariantCount} biến thể tiếng Việt...";

        generationCts?.Dispose();
        generationCts = new CancellationTokenSource();

        try
        {
            var result = await contentService.GenerateAsync(new ContentGenerationRequest(
                ProductId: SelectedCatalogProduct.Product.Id,
                TargetPlatform: SelectedPlatform.Value,
                ContentType: SelectedContentType.Value,
                Style: SelectedStyle.Value,
                Length: SelectedLength.Value,
                VariantCount: SelectedVariantCount,
                OperatorInstructions: OperatorInstructions,
                AffiliateLinkId: selectedAffiliateLink?.Id), generationCts.Token);

            LastResultFromCache = result.FromCache;
            GeneratedVariants.Clear();
            foreach (var d in result.Drafts)
            {
                var charCount = DomainValidation.ComputePreviewCharacterCount(
                    d.TitleIntro, d.BodyText, d.CallToAction, d.Hashtags, d.DisclosureText);
                GeneratedVariants.Add(new ContentDraftRowViewModel(new ContentDraftViewItem(d, SelectedCatalogProduct.Product, charCount)));
            }
            OnPropertyChanged(nameof(HasGeneratedVariants));

            ActiveDraft = GeneratedVariants.FirstOrDefault();
            await RefreshUsageHeaderAsync();
            await ReloadHistoryAsync();

            GenerationStatusText = result.FromCache
                ? $"Trúng bộ nhớ đệm 30 phút ({result.Drafts.Count} biến thể · 0 lượt API mới)."
                : $"Đã sinh {result.Drafts.Count} biến thể từ {result.ModelId} (cần kiểm duyệt thủ công).";

            feedback.ShowToast(
                result.FromCache ? "Đã nạp từ bộ nhớ đệm 30 phút" : "Đã sinh nội dung AI",
                $"{result.Drafts.Count} biến thể {SelectedPlatform.Value} đã lưu vào hàng đợi chờ duyệt.",
                "Success");
        }
        catch (OperationCanceledException)
        {
            GenerationStatusText = "Đã hủy yêu cầu sinh nội dung.";
            feedback.ShowToast("Đã hủy thao tác AI", "Yêu cầu sinh nội dung đã được dừng an toàn.", "Warning");
        }
        finally
        {
            IsGenerating = false;
            generationCts?.Dispose();
            generationCts = null;
        }
    }

    private void CancelGeneration()
    {
        generationCts?.Cancel();
    }

    private void HandleGenerationError(Exception ex)
    {
        IsGenerating = false;
        GenerationStatusText = "";
        GenerationError = ex.Message;
        feedback.ShowToast("Không thể sinh nội dung AI", ex.Message, "Error");
    }

    private async Task SaveEditsAsync()
    {
        if (ActiveDraft == null) return;
        EditError = null;
        try
        {
            var wasApproved = ActiveDraft.Draft.ReviewStatus == ReviewStatus.ApprovedDryOnly;
            var updated = await contentService.UpdateDraftContentAsync(new ContentDraftEditRequest(
                ActiveDraft.Id,
                EditTitleIntro,
                EditBodyText,
                EditCallToAction,
                ParseHashtags(EditHashtagsText),
                EditDisclosureText));

            await ReloadAndReselectAsync(updated.Id);
            feedback.ShowToast(
                wasApproved && updated.ReviewStatus == ReviewStatus.NeedsReview
                    ? "Đã lưu & hủy trạng thái duyệt cũ"
                    : "Đã lưu chỉnh sửa bản nháp",
                wasApproved && updated.ReviewStatus == ReviewStatus.NeedsReview
                    ? "Nội dung thay đổi nên mã SHA-256 thay đổi; cần duyệt lại bản nháp."
                    : "Bản nháp và mã SHA-256 đã được cập nhật trong SQLite.",
                wasApproved && updated.ReviewStatus == ReviewStatus.NeedsReview ? "Warning" : "Success");
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            EditError = ex.Message;
        }
    }

    private async Task ApproveActiveDraftAsync()
    {
        if (ActiveDraft == null) return;
        EditError = null;
        try
        {
            // Persist any unsaved editor edits first so approval SHA-256 matches exactly what the operator sees.
            var saved = await contentService.UpdateDraftContentAsync(new ContentDraftEditRequest(
                ActiveDraft.Id,
                EditTitleIntro,
                EditBodyText,
                EditCallToAction,
                ParseHashtags(EditHashtagsText),
                EditDisclosureText));
            var approved = await contentService.ApproveLocalDraftAsync(saved.Id);
            await ReloadAndReselectAsync(approved.Id);

            feedback.ShowToast(
                "Đã duyệt chuẩn bị cục bộ (ApprovedDryOnly)",
                $"SHA-256: {approved.ContentDigestSha256[..12]}… · Duyệt ở T06 không kích hoạt đăng bài ra ngoài.",
                "Success");
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            EditError = ex.Message;
        }
    }

    private async Task RejectActiveDraftAsync()
    {
        if (ActiveDraft == null) return;
        var rejected = await contentService.RejectDraftAsync(ActiveDraft.Id);
        await ReloadAndReselectAsync(rejected.Id);
        feedback.ShowToast("Đã từ chối bản nháp", "Trạng thái bản nháp chuyển sang Rejected.", "Warning");
    }

    private async Task ToggleArchiveActiveDraftAsync()
    {
        if (ActiveDraft == null) return;
        var targetArchive = !ActiveDraft.Draft.IsArchived;
        var updated = await contentService.SetArchivedAsync(ActiveDraft.Id, targetArchive);
        await ReloadAndReselectAsync(targetArchive ? null : updated.Id);
        feedback.ShowToast(
            targetArchive ? "Đã lưu trữ bản nháp" : "Đã khôi phục bản nháp",
            targetArchive ? "Bản nháp được ẩn khỏi hàng đợi hoạt động." : "Bản nháp quay lại trạng thái Chờ duyệt.",
            "Info");
    }

    private void CopyActiveContent()
    {
        if (ActiveDraft == null) return;
        var text = contentService.BuildCopyableReviewedContent(ActiveDraft.Draft, out var linkOmitted);
        Clipboard.SetText(text);

        if (linkOmitted)
        {
            feedback.ShowToast(
                "Đã sao chép nội dung (đã lược bỏ URL Blocked)",
                "Link Muasam.pro đang ở trạng thái QUẢNG BÁ CÔNG KHAI: BLOCKED nên không được xuất kèm như bài quảng bá công khai.",
                "Warning");
        }
        else
        {
            feedback.ShowToast("Đã sao chép nội dung đã rà soát", "Nội dung tiếng Việt kèm disclosure đã vào Clipboard.", "Success");
        }
    }

    private void OpenSelectedHistoryInEditor()
    {
        if (SelectedHistoryDraft == null) return;
        ActiveDraft = SelectedHistoryDraft;
        ActiveTabIndex = 0;
    }

    private void OpenAccountsScreen()
    {
        navigationService.NavigateTo(NavigationSection.Accounts);
        if (navigationService.CurrentViewModel is AccountsViewModel accountsVm)
            accountsVm.SelectedPlatform = PlatformType.Gemini;
    }

    private async Task ReloadHistoryAsync(CancellationToken ct = default)
    {
        SocialChannel? channel = SelectedHistoryPlatform switch
        {
            "Threads" => SocialChannel.Threads,
            "Facebook" => SocialChannel.Facebook,
            _ => null
        };
        ReviewStatus? status = SelectedHistoryStatus switch
        {
            "Chờ duyệt" => ReviewStatus.NeedsReview,
            "Đã duyệt nội bộ" => ReviewStatus.ApprovedDryOnly,
            "Từ chối" => ReviewStatus.Rejected,
            "Lưu trữ" => ReviewStatus.Archived,
            _ => null
        };

        var items = await contentService.QueryDraftsAsync(
            search: HistorySearchQuery,
            channel: channel,
            status: status,
            includeArchived: IncludeArchivedHistory || status == ReviewStatus.Archived,
            ct: ct);

        var prevSelectedId = SelectedHistoryDraft?.Id;
        DraftHistory.Clear();
        foreach (var item in items)
            DraftHistory.Add(new ContentDraftRowViewModel(item));

        SelectedHistoryDraft = DraftHistory.FirstOrDefault(x => x.Id == prevSelectedId)
            ?? DraftHistory.FirstOrDefault();
        OnPropertyChanged(nameof(IsHistoryEmpty));
    }

    private async Task ReloadAndReselectAsync(string? draftId)
    {
        await RefreshUsageHeaderAsync();
        await ReloadHistoryAsync();

        if (draftId != null)
        {
            var refreshed = DraftHistory.FirstOrDefault(x => x.Id == draftId);
            if (refreshed != null)
            {
                // Update matching item inside GeneratedVariants too
                for (int i = 0; i < GeneratedVariants.Count; i++)
                {
                    if (GeneratedVariants[i].Id == draftId)
                        GeneratedVariants[i] = refreshed;
                }
                ActiveDraft = refreshed;
                return;
            }
        }

        ActiveDraft = DraftHistory.FirstOrDefault();
    }

    private void LoadEditorFromDraft(ContentDraftRowViewModel? row)
    {
        EditError = null;
        ActiveWarnings.Clear();
        ActiveReferencedFacts.Clear();

        if (row == null)
        {
            EditTitleIntro = "";
            EditBodyText = "";
            EditCallToAction = "";
            EditHashtagsText = "";
            EditDisclosureText = "";
        }
        else
        {
            EditTitleIntro = row.Draft.TitleIntro ?? "";
            EditBodyText = row.Draft.BodyText;
            EditCallToAction = row.Draft.CallToAction ?? "";
            EditHashtagsText = row.Draft.Hashtags is { Count: > 0 } ? string.Join(" ", row.Draft.Hashtags) : "";
            EditDisclosureText = row.Draft.DisclosureText;

            if (row.Draft.ValidationWarnings != null)
            {
                foreach (var w in row.Draft.ValidationWarnings)
                    ActiveWarnings.Add(w);
            }
            if (row.Draft.ReferencedFacts != null)
            {
                foreach (var f in row.Draft.ReferencedFacts)
                    ActiveReferencedFacts.Add(f);
            }
        }

        OnPropertyChanged(nameof(HasActiveWarnings));
        OnPropertyChanged(nameof(HasActiveReferencedFacts));
        RaiseCharCountChanged();
    }

    private void RaiseProductMetadataChanged()
    {
        OnPropertyChanged(nameof(HasSelectedProduct));
        OnPropertyChanged(nameof(SelectedProductSummary));
        OnPropertyChanged(nameof(SelectedProductMetadataStatusText));
        OnPropertyChanged(nameof(SelectedAffiliateEligibilityBanner));
        OnPropertyChanged(nameof(IsSelectedAffiliateBlocked));
    }

    private void RaiseCharCountChanged()
    {
        OnPropertyChanged(nameof(LiveCharacterCount));
        OnPropertyChanged(nameof(ActivePlatformCharLimit));
        OnPropertyChanged(nameof(CharacterCounterDisplay));
        OnPropertyChanged(nameof(IsOverCharLimit));
    }

    private static IReadOnlyList<string> ParseHashtags(string raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split([' ', ',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void HandleActionError(Exception ex)
    {
        EditError = ex.Message;
        feedback.ShowToast("Lỗi thao tác bản nháp", ex.Message, "Error");
    }
}
