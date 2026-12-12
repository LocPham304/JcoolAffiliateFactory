using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Infrastructure.Providers;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class CandidateRowViewModel : ObservableObject
{
    private bool isSelected;
    private readonly Action onSelectionChanged;

    public CandidateRowViewModel(CandidateViewItem item, Action onSelectionChanged)
    {
        Item = item;
        this.onSelectionChanged = onSelectionChanged;
    }

    public CandidateViewItem Item { get; }
    public string Id => Item.Candidate.Id;
    public string Marketplace => Item.Candidate.Marketplace;
    public string TitleOrUrlDisplay => !string.IsNullOrWhiteSpace(Item.Candidate.ProductTitle)
        ? Item.Candidate.ProductTitle!
        : Item.Candidate.OriginalUrl;
    public string PriceDisplay => Item.Candidate.CurrentPriceVnd is { } p ? $"{p:N0} ₫" : "Chưa rõ";
    public string SourceDisplay => Item.Candidate.SourceProvider;
    public string StatusDisplay => FormatStatus(Item.Candidate.CandidateStatus);
    public bool CanPromote => Item.CanPromote;
    public bool IsDuplicate => Item.IsDuplicate;

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (SetProperty(ref isSelected, value))
                onSelectionChanged();
        }
    }

    public static string FormatStatus(CandidateStatus status) => status switch
    {
        CandidateStatus.New => "Mới",
        CandidateStatus.NeedsMetadata => "Thiếu tiêu đề",
        CandidateStatus.ReadyForReview => "Sẵn sàng duyệt",
        CandidateStatus.Duplicate => "Trùng lặp",
        CandidateStatus.Imported => "Đã nhập D03",
        CandidateStatus.Rejected => "Từ chối",
        CandidateStatus.Archived => "Lưu trữ",
        _ => status.ToString()
    };
}

public sealed class DiscoveryPreviewRowViewModel(DiscoveryPreviewRow row)
{
    public DiscoveryPreviewRow Preview { get; } = row;
    public int RowNumber => Preview.Row.RowNumber;
    public string MarketplaceDisplay => Preview.Row.Marketplace ?? "—";
    public string TargetDisplay => !string.IsNullOrWhiteSpace(Preview.Row.ProductTitle)
        ? $"{Preview.Row.ProductTitle} ({Preview.Row.OriginalUrl})"
        : Preview.Row.RawInput;
    public string StatusDisplay => Preview.StatusSummary;
}

public sealed class ProductHunterViewModel : ObservableObject
{
    private readonly ProductHunterService hunterService;
    private readonly IShellFeedbackService feedback;
    private CancellationTokenSource? importCts;

    private string searchQuery = "";
    private string selectedMarketplace = "Tất cả sàn";
    private string selectedStatusFilter = "Tất cả trạng thái";
    private string selectedSourceFilter = "Tất cả nguồn";
    private string selectedDuplicateFilter = "Tất cả";
    private bool includeArchived;

    private int totalActiveCount;
    private int awaitingReviewCount;
    private int duplicateCount;
    private int importedCount;

    private CandidateRowViewModel? selectedCandidate;
    private string editTitle = "";
    private string editCategory = "";
    private string editCurrentPrice = "";
    private string editOriginalPrice = "";
    private string editShopName = "";
    private string editDescription = "";
    private string editSpecifications = "";
    private string editImageUrl = "";
    private string editAffiliateUrl = "";
    private string editCommissionRate = "";
    private string editEstimatedCommission = "";
    private bool editMarkVerified;
    private string? editError;

    // Import Preview Modal state
    private bool isImportModalOpen;
    private bool isBulkUrlMode;
    private string importModalHeading = "Nhập nhiều URL sản phẩm";
    private string bulkUrlsInput = "";
    private string selectedExplicitMarketplace = "Tự nhận diện";
    private bool saveDuplicatesForAudit = true;
    private bool isParsingImport;
    private string importProgressText = "";
    private string? importError;
    private DiscoveryPreviewResult? activePreview;

    public ProductHunterViewModel(ProductHunterService hunterService, IShellFeedbackService feedback)
    {
        this.hunterService = hunterService;
        this.feedback = feedback;

        Candidates = [];
        PreviewRows = [];
        SelectedCandidateWarnings = [];
        Sources = ["Tất cả nguồn"];

        Marketplaces = ["Tất cả sàn", "Shopee", "TikTokShop", "Lazada", "Other"];
        ExplicitMarketplaces = ["Tự nhận diện", "Other"];
        StatusFilters = ["Tất cả trạng thái", "Sẵn sàng duyệt", "Thiếu tiêu đề", "Trùng lặp", "Đã nhập D03", "Từ chối", "Lưu trữ"];
        DuplicateFilters = ["Tất cả", "Chỉ trùng lặp", "Không trùng"];

        OpenBulkUrlModalCommand = new RelayCommand(OpenBulkUrlModal);
        PasteClipboardCommand = new AsyncRelayCommand(ImportFromClipboardAsync, onError: HandleError);
        CloseImportModalCommand = new RelayCommand(CloseImportModal);
        RunBulkPreviewCommand = new AsyncRelayCommand(RunBulkUrlPreviewAsync, () => !IsParsingImport, HandleError);
        CancelImportOperationCommand = new RelayCommand(() => importCts?.Cancel(), () => IsParsingImport);
        CommitImportCommand = new AsyncRelayCommand(CommitActivePreviewAsync, CanCommitPreview, HandleError);

        SelectAllPromotableCommand = new RelayCommand(SelectAllPromotable);
        ClearSelectionCommand = new RelayCommand(ClearSelection);
        PromoteSelectedCommand = new AsyncRelayCommand(PromoteSelectedAsync, () => SelectedCount > 0 && !IsParsingImport, HandleError);
        RejectSelectedCommand = new AsyncRelayCommand(RejectSelectedAsync, () => SelectedCount > 0 && !IsParsingImport, HandleError);
        ArchiveSelectedCommand = new AsyncRelayCommand(ArchiveSelectedAsync, () => SelectedCount > 0 && !IsParsingImport, HandleError);

        SaveCandidateMetadataCommand = new AsyncRelayCommand(SaveSelectedCandidateAsync, () => SelectedCandidate != null, HandleError);
        PromoteSingleCandidateCommand = new AsyncRelayCommand(PromoteSingleSelectedAsync, () => SelectedCandidate?.CanPromote == true, HandleError);
        RejectSingleCandidateCommand = new AsyncRelayCommand(RejectSingleSelectedAsync, () => SelectedCandidate != null && SelectedCandidate.Item.Candidate.CandidateStatus != CandidateStatus.Imported, HandleError);
        ToggleArchiveSingleCommand = new AsyncRelayCommand(ToggleArchiveSingleSelectedAsync, () => SelectedCandidate != null, HandleError);
        OpenOriginalUrlCommand = new RelayCommand(OpenSelectedOriginalUrl, () => SelectedCandidate != null);

        BuildProviderSummary();
        this.hunterService.CandidatesChanged += (_, _) => _ = LoadAsync();
    }

    public ObservableCollection<CandidateRowViewModel> Candidates { get; }
    public ObservableCollection<DiscoveryPreviewRowViewModel> PreviewRows { get; }
    public ObservableCollection<string> SelectedCandidateWarnings { get; }
    public ObservableCollection<string> Sources { get; }

    public IReadOnlyList<string> Marketplaces { get; }
    public IReadOnlyList<string> ExplicitMarketplaces { get; }
    public IReadOnlyList<string> StatusFilters { get; }
    public IReadOnlyList<string> DuplicateFilters { get; }
    public string ProviderAvailabilitySummary { get; private set; } = "";

    public RelayCommand OpenBulkUrlModalCommand { get; }
    public AsyncRelayCommand PasteClipboardCommand { get; }
    public RelayCommand CloseImportModalCommand { get; }
    public AsyncRelayCommand RunBulkPreviewCommand { get; }
    public RelayCommand CancelImportOperationCommand { get; }
    public AsyncRelayCommand CommitImportCommand { get; }
    public RelayCommand SelectAllPromotableCommand { get; }
    public RelayCommand ClearSelectionCommand { get; }
    public AsyncRelayCommand PromoteSelectedCommand { get; }
    public AsyncRelayCommand RejectSelectedCommand { get; }
    public AsyncRelayCommand ArchiveSelectedCommand { get; }
    public AsyncRelayCommand SaveCandidateMetadataCommand { get; }
    public AsyncRelayCommand PromoteSingleCandidateCommand { get; }
    public AsyncRelayCommand RejectSingleCandidateCommand { get; }
    public AsyncRelayCommand ToggleArchiveSingleCommand { get; }
    public RelayCommand OpenOriginalUrlCommand { get; }

    public int TotalActiveCount { get => totalActiveCount; private set => SetProperty(ref totalActiveCount, value); }
    public int AwaitingReviewCount { get => awaitingReviewCount; private set => SetProperty(ref awaitingReviewCount, value); }
    public int DuplicateCount { get => duplicateCount; private set => SetProperty(ref duplicateCount, value); }
    public int ImportedCount { get => importedCount; private set => SetProperty(ref importedCount, value); }

    public bool IsEmpty => Candidates.Count == 0;
    public int SelectedCount => Candidates.Count(c => c.IsSelected);
    public string PromoteSelectedLabel => SelectedCount > 0 ? $"Đưa vào D03 ({SelectedCount})" : "Đưa vào D03";

    public string SearchQuery { get => searchQuery; set { if (SetProperty(ref searchQuery, value)) _ = LoadAsync(); } }
    public string SelectedMarketplace { get => selectedMarketplace; set { if (SetProperty(ref selectedMarketplace, value)) _ = LoadAsync(); } }
    public string SelectedStatusFilter { get => selectedStatusFilter; set { if (SetProperty(ref selectedStatusFilter, value)) _ = LoadAsync(); } }
    public string SelectedSourceFilter { get => selectedSourceFilter; set { if (SetProperty(ref selectedSourceFilter, value)) _ = LoadAsync(); } }
    public string SelectedDuplicateFilter { get => selectedDuplicateFilter; set { if (SetProperty(ref selectedDuplicateFilter, value)) _ = LoadAsync(); } }
    public bool IncludeArchived { get => includeArchived; set { if (SetProperty(ref includeArchived, value)) _ = LoadAsync(); } }

    public CandidateRowViewModel? SelectedCandidate
    {
        get => selectedCandidate;
        set
        {
            if (SetProperty(ref selectedCandidate, value))
            {
                LoadEditorFromCandidate(value);
                OnPropertyChanged(nameof(HasSelectedCandidate));
                OnPropertyChanged(nameof(IsSelectedDuplicate));
                OnPropertyChanged(nameof(DuplicateMatchBanner));
                OnPropertyChanged(nameof(HasImportedReference));
                OnPropertyChanged(nameof(ImportedReferenceBanner));
                OnPropertyChanged(nameof(SingleArchiveLabel));
                SaveCandidateMetadataCommand.NotifyCanExecuteChanged();
                PromoteSingleCandidateCommand.NotifyCanExecuteChanged();
                RejectSingleCandidateCommand.NotifyCanExecuteChanged();
                ToggleArchiveSingleCommand.NotifyCanExecuteChanged();
                OpenOriginalUrlCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedCandidate => SelectedCandidate != null;
    public bool HasSelectedWarnings => SelectedCandidateWarnings.Count > 0;
    public bool IsSelectedDuplicate => SelectedCandidate?.IsDuplicate == true;
    public string DuplicateMatchBanner => SelectedCandidate == null
        ? ""
        : SelectedCandidate.Item.MatchedDuplicateProduct is { } prod
            ? $"Trùng sản phẩm đã có trong kho D03: '{prod.Title ?? prod.ProductKey}' ({prod.Marketplace}). Không tự động ghi đè."
            : "Trùng với một ứng viên đang có trong Product Hunter.";

    public bool HasImportedReference => SelectedCandidate?.Item.Candidate.ImportedProductId != null;
    public string ImportedReferenceBanner => SelectedCandidate?.Item.ImportedProduct is { } p
        ? $"Đã đưa vào kho D03: {p.Title} ({p.ProductKey}) — đã sẵn sàng trên D06."
        : SelectedCandidate?.Item.Candidate.ImportedProductId is { } id
            ? $"Đã đưa vào kho D03 (ID: {id})."
            : "";

    public string SingleArchiveLabel => SelectedCandidate?.Item.Candidate.CandidateStatus == CandidateStatus.Archived ? "Khôi phục" : "Lưu trữ";

    // Editable candidate fields
    public string EditTitle { get => editTitle; set => SetProperty(ref editTitle, value); }
    public string EditCategory { get => editCategory; set => SetProperty(ref editCategory, value); }
    public string EditCurrentPrice { get => editCurrentPrice; set => SetProperty(ref editCurrentPrice, value); }
    public string EditOriginalPrice { get => editOriginalPrice; set => SetProperty(ref editOriginalPrice, value); }
    public string EditShopName { get => editShopName; set => SetProperty(ref editShopName, value); }
    public string EditDescription { get => editDescription; set => SetProperty(ref editDescription, value); }
    public string EditSpecifications { get => editSpecifications; set => SetProperty(ref editSpecifications, value); }
    public string EditImageUrl { get => editImageUrl; set => SetProperty(ref editImageUrl, value); }
    public string EditAffiliateUrl { get => editAffiliateUrl; set => SetProperty(ref editAffiliateUrl, value); }
    public string EditCommissionRate { get => editCommissionRate; set => SetProperty(ref editCommissionRate, value); }
    public string EditEstimatedCommission { get => editEstimatedCommission; set => SetProperty(ref editEstimatedCommission, value); }
    public bool EditMarkVerified { get => editMarkVerified; set => SetProperty(ref editMarkVerified, value); }
    public string? EditError
    {
        get => editError;
        private set { if (SetProperty(ref editError, value)) OnPropertyChanged(nameof(HasEditError)); }
    }
    public bool HasEditError => !string.IsNullOrWhiteSpace(editError);

    // Import Modal properties
    public bool IsImportModalOpen { get => isImportModalOpen; set => SetProperty(ref isImportModalOpen, value); }
    public bool IsBulkUrlMode { get => isBulkUrlMode; private set => SetProperty(ref isBulkUrlMode, value); }
    public string ImportModalHeading { get => importModalHeading; private set => SetProperty(ref importModalHeading, value); }
    public string BulkUrlsInput { get => bulkUrlsInput; set => SetProperty(ref bulkUrlsInput, value); }
    public string SelectedExplicitMarketplace { get => selectedExplicitMarketplace; set => SetProperty(ref selectedExplicitMarketplace, value); }
    public bool SaveDuplicatesForAudit { get => saveDuplicatesForAudit; set => SetProperty(ref saveDuplicatesForAudit, value); }

    public bool IsParsingImport
    {
        get => isParsingImport;
        private set
        {
            if (SetProperty(ref isParsingImport, value))
            {
                RunBulkPreviewCommand.NotifyCanExecuteChanged();
                CancelImportOperationCommand.NotifyCanExecuteChanged();
                CommitImportCommand.NotifyCanExecuteChanged();
                PromoteSelectedCommand.NotifyCanExecuteChanged();
                RejectSelectedCommand.NotifyCanExecuteChanged();
                ArchiveSelectedCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string ImportProgressText { get => importProgressText; private set => SetProperty(ref importProgressText, value); }
    public string? ImportError
    {
        get => importError;
        private set { if (SetProperty(ref importError, value)) OnPropertyChanged(nameof(HasImportError)); }
    }
    public bool HasImportError => !string.IsNullOrWhiteSpace(importError);
    public bool HasPreviewRows => PreviewRows.Count > 0;
    public string PreviewSummaryText => activePreview == null
        ? "Chưa có dữ liệu xem trước."
        : $"Tổng: {activePreview.TotalRows} dòng · Mới hợp lệ: {activePreview.ValidUniqueRows} · Trùng lặp: {activePreview.DuplicateRows} · Lỗi: {activePreview.InvalidRows}";

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var metrics = await hunterService.GetSummaryMetricsAsync(ct);
        TotalActiveCount = metrics.TotalActiveCandidates;
        AwaitingReviewCount = metrics.AwaitingReviewCount;
        DuplicateCount = metrics.DuplicateCount;
        ImportedCount = metrics.ImportedCount;

        CandidateStatus? status = SelectedStatusFilter switch
        {
            "Sẵn sàng duyệt" => CandidateStatus.ReadyForReview,
            "Thiếu tiêu đề" => CandidateStatus.NeedsMetadata,
            "Trùng lặp" => CandidateStatus.Duplicate,
            "Đã nhập D03" => CandidateStatus.Imported,
            "Từ chối" => CandidateStatus.Rejected,
            "Lưu trữ" => CandidateStatus.Archived,
            _ => null
        };

        bool? onlyDupes = SelectedDuplicateFilter switch
        {
            "Chỉ trùng lặp" => true,
            "Không trùng" => false,
            _ => null
        };

        var items = await hunterService.QueryCandidatesAsync(
            search: SearchQuery,
            marketplace: SelectedMarketplace,
            status: status,
            sourceProvider: SelectedSourceFilter,
            onlyDuplicates: onlyDupes,
            includeArchived: IncludeArchived || status == CandidateStatus.Archived,
            ct: ct);

        var prevSelectedId = SelectedCandidate?.Id;
        var prevCheckedIds = Candidates.Where(c => c.IsSelected).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);

        // Refresh distinct source list without clearing SelectedSourceFilter display
        var allSources = items.Select(x => x.Candidate.SourceProvider).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToArray();
        var curSrc = SelectedSourceFilter;
        Sources.Clear();
        Sources.Add("Tất cả nguồn");
        foreach (var s in allSources)
            Sources.Add(s);
        selectedSourceFilter = Sources.Contains(curSrc) ? curSrc : "Tất cả nguồn";
        OnPropertyChanged(nameof(SelectedSourceFilter));

        Candidates.Clear();
        foreach (var item in items)
        {
            var row = new CandidateRowViewModel(item, NotifySelectionChanged);
            if (prevCheckedIds.Contains(row.Id))
                row.IsSelected = true;
            Candidates.Add(row);
        }

        SelectedCandidate = Candidates.FirstOrDefault(c => c.Id == prevSelectedId) ?? Candidates.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
        NotifySelectionChanged();
    }

    public void SaveCsvTemplateToFile(string filePath)
    {
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        File.WriteAllText(filePath, ProductHunterService.BuildCsvTemplateUtf8Content(), utf8Bom);
        feedback.ShowToast("Đã tải tệp mẫu CSV", $"Đã lưu mẫu CSV chuẩn UTF-8 BOM tại {Path.GetFileName(filePath)}.", "Success");
    }

    public async Task PreviewCsvFileAsync(string filePath)
    {
        IsBulkUrlMode = false;
        ImportModalHeading = $"Xem trước nhập CSV · {Path.GetFileName(filePath)}";
        ImportError = null;
        activePreview = null;
        PreviewRows.Clear();
        IsImportModalOpen = true;

        await RunPreviewCoreAsync(CsvDiscoveryProvider.Id, new DiscoveryRequest(FilePath: filePath, SourceReference: Path.GetFileName(filePath)));
    }

    private void OpenBulkUrlModal()
    {
        IsBulkUrlMode = true;
        ImportModalHeading = "Nhập nhiều URL sản phẩm (mỗi dòng 1 URL)";
        ImportError = null;
        ImportProgressText = "";
        activePreview = null;
        PreviewRows.Clear();
        OnPropertyChanged(nameof(HasPreviewRows));
        OnPropertyChanged(nameof(PreviewSummaryText));
        CommitImportCommand.NotifyCanExecuteChanged();
        IsImportModalOpen = true;
    }

    private void CloseImportModal()
    {
        importCts?.Cancel();
        IsImportModalOpen = false;
    }

    private async Task ImportFromClipboardAsync()
    {
        var text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        if (string.IsNullOrWhiteSpace(text))
        {
            feedback.ShowToast("Clipboard trống", "Hãy sao chép 1 hoặc nhiều URL sản phẩm trước khi dán.", "Warning");
            return;
        }

        IsBulkUrlMode = true;
        BulkUrlsInput = text;
        ImportModalHeading = "Xem trước nhập URL từ Clipboard";
        ImportError = null;
        activePreview = null;
        PreviewRows.Clear();
        IsImportModalOpen = true;

        await RunPreviewCoreAsync(ClipboardDiscoveryProvider.Id, new DiscoveryRequest(
            RawText: text,
            ExplicitMarketplace: SelectedExplicitMarketplace == "Other" ? "Other" : null,
            SourceReference: "Clipboard"));
    }

    private async Task RunBulkUrlPreviewAsync()
    {
        await RunPreviewCoreAsync(ManualUrlDiscoveryProvider.Id, new DiscoveryRequest(
            RawText: BulkUrlsInput,
            ExplicitMarketplace: SelectedExplicitMarketplace == "Other" ? "Other" : null,
            SourceReference: "BulkUrlPaste"));
    }

    private async Task RunPreviewCoreAsync(string providerId, DiscoveryRequest request)
    {
        ImportError = null;
        IsParsingImport = true;
        ImportProgressText = "Đang phân tích và kiểm tra trùng lặp cục bộ...";
        PreviewRows.Clear();
        activePreview = null;

        importCts?.Dispose();
        importCts = new CancellationTokenSource();
        var progress = new Progress<DiscoveryProgress>(p => ImportProgressText = p.StageMessage);

        try
        {
            var result = await hunterService.PreviewDiscoveryAsync(providerId, request, progress, importCts.Token);
            activePreview = result;
            if (result.Errors.Count > 0 && result.Rows.Count == 0)
            {
                ImportError = string.Join(" ", result.Errors);
            }
            else
            {
                // Cap visible preview rows in UI DataGrid to 300 for ultra-snappy rendering while committing ALL rows
                foreach (var row in result.Rows.Take(300))
                    PreviewRows.Add(new DiscoveryPreviewRowViewModel(row));
                ImportProgressText = result.Rows.Count > 300
                    ? $"Đã phân tích xong {result.Rows.Count} dòng (hiển thị 300 dòng đầu; lưu toàn bộ khi xác nhận)."
                    : $"Đã phân tích xong {result.Rows.Count} dòng.";
            }

            OnPropertyChanged(nameof(HasPreviewRows));
            OnPropertyChanged(nameof(PreviewSummaryText));
            CommitImportCommand.NotifyCanExecuteChanged();
        }
        catch (OperationCanceledException)
        {
            ImportProgressText = "Đã hủy phân tích nhập liệu.";
        }
        finally
        {
            IsParsingImport = false;
            importCts?.Dispose();
            importCts = null;
        }
    }

    private bool CanCommitPreview() => !IsParsingImport && activePreview != null && activePreview.TotalRows > 0 && (activePreview.ValidUniqueRows > 0 || (SaveDuplicatesForAudit && activePreview.DuplicateRows > 0));

    private async Task CommitActivePreviewAsync()
    {
        if (activePreview == null) return;
        IsParsingImport = true;
        ImportProgressText = "Đang lưu lô ứng viên vào SQLite (1 transaction)...";
        importCts?.Dispose();
        importCts = new CancellationTokenSource();

        try
        {
            var commit = await hunterService.CommitPreviewAsync(activePreview, SaveDuplicatesForAudit, importCts.Token);
            IsImportModalOpen = false;
            BulkUrlsInput = "";
            await LoadAsync();
            feedback.ShowToast(
                "Đã nhập ứng viên vào Product Hunter",
                $"Đã lưu {commit.SavedCandidates} ứng viên ({commit.Batch.ValidRows} mới, {commit.SavedDuplicates} trùng đối chiếu, bỏ qua {commit.SkippedInvalidOrInBatchDuplicates} lỗi/trùng lô).",
                "Success");
        }
        catch (OperationCanceledException)
        {
            ImportProgressText = "Đã hủy lưu ứng viên.";
        }
        finally
        {
            IsParsingImport = false;
            importCts?.Dispose();
            importCts = null;
        }
    }

    private void SelectAllPromotable()
    {
        foreach (var row in Candidates)
            row.IsSelected = row.CanPromote;
        NotifySelectionChanged();
    }

    private void ClearSelection()
    {
        foreach (var row in Candidates)
            row.IsSelected = false;
        NotifySelectionChanged();
    }

    private async Task PromoteSelectedAsync()
    {
        var ids = Candidates.Where(c => c.IsSelected).Select(c => c.Id).ToArray();
        var result = await hunterService.PromoteCandidatesToCatalogAsync(ids);
        await LoadAsync();

        if (result.PromotedCount > 0)
        {
            feedback.ShowToast(
                $"Đã đưa {result.PromotedCount} sản phẩm vào kho D03",
                $"Tạo kèm {result.AffiliateLinksCreatedCount} link affiliate (ManualOnly/Blocked). Sản phẩm đã sẵn sàng ngay trên D03 và D06.",
                "Success");
        }
        else
        {
            feedback.ShowToast(
                "Không có ứng viên đủ điều kiện đưa vào D03",
                string.Join(" ", result.SkippedReasons.Take(3)),
                "Warning");
        }
    }

    private async Task PromoteSingleSelectedAsync()
    {
        if (SelectedCandidate == null) return;
        var result = await hunterService.PromoteCandidatesToCatalogAsync([SelectedCandidate.Id]);
        await LoadAsync();
        if (result.PromotedCount > 0)
            feedback.ShowToast("Đã đưa vào kho sản phẩm D03", "Sản phẩm đã sẵn sàng trên D03 và D06 mà không cần khởi động lại.", "Success");
        else
            feedback.ShowToast("Chưa thể đưa vào D03", string.Join(" ", result.SkippedReasons), "Warning");
    }

    private async Task RejectSelectedAsync()
    {
        var ids = Candidates.Where(c => c.IsSelected).Select(c => c.Id).ToArray();
        var count = await hunterService.RejectCandidatesAsync(ids);
        await LoadAsync();
        feedback.ShowToast("Đã từ chối ứng viên", $"Đã chuyển {count} ứng viên sang trạng thái Từ chối.", "Warning");
    }

    private async Task RejectSingleSelectedAsync()
    {
        if (SelectedCandidate == null) return;
        await hunterService.RejectCandidatesAsync([SelectedCandidate.Id]);
        await LoadAsync();
        feedback.ShowToast("Đã từ chối ứng viên", "Ứng viên đã chuyển sang trạng thái Từ chối.", "Warning");
    }

    private async Task ArchiveSelectedAsync()
    {
        var ids = Candidates.Where(c => c.IsSelected).Select(c => c.Id).ToArray();
        var count = await hunterService.SetArchivedAsync(ids, archived: true);
        await LoadAsync();
        feedback.ShowToast("Đã lưu trữ ứng viên", $"Đã lưu trữ {count} ứng viên.", "Info");
    }

    private async Task ToggleArchiveSingleSelectedAsync()
    {
        if (SelectedCandidate == null) return;
        var archive = SelectedCandidate.Item.Candidate.CandidateStatus != CandidateStatus.Archived;
        await hunterService.SetArchivedAsync([SelectedCandidate.Id], archive);
        await LoadAsync();
        feedback.ShowToast(archive ? "Đã lưu trữ ứng viên" : "Đã khôi phục ứng viên", "Trạng thái ứng viên đã được cập nhật.", "Info");
    }

    private async Task SaveSelectedCandidateAsync()
    {
        if (SelectedCandidate == null) return;
        EditError = null;
        try
        {
            var curPrice = ParseOptionalDecimal(EditCurrentPrice, "Giá hiện tại");
            var origPrice = ParseOptionalDecimal(EditOriginalPrice, "Giá gốc");
            var commRate = ParseOptionalDecimal(EditCommissionRate, "Tỷ lệ hoa hồng");
            var estComm = ParseOptionalDecimal(EditEstimatedCommission, "Hoa hồng ước tính");

            var updated = await hunterService.UpdateCandidateAsync(new CandidateEditRequest(
                CandidateId: SelectedCandidate.Id,
                ProductTitle: EditTitle,
                Description: EditDescription,
                Category: EditCategory,
                CurrentPriceVnd: curPrice,
                OriginalPriceVnd: origPrice,
                ShopName: EditShopName,
                Specifications: EditSpecifications,
                ImageReference: EditImageUrl,
                AffiliateUrl: EditAffiliateUrl,
                CommissionRate: commRate,
                EstimatedCommissionVnd: estComm,
                MarkVerified: EditMarkVerified));

            await LoadAsync();
            SelectedCandidate = Candidates.FirstOrDefault(c => c.Id == updated.Id);
            feedback.ShowToast("Đã lưu metadata ứng viên", $"Trạng thái hiện tại: {CandidateRowViewModel.FormatStatus(updated.CandidateStatus)}.", "Success");
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            EditError = ex.Message;
        }
    }

    private void OpenSelectedOriginalUrl()
    {
        if (SelectedCandidate == null) return;
        Process.Start(new ProcessStartInfo(SelectedCandidate.Item.Candidate.OriginalUrl) { UseShellExecute = true });
    }

    private void LoadEditorFromCandidate(CandidateRowViewModel? row)
    {
        EditError = null;
        SelectedCandidateWarnings.Clear();
        if (row == null)
        {
            EditTitle = EditCategory = EditCurrentPrice = EditOriginalPrice = EditShopName = "";
            EditDescription = EditSpecifications = EditImageUrl = EditAffiliateUrl = EditCommissionRate = EditEstimatedCommission = "";
            EditMarkVerified = false;
        }
        else
        {
            var c = row.Item.Candidate;
            EditTitle = c.ProductTitle ?? "";
            EditCategory = c.Category ?? "";
            EditCurrentPrice = c.CurrentPriceVnd?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
            EditOriginalPrice = c.OriginalPriceVnd?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
            EditShopName = c.ShopName ?? "";
            EditDescription = c.Description ?? "";
            EditSpecifications = c.Specifications ?? "";
            EditImageUrl = c.ImageReference ?? "";
            EditAffiliateUrl = c.AffiliateUrl ?? "";
            EditCommissionRate = c.CommissionRate?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
            EditEstimatedCommission = c.EstimatedCommissionVnd?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
            EditMarkVerified = c.MetadataVerificationStatus == MetadataStatus.ManualVerified;

            if (c.ValidationWarnings != null)
            {
                foreach (var w in c.ValidationWarnings)
                    SelectedCandidateWarnings.Add(w);
            }
        }
        OnPropertyChanged(nameof(HasSelectedWarnings));
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(PromoteSelectedLabel));
        PromoteSelectedCommand.NotifyCanExecuteChanged();
        RejectSelectedCommand.NotifyCanExecuteChanged();
        ArchiveSelectedCommand.NotifyCanExecuteChanged();
    }

    private void BuildProviderSummary()
    {
        var list = hunterService.GetProviderStatuses();
        var available = list.Count(p => p.Capabilities.IsAvailable);
        var unavailable = list.Count(p => !p.Capabilities.IsAvailable);
        ProviderAvailabilitySummary =
            $"Nguồn sẵn sàng ({available}): URL thủ công, Clipboard, CSV UTF-8 · API sàn chưa cấp quyền ({unavailable}): Shopee/TikTok/Lazada Open API (không scraping trái phép)";
    }

    private static decimal? ParseOptionalDecimal(string raw, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var cleaned = raw.Trim().Replace(",", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
        if (!decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var val))
            throw new InvalidDataException($"{fieldName} phải là số hợp lệ.");
        return val;
    }

    private void HandleError(Exception ex)
    {
        ImportError = ex.Message;
        feedback.ShowToast("Lỗi Product Hunter", ex.Message, "Error");
    }
}
