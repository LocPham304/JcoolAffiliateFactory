using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AffiliateFactory.Application.Prompts;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed record ContentGenerationResult(
    IReadOnlyList<ContentDraft> Drafts,
    bool FromCache,
    string ProviderName,
    string ModelId,
    string PromptVersion,
    AiDailyUsage TodayUsage);

public sealed record ContentDraftEditRequest(
    string DraftId,
    string? TitleIntro,
    string BodyText,
    string? CallToAction,
    IReadOnlyList<string>? Hashtags,
    string DisclosureText);

public sealed record ContentDraftViewItem(
    ContentDraft Draft,
    Product? Product,
    int CharacterCount)
{
    public string ProductTitle => Product?.Title ?? Product?.ProductKey ?? Draft.ProductId;
    public string Marketplace => Product?.Marketplace ?? "Không rõ";
    public bool CanExportAffiliateUrl =>
        !string.IsNullOrWhiteSpace(Draft.AppendedAffiliateUrl) &&
        Draft.AffiliateEligibilityStatus == EligibilityStatus.Confirmed;
}

public sealed record ContentSummaryMetrics(
    int TotalActiveDrafts,
    int AwaitingReviewCount,
    int ApprovedDryOnlyCount,
    int RejectedCount,
    int ArchivedCount);

public sealed record AiUsageSummarySnapshot(
    string ProviderName,
    string SelectedModel,
    string PacificDate,
    bool HasApiKey,
    bool FreeTierConfirmed,
    int DailyCallLimit,
    long DailyTokenLimit,
    int RequestsUsed,
    int GenerationsUsed,
    int CacheHits,
    long ActualInputTokens,
    long ActualOutputTokens,
    long ActualThoughtTokens,
    long ActualTotalTokens,
    long ReservedTokens,
    bool IsExhausted,
    DateTimeOffset? RetryAfterUtc);

public sealed class AIContentService(
    IAIProvider aiProvider,
    IAiStateStore aiStateStore,
    IAppRepository repository,
    AccountManagerService accountManager,
    PromptTemplateLibrary promptLibrary,
    ISensitiveDataRedactor redactor,
    TimeProvider clock)
{
    public const int CacheDurationMinutes = 30;
    public const int DefaultRpm = 15;
    public const int DefaultTpm = 250_000;
    public const int DefaultRpd = 500;

    public event EventHandler? DraftsChanged;

    public string CurrentPromptVersion => promptLibrary.TemplateVersion;

    public async Task<AiUsageSummarySnapshot> GetUsageSummaryAsync(CancellationToken ct = default)
    {
        var gemini = await accountManager.GetGeminiSnapshotAsync(ct);
        var state = aiStateStore.ReadState();
        var today = state.Today(clock.GetUtcNow());

        return new AiUsageSummarySnapshot(
            ProviderName: aiProvider.Name,
            SelectedModel: gemini.SelectedModel,
            PacificDate: today.Date,
            HasApiKey: gemini.HasApiKey,
            FreeTierConfirmed: gemini.FreeTierConfirmed,
            DailyCallLimit: gemini.DailyCallLimit,
            DailyTokenLimit: gemini.DailyTokenLimit,
            RequestsUsed: today.Requests,
            GenerationsUsed: today.Generations,
            CacheHits: today.Hits,
            ActualInputTokens: today.Input,
            ActualOutputTokens: today.Output,
            ActualThoughtTokens: today.Thoughts,
            ActualTotalTokens: today.Total,
            ReservedTokens: today.Reserved,
            IsExhausted: today.Exhausted,
            RetryAfterUtc: state.RetryAtUtc);
    }

    public async Task<ContentSummaryMetrics> GetSummaryMetricsAsync(CancellationToken ct = default)
    {
        var all = await repository.GetContentDraftsAsync(includeArchived: true, ct);
        var active = all.Where(d => !d.IsArchived && d.ReviewStatus != ReviewStatus.Archived).ToArray();
        return new ContentSummaryMetrics(
            TotalActiveDrafts: active.Length,
            AwaitingReviewCount: active.Count(d => d.ReviewStatus is ReviewStatus.Draft or ReviewStatus.Generated or ReviewStatus.NeedsReview or ReviewStatus.Pending),
            ApprovedDryOnlyCount: active.Count(d => d.ReviewStatus == ReviewStatus.ApprovedDryOnly),
            RejectedCount: active.Count(d => d.ReviewStatus == ReviewStatus.Rejected),
            ArchivedCount: all.Count(d => d.IsArchived || d.ReviewStatus == ReviewStatus.Archived));
    }

    public async Task<ContentGenerationResult> GenerateAsync(
        ContentGenerationRequest request,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(request.ProductId))
            throw new InvalidDataException("Vui lòng chọn sản phẩm từ kho (D03) trước khi sinh nội dung.");
        if (request.VariantCount is < 1 or > 3)
            throw new InvalidDataException("Số biến thể mỗi lần sinh phải từ 1 đến 3.");

        var gemini = await accountManager.GetGeminiSnapshotAsync(ct);
        if (!gemini.HasApiKey)
            throw new AiError("Chưa cấu hình khóa Gemini cục bộ. Vui lòng thiết lập khóa tại màn hình D02 — Tài khoản.");
        if (!gemini.FreeTierConfirmed)
            throw new AiError("Cần xác nhận đúng dự án Google AI Studio gói Free Tier (không bật billing) trước khi sinh nội dung AI.");

        var effectiveDailyCalls = Math.Min(gemini.DailyCallLimit, AiLimits.DefaultInternalDailyCalls);
        var effectiveDailyTokens = Math.Min(gemini.DailyTokenLimit, AiLimits.DefaultInternalDailyTokens);
        var limits = new AiLimits(DefaultRpm, DefaultTpm, DefaultRpd, effectiveDailyCalls, effectiveDailyTokens);
        limits.Validate();

        var product = await repository.GetProductByIdAsync(request.ProductId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy sản phẩm đã chọn trong kho SQLite.");

        var activeLinks = await repository.GetAffiliateLinksByProductAsync(product.Id, includeArchived: false, ct);
        AffiliateLink? selectedLink = null;
        if (!string.IsNullOrWhiteSpace(request.AffiliateLinkId))
            selectedLink = activeLinks.FirstOrDefault(l => l.Id == request.AffiliateLinkId);
        selectedLink ??= activeLinks.FirstOrDefault();

        var eligibilityStatus = selectedLink?.EligibilityStatus ?? EligibilityStatus.Blocked;
        var exactAffiliateUrl = selectedLink?.ConvertedUrl;

        var built = promptLibrary.BuildPrompt(product, eligibilityStatus, request);
        var cacheKey = ComputeCacheKey(
            aiProvider.Name,
            gemini.SelectedModel,
            built.TemplateVersion,
            built.MetadataFingerprint,
            request);

        var now = clock.GetUtcNow();
        var state = aiStateStore.ReadState();
        var today = state.Today(now);

        JsonElement rawJson;
        bool fromCache;

        if (state.CacheEntries.TryGetValue(cacheKey, out var cached) && cached.ExpiresUtc > now)
        {
            rawJson = cached.Result;
            fromCache = true;
            today.Hits++;
            aiStateStore.SaveState(state);
        }
        else
        {
            // Enforce local daily quota strictly before invoking provider
            if (today.Exhausted)
                throw new AiError("Đã hết hạn mức ngày. AI tạm dừng tới nửa đêm giờ Pacific.");
            if (state.RetryAtUtc is { } retryAt && retryAt > now)
                throw new AiError($"AI đang tạm dừng do giới hạn tạm thời. Thử lại sau {retryAt:u}.");
            if (today.Generations >= limits.DailyCalls)
                throw new AiError($"Đã đạt trần {limits.DailyCalls} lượt sinh nội dung/ngày. Không tự động nâng hạn mức.");
            if (today.Total + today.Reserved >= limits.DailyTokens)
                throw new AiError($"Đã chạm ngân sách {limits.DailyTokens:N0} token/ngày. Không tự động nâng hạn mức.");

            try
            {
                rawJson = await aiProvider.GenerateJsonAsync(gemini.SelectedModel, built.Task, limits, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (AiError)
            {
                await SyncUsageToSqliteAsync(gemini.SelectedModel, ct);
                throw;
            }
            catch (JsonException)
            {
                await SyncUsageToSqliteAsync(gemini.SelectedModel, ct);
                throw new AiError("Phản hồi JSON từ AI không đúng định dạng cấu trúc. Không lưu cache và không tạo bản nháp lỗi.");
            }
            catch (Exception)
            {
                await SyncUsageToSqliteAsync(gemini.SelectedModel, ct);
                throw new AiError("Không thể hoàn tất yêu cầu sinh nội dung từ nhà cung cấp AI. Vui lòng kiểm tra kết nối hoặc thử lại.");
            }

            // Validate before caching so malformed/unsafe responses are never cached
            _ = ParseAndValidateVariants(
                rawJson,
                product,
                selectedLink,
                eligibilityStatus,
                exactAffiliateUrl,
                request,
                built,
                gemini.SelectedModel,
                now);

            state = aiStateStore.ReadState();
            today = state.Today(clock.GetUtcNow());
            state.CacheEntries[cacheKey] = new AiCacheEntry(cacheKey, rawJson.Clone(), now.AddMinutes(CacheDurationMinutes));
            state.Cache = state.CacheEntries[cacheKey];
            aiStateStore.SaveState(state);
            fromCache = false;
        }

        var drafts = ParseAndValidateVariants(
            rawJson,
            product,
            selectedLink,
            eligibilityStatus,
            exactAffiliateUrl,
            request,
            built,
            gemini.SelectedModel,
            now);

        foreach (var draft in drafts)
            await repository.UpsertContentDraftAsync(draft, ct);

        await SyncUsageToSqliteAsync(gemini.SelectedModel, ct);

        await LogAsync(
            fromCache ? "CONTENT_CACHE_HIT" : "CONTENT_GENERATED",
            fromCache
                ? $"Trúng bộ nhớ đệm 30 phút ({drafts.Count} biến thể {request.TargetPlatform}/{request.Style}) cho {product.ProductKey} · 0 lượt API mới."
                : $"Đã sinh {drafts.Count} biến thể {request.TargetPlatform}/{request.Style} bằng {gemini.SelectedModel} ({built.TemplateVersion}) cho {product.ProductKey}.",
            ct);

        DraftsChanged?.Invoke(this, EventArgs.Empty);

        var latestState = aiStateStore.ReadState();
        var latestUsage = latestState.Today(clock.GetUtcNow());
        return new ContentGenerationResult(
            Drafts: drafts,
            FromCache: fromCache,
            ProviderName: aiProvider.Name,
            ModelId: gemini.SelectedModel,
            PromptVersion: built.TemplateVersion,
            TodayUsage: latestUsage);
    }

    public async Task<ContentDraft> UpdateDraftContentAsync(ContentDraftEditRequest request, CancellationToken ct = default)
    {
        var existing = await repository.GetContentDraftByIdAsync(request.DraftId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy bản nháp nội dung.");
        var product = await repository.GetProductByIdAsync(existing.ProductId, ct);

        var title = string.IsNullOrWhiteSpace(request.TitleIntro) ? null : request.TitleIntro.Trim();
        var body = (request.BodyText ?? "").Trim();
        var cta = string.IsNullOrWhiteSpace(request.CallToAction) ? null : request.CallToAction.Trim();
        var disclosure = string.IsNullOrWhiteSpace(request.DisclosureText)
            ? promptLibrary.DefaultDisclosure
            : request.DisclosureText.Trim();
        var tags = NormalizeHashtags(request.Hashtags);

        var safety = DomainValidation.ValidateGeneratedContent(
            existing.Channel,
            title,
            body,
            cta,
            tags,
            disclosure,
            product?.CurrentPriceVnd,
            product?.OriginalPriceVnd,
            product?.MetadataStatus ?? MetadataStatus.Unverified,
            existing.AffiliateEligibilityStatus);

        if (safety.HasBlockingViolations)
            throw new InvalidDataException(string.Join(" ", safety.BlockingViolations));

        var newHash = DomainValidation.ComputeContentApprovalHash(
            existing.Channel,
            existing.ProductId,
            existing.AffiliateLinkId,
            title,
            body,
            cta,
            tags,
            disclosure,
            existing.AppendedAffiliateUrl,
            existing.PromptVersion,
            existing.ModelId);

        var contentChanged = !string.Equals(newHash, existing.ContentDigestSha256, StringComparison.Ordinal);
        var wasApproved = existing.ReviewStatus is ReviewStatus.ApprovedDryOnly or ReviewStatus.ApprovedLive;

        // T06 §8: Any subsequent modification MUST invalidate previous approval.
        var nextStatus = contentChanged && wasApproved
            ? ReviewStatus.NeedsReview
            : existing.ReviewStatus == ReviewStatus.Archived ? ReviewStatus.NeedsReview : existing.ReviewStatus;

        var now = clock.GetUtcNow();
        var updated = existing with
        {
            TitleIntro = title,
            BodyText = body,
            CallToAction = cta,
            Hashtags = tags,
            DisclosureText = disclosure,
            ContentDigestSha256 = newHash,
            ValidationWarnings = safety.Warnings,
            ReviewStatus = nextStatus,
            ReviewedUtc = contentChanged && wasApproved ? null : existing.ReviewedUtc,
            IsArchived = false,
            UpdatedUtc = now
        };

        await repository.UpsertContentDraftAsync(updated, ct);
        await LogAsync(
            contentChanged && wasApproved ? "CONTENT_APPROVAL_INVALIDATED" : "CONTENT_DRAFT_EDITED",
            contentChanged && wasApproved
                ? $"Bản nháp {updated.Id[..8]} đã chỉnh sửa nội dung; trạng thái duyệt trước đó tự động hủy về NeedsReview."
                : $"Đã lưu chỉnh sửa bản nháp {updated.Id[..8]} ({updated.Channel}).",
            ct);

        DraftsChanged?.Invoke(this, EventArgs.Empty);
        return updated;
    }

    public async Task<ContentDraft> ApproveLocalDraftAsync(string draftId, CancellationToken ct = default)
    {
        var existing = await repository.GetContentDraftByIdAsync(draftId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy bản nháp nội dung.");
        var product = await repository.GetProductByIdAsync(existing.ProductId, ct);

        var safety = DomainValidation.ValidateGeneratedContent(
            existing.Channel,
            existing.TitleIntro,
            existing.BodyText,
            existing.CallToAction,
            existing.Hashtags,
            existing.DisclosureText,
            product?.CurrentPriceVnd,
            product?.OriginalPriceVnd,
            product?.MetadataStatus ?? MetadataStatus.Unverified,
            existing.AffiliateEligibilityStatus);

        if (safety.HasBlockingViolations)
            throw new InvalidDataException("Không thể duyệt bản nháp vì còn vi phạm an toàn nội dung: " + string.Join(" ", safety.BlockingViolations));

        var approvalHash = DomainValidation.ComputeContentApprovalHash(
            existing.Channel,
            existing.ProductId,
            existing.AffiliateLinkId,
            existing.TitleIntro,
            existing.BodyText,
            existing.CallToAction,
            existing.Hashtags,
            existing.DisclosureText,
            existing.AppendedAffiliateUrl,
            existing.PromptVersion,
            existing.ModelId);

        var now = clock.GetUtcNow();
        // T06 §8: Approval is strictly local preparation (ApprovedDryOnly), never authorizes external publishing.
        var approved = existing with
        {
            ContentDigestSha256 = approvalHash,
            ValidationWarnings = safety.Warnings,
            ReviewStatus = ReviewStatus.ApprovedDryOnly,
            IsDryRun = true,
            ReviewedUtc = now,
            IsArchived = false,
            UpdatedUtc = now
        };

        await repository.UpsertContentDraftAsync(approved, ct);
        await LogAsync("CONTENT_APPROVED_LOCAL",
            $"Đã duyệt chuẩn bị cục bộ (ApprovedDryOnly, SHA-256={approvalHash[..12]}...) cho bản nháp {approved.Id[..8]}.", ct);
        DraftsChanged?.Invoke(this, EventArgs.Empty);
        return approved;
    }

    public async Task<ContentDraft> RejectDraftAsync(string draftId, CancellationToken ct = default)
    {
        var existing = await repository.GetContentDraftByIdAsync(draftId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy bản nháp nội dung.");
        var now = clock.GetUtcNow();
        var rejected = existing with
        {
            ReviewStatus = ReviewStatus.Rejected,
            ReviewedUtc = now,
            UpdatedUtc = now
        };
        await repository.UpsertContentDraftAsync(rejected, ct);
        await LogAsync("CONTENT_REJECTED", $"Đã từ chối bản nháp {rejected.Id[..8]}.", ct);
        DraftsChanged?.Invoke(this, EventArgs.Empty);
        return rejected;
    }

    public async Task<ContentDraft> SetArchivedAsync(string draftId, bool archived, CancellationToken ct = default)
    {
        var existing = await repository.GetContentDraftByIdAsync(draftId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy bản nháp nội dung.");
        var now = clock.GetUtcNow();
        var updated = existing with
        {
            IsArchived = archived,
            ReviewStatus = archived ? ReviewStatus.Archived : ReviewStatus.NeedsReview,
            ReviewedUtc = archived ? existing.ReviewedUtc : null,
            UpdatedUtc = now
        };
        await repository.UpsertContentDraftAsync(updated, ct);
        await LogAsync(archived ? "CONTENT_ARCHIVED" : "CONTENT_RESTORED",
            archived ? $"Đã lưu trữ bản nháp {updated.Id[..8]}." : $"Đã khôi phục bản nháp {updated.Id[..8]} về NeedsReview.", ct);
        DraftsChanged?.Invoke(this, EventArgs.Empty);
        return updated;
    }

    public bool VerifyApprovalHash(ContentDraft draft)
    {
        try
        {
            var expected = DomainValidation.ComputeContentApprovalHash(
                draft.Channel,
                draft.ProductId,
                draft.AffiliateLinkId,
                draft.TitleIntro,
                draft.BodyText,
                draft.CallToAction,
                draft.Hashtags,
                draft.DisclosureText,
                draft.AppendedAffiliateUrl,
                draft.PromptVersion,
                draft.ModelId);
            return string.Equals(expected, draft.ContentDigestSha256, StringComparison.Ordinal);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public string BuildCopyableReviewedContent(ContentDraft draft, out bool affiliateLinkOmittedDueToBlock)
    {
        affiliateLinkOmittedDueToBlock = false;
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(draft.TitleIntro)) parts.Add(draft.TitleIntro.Trim());
        if (!string.IsNullOrWhiteSpace(draft.BodyText)) parts.Add(draft.BodyText.Trim());
        if (!string.IsNullOrWhiteSpace(draft.CallToAction)) parts.Add(draft.CallToAction.Trim());

        // T06 §7: NEVER export Blocked affiliate links as publish-ready promotional content.
        if (!string.IsNullOrWhiteSpace(draft.AppendedAffiliateUrl))
        {
            if (draft.AffiliateEligibilityStatus == EligibilityStatus.Confirmed)
                parts.Add(draft.AppendedAffiliateUrl.Trim());
            else
                affiliateLinkOmittedDueToBlock = true;
        }

        if (draft.Hashtags is { Count: > 0 })
        {
            var tagLine = string.Join(" ", draft.Hashtags.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()));
            if (!string.IsNullOrWhiteSpace(tagLine)) parts.Add(tagLine);
        }

        if (!string.IsNullOrWhiteSpace(draft.DisclosureText))
            parts.Add(draft.DisclosureText.Trim());

        return string.Join("\n\n", parts);
    }

    public async Task<IReadOnlyList<ContentDraftViewItem>> QueryDraftsAsync(
        string? search = null,
        SocialChannel? channel = null,
        ReviewStatus? status = null,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        var drafts = await repository.GetContentDraftsAsync(includeArchived, ct);
        var products = (await repository.GetProductsAsync(includeArchived: true, ct)).ToDictionary(p => p.Id);

        IEnumerable<ContentDraftViewItem> items = drafts.Select(d =>
        {
            var prod = products.GetValueOrDefault(d.ProductId);
            var charCount = DomainValidation.ComputePreviewCharacterCount(
                d.TitleIntro, d.BodyText, d.CallToAction, d.Hashtags, d.DisclosureText);
            return new ContentDraftViewItem(d, prod, charCount);
        });

        if (channel.HasValue)
            items = items.Where(x => x.Draft.Channel == channel.Value);

        if (status.HasValue)
            items = items.Where(x => x.Draft.ReviewStatus == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(x =>
                x.ProductTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Draft.TitleIntro?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Draft.BodyText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Draft.ModelId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Draft.ReviewStatus.ToString().Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        return items.ToArray();
    }

    private IReadOnlyList<ContentDraft> ParseAndValidateVariants(
        JsonElement rawJson,
        Product product,
        AffiliateLink? affiliateLink,
        EligibilityStatus eligibilityStatus,
        string? exactAffiliateUrl,
        ContentGenerationRequest request,
        BuiltContentPrompt built,
        string modelId,
        DateTimeOffset now)
    {
        if (rawJson.ValueKind != JsonValueKind.Object ||
            !rawJson.TryGetProperty("variants", out var variantsEl) ||
            variantsEl.ValueKind != JsonValueKind.Array ||
            variantsEl.GetArrayLength() == 0)
        {
            throw new AiError("Phản hồi JSON từ AI thiếu mảng 'variants' hợp lệ.");
        }

        var results = new List<ContentDraft>();
        int idx = 0;

        foreach (var item in variantsEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                throw new AiError("Biến thể JSON từ AI không đúng cấu trúc đối tượng.");

            idx++;
            var titleOrHook = ReadRequiredString(item, "titleOrHook", allowEmpty: true);
            var body = ReadRequiredString(item, "body", allowEmpty: false);
            var callToAction = ReadRequiredString(item, "callToAction", allowEmpty: true);
            var disclosure = ReadRequiredString(item, "affiliateDisclosure", allowEmpty: true);
            if (string.IsNullOrWhiteSpace(disclosure))
                disclosure = built.DefaultDisclosure;

            var hashtags = NormalizeHashtags(ReadStringArray(item, "hashtags"));
            var referencedFacts = ReadStringArray(item, "referencedProductFacts");
            var modelWarnings = ReadStringArray(item, "warnings");

            var safety = DomainValidation.ValidateGeneratedContent(
                request.TargetPlatform,
                titleOrHook,
                body,
                callToAction,
                hashtags,
                disclosure,
                product.CurrentPriceVnd,
                product.OriginalPriceVnd,
                product.MetadataStatus,
                eligibilityStatus,
                request.OperatorSuppliedPersonalExperience);

            if (safety.HasBlockingViolations)
            {
                throw new AiError(
                    $"Nội dung AI tạo ra ở biến thể #{idx} vi phạm quy tắc chống bịa đặt/an toàn và đã bị chặn: " +
                    string.Join(" ", safety.BlockingViolations));
            }

            var mergedWarnings = modelWarnings
                .Concat(safety.Warnings)
                .Where(w => !string.IsNullOrWhiteSpace(w))
                .Select(w => w.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var digest = DomainValidation.ComputeContentApprovalHash(
                request.TargetPlatform,
                product.Id,
                affiliateLink?.Id,
                titleOrHook,
                body,
                callToAction,
                hashtags,
                disclosure,
                exactAffiliateUrl,
                built.TemplateVersion,
                modelId);

            results.Add(new ContentDraft(
                Id: Guid.NewGuid().ToString("N"),
                ProductId: product.Id,
                Channel: request.TargetPlatform,
                TitleIntro: string.IsNullOrWhiteSpace(titleOrHook) ? null : titleOrHook.Trim(),
                BodyText: body.Trim(),
                DisclosureText: disclosure.Trim(),
                MediaKey: null,
                ContentDigestSha256: digest,
                ReviewStatus: ReviewStatus.NeedsReview,
                IsDryRun: true,
                ReviewedUtc: null,
                CreatedUtc: now,
                UpdatedUtc: now,
                AffiliateLinkId: affiliateLink?.Id,
                ProviderName: aiProvider.Name,
                ModelId: modelId,
                PromptVersion: built.TemplateVersion,
                ContentType: request.ContentType,
                Style: request.Style,
                Length: request.Length,
                CallToAction: string.IsNullOrWhiteSpace(callToAction) ? null : callToAction.Trim(),
                Hashtags: hashtags,
                ReferencedFacts: referencedFacts,
                ValidationWarnings: mergedWarnings,
                AppendedAffiliateUrl: exactAffiliateUrl,
                AffiliateEligibilityStatus: eligibilityStatus,
                VariantIndex: idx,
                IsArchived: false));
        }

        return results;
    }

    private static string ReadRequiredString(JsonElement obj, string prop, bool allowEmpty)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.String)
            throw new AiError($"Phản hồi JSON từ AI thiếu trường chuỗi '{prop}'.");
        var text = el.GetString()?.Trim() ?? "";
        if (!allowEmpty && text.Length == 0)
            throw new AiError($"Trường '{prop}' trong phản hồi AI không được để trống.");
        return text;
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Array)
            return [];
        return el.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.GetString()))
            .Select(x => x.GetString()!.Trim())
            .ToArray();
    }

    private static IReadOnlyList<string> NormalizeHashtags(IReadOnlyList<string>? raw)
    {
        if (raw == null || raw.Count == 0) return [];
        return raw
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Select(t => t.StartsWith('#') ? t : "#" + t.Replace(" ", ""))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string ComputeCacheKey(
        string providerName,
        string modelId,
        string promptVersion,
        string metadataFingerprint,
        ContentGenerationRequest request)
    {
        var payload = new
        {
            providerName,
            modelId,
            promptVersion,
            metadataFingerprint,
            platform = request.TargetPlatform.ToString(),
            contentType = request.ContentType.ToString(),
            style = request.Style.ToString(),
            length = request.Length.ToString(),
            variantCount = request.VariantCount,
            operatorInstructions = request.OperatorInstructions?.Trim() ?? ""
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
    }

    private async Task SyncUsageToSqliteAsync(string modelId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var state = aiStateStore.ReadState();
        var today = state.Today(now);
        await repository.UpsertAiUsageAsync(new AiUsageRecord(
            Id: $"{aiProvider.Name.ToLowerInvariant()}-{today.Date}",
            ProviderName: aiProvider.Name,
            ModelId: modelId,
            PacificDate: today.Date,
            HttpRequests: today.Requests,
            GenerationCalls: today.Generations,
            CacheHits: today.Hits,
            InputTokens: today.Input,
            OutputTokens: today.Output,
            ThoughtTokens: today.Thoughts,
            TotalTokens: today.Total,
            ReservedTokens: today.Reserved,
            IsExhausted: today.Exhausted,
            RetryAfterUtc: state.RetryAtUtc,
            UpdatedUtc: now), ct);
    }

    private Task LogAsync(string eventId, string message, CancellationToken ct) =>
        repository.InsertActivityLogAsync(new ActivityLogEntry(
            Guid.NewGuid().ToString("N"),
            eventId,
            null,
            "Information",
            "AIContentStudio",
            redactor.Redact(message),
            "OK",
            clock.GetUtcNow()), ct);
}
