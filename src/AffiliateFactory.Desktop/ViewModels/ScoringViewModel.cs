using System.Globalization;
using System.IO;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed record CriterionLine(string Name, string Points, string Detail, string Source, string? Warning);

public sealed class ScoreItem(ScoringRow row, string model, string[] labels) : ObservableObject
{
    public static readonly string[] Criteria = ["Hoa hồng", "Nhu cầu", "Giá", "Nội dung", "Khách hàng", "Metadata"];
    private bool marked;
    public bool Marked { get => marked; set => SetProperty(ref marked, value); }
    public ScoringRow Row => row;
    public ScoreTarget Target => row.Input.Target;
    public string Title => row.Input.Product.Title ?? row.Input.Product.ProductKey;
    public string Market => row.Input.Product.Marketplace;
    public string Category => row.Input.Product.Category ?? "Chưa rõ";
    public string Origin => Target.Hunter ? "Hunter" : "D03";
    public string Gate => row.Input.Eligibility.ToString();
    public string Subtitle => $"{Origin} · {Market} · {Category}";
    public ProductScore? Score => row.Current;
    public string PriorityLabel => Score == null ? "—" : labels[(int)Score.Priority];
    public string ScoreText => Score == null ? "—" : $"{Score.Confirmed}/100";
    public string Coverage => Score == null ? "—" : $"{Score.Coverage}%";
    public string Gross => Score?.GrossVnd is decimal amount ? $"{amount:N0} đ" : "—";
    public string State => row.Stale ? "Cần tính lại" : Score == null ? "Chưa chấm" :
        row.Evaluation == null ? "Đã chấm" : row.Evaluation.Fingerprint != row.Fingerprint ||
        row.Evaluation.Model != model || row.Evaluation.PromptVersion != ProductEvaluationService.PromptVersion
        ? "AI đã cũ" : "Đã có AI";
    public string Range => Score == null ? State : $"Đã có {ScoreText}  ·  Khoảng {Score.Confirmed}–{Score.Possible}";
    public string Detail => Score == null ? "Chấm điểm cục bộ để xem từng tiêu chí." :
        $"Phủ {Coverage}  ·  {PriorityLabel}  ·  v{Score.ProfileVersion}  ·  {Score.ScoredUtc.ToLocalTime():dd/MM HH:mm}";
    public IEnumerable<CriterionLine>? Lines => Score?.Breakdown.Select(b => new CriterionLine(Criteria[(int)b.Criterion],
        $"{b.Points?.ToString() ?? "?"} / {b.Weight}", b.Explanation,
        $"{b.Evidence.Verification} · {(b.Criterion == Criterion.Commission ? b.Evidence.Source.Split(" · ")[0] : b.Evidence.Source)} · {b.Evidence.AtUtc?.ToLocalTime().ToString("dd/MM/yy HH:mm") ?? "chưa có mốc"}",
        b.Evidence.Warning));
    public string Advice => State == "Đã có AI" ? Format(row.Evaluation!) : "Chưa có gợi ý hiện hành. Chỉ gửi sản phẩm đã chọn khi bạn xác nhận.";
    public static string Format(ProductEvaluation e)
    {
        var a = e.Advice;
        return $"{e.Model} · {(e.FromCache ? "Cache" : "AI")} · {e.EvaluatedUtc.ToLocalTime():dd/MM HH:mm}\n{e.PromptVersion} · v{e.ProfileVersion}\n\n" +
            $"{a.Summary}\n\nNhóm khách · {string.Join(", ", a.TargetAudiences)}\nNhu cầu · {string.Join(", ", a.CustomerNeeds)}\n" +
            $"Tình huống · {string.Join(", ", a.UseCases)}\nGóc viết · {string.Join(", ", a.ContentAngles)}\n" +
            $"Băn khoăn · {string.Join(" ", a.PurchaseObjections)}\nCòn thiếu · {string.Join(", ", a.MissingEvidence)}\n" +
            $"Lưu ý · {string.Join(", ", a.RiskWarnings)}\n\nĐề xuất · {a.RecommendedNextAction}";
    }
}

public sealed class ScoringViewModel : ObservableObject
{
    private readonly ProductScoringService service;
    private readonly IScoringStore store;
    private readonly ProductEvaluationService evaluation;
    private readonly AIContentService content;
    private readonly IShellFeedbackService feedback;
    private readonly INavigationService nav;
    private ScoreItem[] all = [];
    private ScoreItem? selected;
    private string query = "", status = "", history = "";
    private int filter, pane, revision;
    private CancellationTokenSource? running;
    private bool editing;
    private ScoreTarget? editingTarget;

    public ScoringViewModel(ProductScoringService service, IScoringStore store, ProductEvaluationService evaluation,
        AIContentService content, IShellFeedbackService feedback, INavigationService nav, AccountManagerService accounts)
    {
        this.service = service;
        this.store = store;
        this.evaluation = evaluation;
        this.content = content;
        this.feedback = feedback;
        this.nav = nav;
        accounts.AccountsChanged += async (_, _) => { try { await LoadAsync(); } catch (Exception ex) { Fail(ex); } };
        ScoreAll = new(() => ScoreAsync(true));
        ScoreSelected = new(() => ScoreAsync(false));
        Cancel = new(() => running?.Cancel());
        Evaluate = new(RequestEvaluation);
        OpenSource = new(() => OpenAsync(false), onError: Fail);
        OpenContent = new(() => OpenAsync(true), onError: Fail);
        Profile = new(() => Edit(false));
        Demand = new(() => Edit(true));
        Restore = new(() => Editor.Restore());
        Save = new(SaveAsync, onError: Fail);
        Close = new(() => Editing = false);
    }

    public AsyncRelayCommand ScoreAll { get; }
    public AsyncRelayCommand ScoreSelected { get; }
    public RelayCommand Cancel { get; }
    public RelayCommand Evaluate { get; }
    public AsyncRelayCommand OpenSource { get; }
    public AsyncRelayCommand OpenContent { get; }
    public RelayCommand Profile { get; }
    public RelayCommand Demand { get; }
    public RelayCommand Restore { get; }
    public AsyncRelayCommand Save { get; }
    public RelayCommand Close { get; }
    public ScoringEditor Editor { get; private set; } = new();
    public bool Editing { get => editing; set => SetProperty(ref editing, value); }
    public bool Ready => running == null;
    public ScoringSnapshot? Snapshot { get; private set; }
    public string Quota { get; private set; } = "";
    public string Message { get => status; set => SetProperty(ref status, value); }
    public string History { get => history; set => SetProperty(ref history, value); }
    public ScoreItem[] Rows { get; private set; } = [];
    public bool Empty => Rows.Length == 0;
    public bool CanOpenContent => Selected is { Score: not null, Target.Hunter: false };
    public string[] Filters { get; } = ["Tên, sàn, nhóm", "Điểm tối thiểu", "Độ phủ tối thiểu", "Gộp tối thiểu", "Ưu tiên", "Sàn", "Danh mục", "Affiliate", "Trạng thái", "Nguồn"];
    public int Filter { get => filter; set { if (SetProperty(ref filter, value)) Apply(); } }
    public string Query { get => query; set { if (SetProperty(ref query, value)) Apply(); } }
    public int Pane { get => pane; set { if (SetProperty(ref pane, value) && value == 2) _ = LoadHistoryAsync(); } }
    public ScoreItem? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            OnPropertyChanged(nameof(CanOpenContent));
            if (Pane == 2) _ = LoadHistoryAsync();
        }
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var ticket = ++revision;
        var snapshot = await service.LoadAsync(ct);
        var u = await content.GetUsageSummaryAsync(ct);
        if (ticket != revision) return;
        Snapshot = snapshot;
        Quota = $"Gemini · {u.SelectedModel}   {u.GenerationsUsed}/{Math.Min(20,u.DailyCallLimit)} lượt   {u.ActualTotalTokens:N0} + {u.ReservedTokens:N0} dự trữ / {Math.Min(50000,u.DailyTokenLimit):N0} token   {u.CacheHits} cache" +
            (u.IsExhausted || u.GenerationsUsed >= Math.Min(20,u.DailyCallLimit) || u.ActualTotalTokens + u.ReservedTokens >= Math.Min(50000,u.DailyTokenLimit) || u.RetryAfterUtc > DateTimeOffset.UtcNow ? " · Tạm dừng" : !u.HasApiKey || !u.FreeTierConfirmed ? " · Kiểm tra D02" : "");
        var marked = all.Where(i => i.Marked).Select(i => i.Target).ToHashSet();
        var labels = snapshot.Profile.Labels ?? ScoringProfile.DefaultLabels;
        all = snapshot.Rows.Select(r => new ScoreItem(r, u.SelectedModel, labels) { Marked = marked.Contains(r.Input.Target) }).ToArray();
        Apply();
        OnPropertyChanged(nameof(Snapshot));
        OnPropertyChanged(nameof(Quota));
    }

    private void Apply()
    {
        var prev = Selected?.Target;
        var q = Query.Trim();
        bool number = decimal.TryParse(q, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var min);
        bool Matches(ScoreItem i) => q.Length == 0 || Filter switch
        {
            1 => number && i.Score?.Confirmed >= min, 2 => number && i.Score?.Coverage >= min,
            3 => number && i.Score?.GrossVnd >= min,
            _ => (Filter switch { 4 => i.PriorityLabel, 5 => i.Market, 6 => i.Category, 7 => i.Gate,
                8 => i.State, 9 => i.Origin, _ => i.Title + " " + i.Subtitle }).Contains(q, StringComparison.OrdinalIgnoreCase)
        };
        Rows = all.Where(Matches).OrderByDescending(i => i.Score?.Confirmed).ThenBy(i => i.Title).ToArray();
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(Empty));
        Selected = Rows.FirstOrDefault(i => i.Target == prev) ?? Rows.FirstOrDefault();
    }

    private async Task LoadHistoryAsync()
    {
        var item = Selected;
        History = "";
        if (item == null) return;
        try
        {
            var (scores, ai) = await store.HistoryAsync(item.Target, default);
            if (item != Selected) return;
            History = $"Lịch sử · {scores.Length} điểm · {ai.Length} AI\n" +
                string.Join("\n", scores.Select(s => $"{s.ScoredUtc.ToLocalTime():dd/MM HH:mm} · {(s.Target.Hunter ? "Hunter" : "D03")} v{s.ProfileVersion} · {s.Confirmed}/100 · phủ {s.Coverage}%")) +
                "\n\n" + string.Join("\n\n", ai.Select(ScoreItem.Format));
        }
        catch (Exception ex) { Fail(ex); }
    }

    private ScoreItem[] Chosen()
    {
        var items = Rows.Where(r => r.Marked).ToArray();
        return items.Length == 0 && Selected is { } item ? [item] : items;
    }

    public Task ScoreAsync(bool entire)
    {
        var ids = entire ? null : Chosen().Select(x => x.Target).ToHashSet();
        return Run(async ct =>
        {
            var count = await service.RecalculateAsync(ids, ct);
            Message = $"Cập nhật {count} mục · Bỏ qua điểm còn mới";
        });
    }

    private void RequestEvaluation()
    {
        var items = Chosen();
        if (items.Length == 0 || items.Any(i => i.Score == null || string.IsNullOrWhiteSpace(i.Row.Input.Product.Title)))
        {
            Message = "Cần tên và điểm còn hiệu lực trước khi dùng AI.";
            return;
        }
        feedback.ShowConfirmation("Đánh giá bằng Gemini",
            $"Dự kiến {items.Length} lượt tạo trước cache. {string.Join(", ", items.Take(3).Select(i => i.Title))}… " +
            "Xác nhận có quyền gửi tên, danh mục, giá và trạng thái đã lọc lên Free Tier, không có dữ liệu cá nhân. Dùng chung hạn mức D06.",
            "Đánh giá", () => Run(async ct =>
            {
                int done = 0, hits = 0;
                foreach (var item in items)
                {
                    ct.ThrowIfCancellationRequested();
                    Message = $"Gemini · {done}/{items.Length}";
                    if ((await evaluation.EvaluateAsync(item.Row, ct)).FromCache) hits++;
                    done++;
                }
                Message = $"Đã đánh giá {done} · {hits} cache";
                Pane = 1;
            }), false);
    }

    public event EventHandler? Changed;
    private async Task Run(Func<CancellationToken,Task> action)
    {
        if (!Ready) return;
        running = new();
        OnPropertyChanged(nameof(Ready));
        Message = "Đang xử lý…";
        try { await action(running.Token); }
        catch (OperationCanceledException) { Message = "Đã hủy. Giữ kết quả đã lưu."; }
        catch (Exception ex) { Fail(ex); }
        finally
        {
            running.Dispose();
            running = null;
            OnPropertyChanged(nameof(Ready));
            try { await LoadAsync(); Changed?.Invoke(this, EventArgs.Empty); }
            catch (Exception ex) { Fail(ex); }
        }
    }

    private void Fail(Exception ex)
    {
        Message = ex is InvalidDataException or AiError ? ex.Message : "Không thể hoàn tất. Kiểm tra dữ liệu và tải lại.";
        feedback.ShowToast("Đánh giá", Message, "Warning");
    }

    public void Edit(bool demand)
    {
        if (Snapshot == null || demand && Selected == null) return;
        editingTarget = demand ? Selected!.Target : null;
        Editor = new ScoringEditor(Snapshot.Profile, demand, Selected?.Row.Input.Demand, Selected?.Title);
        OnPropertyChanged(nameof(Editor));
        Editing = true;
    }

    public async Task SaveAsync()
    {
        if (editingTarget != null)
            await store.SaveDemandAsync(editingTarget, Editor.BuildEvidence(), default);
        else
            await store.SaveProfileAsync(Editor.BuildProfile(), default);
        Editing = false;
        Message = "Đã lưu · Chấm lại các mục cũ";
        await LoadAsync();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task OpenAsync(bool studio)
    {
        if (Selected is not { } item) return;
        if (!studio && nav.CurrentViewModel is ProductsViewModel products)
            await products.FocusAsync(item.Target);
        else if (studio && CanOpenContent)
        {
            nav.NavigateTo(NavigationSection.Content);
            var vm = (ContentViewModel)nav.CurrentViewModel;
            vm.ActiveTabIndex = 0;
            vm.ProductSearchQuery = "";
            await vm.RefreshAsync();
            vm.SelectedCatalogProduct = vm.FilteredProducts.FirstOrDefault(x => x.Product.Id == item.Target.Id);
        }
    }
}
