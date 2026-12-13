using System.Text.Json;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Application.Services;

public static class AccountSettingKeys
{
    public const string GeminiDiscoveredModels = "ai.gemini.discovered_models";
    public const string GeminiFreeTierConfirmed = "ai.gemini.free_tier_confirmed";
    public const string MuasamManualEnabled = "muasam.manual_enabled";
    public const string MuasamNotes = "muasam.notes";
    public const string ThreadsAppId = "threads.app_id";
    public const string ThreadsRedirectUri = "threads.redirect_uri";
    public const string FacebookPageTasks = "facebook.page_tasks";
}

public sealed record AccountOverview(
    PlatformType Platform,
    string AccountId,
    string DisplayName,
    string? ExternalAccountId,
    ConnectionStatus Status,
    bool HasLocalCredential,
    string SelectedTarget,
    string CapabilitiesSummary,
    DateTimeOffset? LastVerifiedUtc,
    DateTimeOffset? TokenExpiresUtc,
    string? LastErrorMessage);

public sealed record GeminiConfigurationSnapshot(
    ConnectionStatus Status,
    bool HasApiKey,
    string SelectedModel,
    IReadOnlyList<string> AvailableModels,
    int DailyCallLimit,
    long DailyTokenLimit,
    bool FreeTierConfirmed,
    AiDailyUsage TodayUsage,
    DateTimeOffset? LastVerifiedUtc,
    string? LastErrorMessage);

public sealed record GeminiConnectionTestResult(
    bool Success,
    ConnectionStatus Status,
    IReadOnlyList<string> AvailableModels,
    string RecommendedModel,
    DateTimeOffset? VerifiedUtc,
    string Message);

public sealed record MuasamProSnapshot(
    string ProviderUrl,
    ConnectionStatus Status,
    bool ManualWorkflowEnabled,
    string PublicAffiliateEligibility,
    string AutomationAuthorization,
    string Notes);

public sealed record FacebookDiscoveryResult(
    IReadOnlyList<DiscoveredFacebookPage> Pages,
    IReadOnlyList<FacebookPermissionStatus> Permissions);

public sealed class AccountManagerService(
    IAppRepository repository,
    ICredentialStore credentialStore,
    IAiStateStore aiStateStore,
    IAIProvider aiProvider,
    IThreadsAccountAdapter threadsAdapter,
    IFacebookAccountAdapter facebookAdapter,
    ISensitiveDataRedactor redactor,
    TimeProvider clock)
{
    public const string DefaultPreferredGeminiModel = "gemini-3.5-flash-lite";
    public const string MuasamProUrl = "https://vyto.muasam.pro";

    private const string GeminiAccountId = "acc-gemini";
    private const string MuasamAccountId = "acc-muasam";
    private const string ThreadsAccountId = "acc-threads";
    private const string FacebookAccountId = "acc-facebook";

    private readonly Dictionary<PlatformType, string?> lastErrors = [];

    public event EventHandler? AccountsChanged;

    public async Task<IReadOnlyList<AccountOverview>> GetAllAccountsAsync(CancellationToken ct = default)
    {
        var accounts = (await repository.GetAccountsAsync(ct)).ToDictionary(a => a.Platform);
        var settings = await repository.GetAllSettingsAsync(ct);
        var now = clock.GetUtcNow();

        var geminiAcc = accounts.GetValueOrDefault(PlatformType.Gemini);
        var hasGeminiKey = credentialStore.HasSecret(IntegrationStatusService.GeminiApiKeyName);
        var geminiStatus = ResolveGeminiStatus(geminiAcc, hasGeminiKey);
        var selectedModel = settings.GetValueOrDefault(DefaultSettingKeys.PreferredGeminiModel) ?? DefaultPreferredGeminiModel;

        var muasamAcc = accounts.GetValueOrDefault(PlatformType.MuasamPro);
        var muasamEnabled = !string.Equals(settings.GetValueOrDefault(AccountSettingKeys.MuasamManualEnabled), "false", StringComparison.OrdinalIgnoreCase);

        var threadsAcc = accounts.GetValueOrDefault(PlatformType.Threads);
        var threadsGrant = credentialStore.ReadGrant(SocialChannel.Threads);
        var threadsStatus = ResolveSocialStatus(threadsAcc, threadsGrant, now);

        var fbAcc = accounts.GetValueOrDefault(PlatformType.Facebook);
        var fbGrant = credentialStore.ReadGrant(SocialChannel.Facebook);
        var fbStatus = ResolveSocialStatus(fbAcc, fbGrant, now);
        if (fbStatus == ConnectionStatus.Connected && (fbGrant?.VerifiedPageId == null || fbGrant.VerifiedPageId != fbAcc?.ExternalAccountId))
            fbStatus = ConnectionStatus.PermissionRequired;
        var fbTasks = settings.GetValueOrDefault(AccountSettingKeys.FacebookPageTasks);

        return
        [
            new AccountOverview(
                PlatformType.Gemini,
                GeminiAccountId,
                geminiAcc?.DisplayName ?? "Google Gemini (Free Tier)",
                geminiAcc?.ExternalAccountId,
                geminiStatus,
                hasGeminiKey,
                selectedModel,
                hasGeminiKey
                    ? $"Đã mã hóa DPAPI · Ưu tiên {selectedModel} · Free Tier cần xác nhận thủ công trên AI Studio"
                    : "Chưa lưu khóa API sản phẩm (không tự di chuyển khóa T00 cũ)",
                geminiAcc?.LastVerifiedUtc,
                null,
                lastErrors.GetValueOrDefault(PlatformType.Gemini)),

            new AccountOverview(
                PlatformType.MuasamPro,
                MuasamAccountId,
                muasamAcc?.DisplayName ?? "vyto.muasam.pro (Nhập tay)",
                null,
                ConnectionStatus.ManualOnly,
                false,
                muasamEnabled ? "Nhập tay (ManualAffiliate)" : "Tạm tắt nhập tay",
                "Quyền affiliate công khai: BLOCKED · Tự động hóa: REQUIRES PERMISSION · Chỉ dùng nhập tay",
                muasamAcc?.LastVerifiedUtc,
                null,
                lastErrors.GetValueOrDefault(PlatformType.MuasamPro)),

            new AccountOverview(
                PlatformType.Threads,
                ThreadsAccountId,
                threadsAcc?.DisplayName ?? "Threads (Chờ Meta App)",
                threadsAcc?.ExternalAccountId,
                threadsStatus,
                threadsGrant != null,
                threadsAcc?.ExternalAccountId != null ? $"@{threadsAcc.DisplayName} ({threadsAcc.ExternalAccountId})" : "Chưa kết nối tài khoản",
                ThreadsPermissionLabel,
                threadsAcc?.LastVerifiedUtc,
                threadsGrant?.ExpiresUtc ?? threadsAcc?.TokenExpiresUtc,
                lastErrors.GetValueOrDefault(PlatformType.Threads)),

            new AccountOverview(
                PlatformType.Facebook,
                FacebookAccountId,
                fbAcc?.DisplayName ?? "Facebook Page (Chưa chọn Trang)",
                fbAcc?.ExternalAccountId,
                fbStatus,
                fbGrant != null,
                fbAcc?.ExternalAccountId != null ? $"{fbAcc.DisplayName} ({fbAcc.ExternalAccountId})" : "Chưa chọn Page quản lý",
                string.IsNullOrWhiteSpace(fbTasks)
                    ? "Chỉ hỗ trợ Facebook Page được quản lý (CREATE_CONTENT) · Không hỗ trợ cá nhân/Group"
                    : $"Page quản lý · Quyền: {fbTasks} · Không hỗ trợ cá nhân/Group",
                fbAcc?.LastVerifiedUtc,
                fbGrant?.ExpiresUtc ?? fbAcc?.TokenExpiresUtc,
                lastErrors.GetValueOrDefault(PlatformType.Facebook))
        ];
    }

    public async Task<GeminiConfigurationSnapshot> GetGeminiSnapshotAsync(CancellationToken ct = default)
    {
        var accounts = (await repository.GetAccountsAsync(ct)).ToDictionary(a => a.Platform);
        var settings = await repository.GetAllSettingsAsync(ct);
        var hasKey = credentialStore.HasSecret(IntegrationStatusService.GeminiApiKeyName);
        var acc = accounts.GetValueOrDefault(PlatformType.Gemini);
        var status = ResolveGeminiStatus(acc, hasKey);

        var selectedModel = settings.GetValueOrDefault(DefaultSettingKeys.PreferredGeminiModel) ?? DefaultPreferredGeminiModel;
        var dailyCalls = int.TryParse(settings.GetValueOrDefault(DefaultSettingKeys.DailyCallLimit), out var c)
            ? c : AiLimits.DefaultInternalDailyCalls;
        var dailyTokens = long.TryParse(settings.GetValueOrDefault(DefaultSettingKeys.DailyTokenLimit), out var t)
            ? t : AiLimits.DefaultInternalDailyTokens;
        var freeConfirmed = string.Equals(settings.GetValueOrDefault(AccountSettingKeys.GeminiFreeTierConfirmed), "true", StringComparison.OrdinalIgnoreCase);

        IReadOnlyList<string> models = [];
        var rawModels = settings.GetValueOrDefault(AccountSettingKeys.GeminiDiscoveredModels);
        if (!string.IsNullOrWhiteSpace(rawModels))
        {
            try { models = JsonSerializer.Deserialize<string[]>(rawModels) ?? []; }
            catch (JsonException) { models = []; }
        }

        var aiState = aiStateStore.ReadState();
        var todayUsage = aiState.Today(clock.GetUtcNow());

        return new GeminiConfigurationSnapshot(
            status,
            hasKey,
            selectedModel,
            models,
            dailyCalls,
            dailyTokens,
            freeConfirmed,
            todayUsage,
            acc?.LastVerifiedUtc,
            lastErrors.GetValueOrDefault(PlatformType.Gemini));
    }

    public async Task SaveGeminiApiKeyAsync(string apiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Any(char.IsWhiteSpace) || apiKey.Any(char.IsControl))
            throw new InvalidDataException("API key không hợp lệ (không được trống hoặc chứa khoảng trắng).");

        var replaced = credentialStore.HasSecret(IntegrationStatusService.GeminiApiKeyName);
        credentialStore.WriteSecret(IntegrationStatusService.GeminiApiKeyName, apiKey.Trim());

        // Clear cached selection & response cache when replacing key; preserve daily usage counters.
        var aiState = aiStateStore.ReadState();
        aiState.Model = null;
        aiState.Cache = null;
        aiState.CacheEntries.Clear();
        aiState.RetryAtUtc = null;
        aiStateStore.SaveState(aiState);

        var now = clock.GetUtcNow();
        lastErrors[PlatformType.Gemini] = null;

        // Stored credential is Configured, NEVER Connected until live Test Connection succeeds.
        await SaveAccountStateAsync(
            GeminiAccountId,
            PlatformType.Gemini,
            null,
            "Google Gemini (Đã lưu khóa · Chưa kiểm tra kết nối)",
            ConnectionStatus.Configured,
            IntegrationStatusService.GeminiApiKeyName,
            null,
            null,
            now,
            ct);

        await LogAsync(
            replaced ? "GEMINI_KEY_REPLACED" : "GEMINI_KEY_SAVED",
            "Information",
            "Accounts",
            replaced
                ? "Đã thay thế khóa Gemini trong kho DPAPI CurrentUser (trạng thái chuyển Configured, cần kiểm tra kết nối)."
                : "Đã lưu khóa Gemini mới trong kho DPAPI CurrentUser (trạng thái chuyển Configured, cần kiểm tra kết nối).",
            "CONFIGURED",
            ct);

        RaiseChanged();
    }

    public async Task RemoveGeminiApiKeyAsync(CancellationToken ct = default)
    {
        credentialStore.RemoveSecret(IntegrationStatusService.GeminiApiKeyName);

        var aiState = aiStateStore.ReadState();
        aiState.Model = null;
        aiState.Cache = null;
        aiState.CacheEntries.Clear();
        aiState.RetryAtUtc = null;
        aiStateStore.SaveState(aiState);

        var now = clock.GetUtcNow();
        lastErrors[PlatformType.Gemini] = null;
        await repository.SetSettingAsync(AccountSettingKeys.GeminiDiscoveredModels, null, now, ct);

        await SaveAccountStateAsync(
            GeminiAccountId,
            PlatformType.Gemini,
            null,
            "Google Gemini (Free Tier)",
            ConnectionStatus.NotConfigured,
            IntegrationStatusService.GeminiApiKeyName,
            null,
            null,
            now,
            ct);

        await LogAsync(
            "GEMINI_KEY_REMOVED",
            "Warning",
            "Accounts",
            "Đã xóa khóa Gemini khỏi kho DPAPI cục bộ. Hãy thu hồi khóa cũ thủ công trên Google AI Studio nếu cần.",
            "NOT_CONFIGURED",
            ct);

        RaiseChanged();
    }

    public async Task<GeminiConnectionTestResult> TestGeminiConnectionAsync(CancellationToken ct = default)
    {
        if (!credentialStore.HasSecret(IntegrationStatusService.GeminiApiKeyName))
        {
            const string missingMsg = "Chưa có khóa Gemini cục bộ. Vui lòng nhập và lưu khóa trước khi kiểm tra kết nối.";
            lastErrors[PlatformType.Gemini] = missingMsg;
            return new GeminiConnectionTestResult(false, ConnectionStatus.NotConfigured, [], DefaultPreferredGeminiModel, null, missingMsg);
        }

        var now = clock.GetUtcNow();
        var previous = (await repository.GetAccountsAsync(ct)).FirstOrDefault(a => a.Platform == PlatformType.Gemini);
        await SaveAccountStateAsync(
            GeminiAccountId,
            PlatformType.Gemini,
            previous?.ExternalAccountId,
            "Google Gemini (Đang kiểm tra kết nối...)",
            ConnectionStatus.Connecting,
            IntegrationStatusService.GeminiApiKeyName,
            null,
            previous?.LastVerifiedUtc,
            now,
            ct);
        RaiseChanged();

        try
        {
            var models = await aiProvider.ListModelsAsync(ct);
            if (models.Count == 0)
                throw new AiError("Không tìm thấy model văn bản phù hợp trong tài khoản Gemini.");

            var currentPref = await repository.GetSettingAsync(DefaultSettingKeys.PreferredGeminiModel, ct)
                              ?? DefaultPreferredGeminiModel;
            var recommended = models.Contains(DefaultPreferredGeminiModel, StringComparer.Ordinal)
                ? DefaultPreferredGeminiModel
                : models.Contains(currentPref, StringComparer.Ordinal)
                    ? currentPref
                    : models[0];

            var verifiedAt = clock.GetUtcNow();
            await repository.SetSettingAsync(AccountSettingKeys.GeminiDiscoveredModels, JsonSerializer.Serialize(models), verifiedAt, ct);
            await repository.SetSettingAsync(DefaultSettingKeys.PreferredGeminiModel, recommended, verifiedAt, ct);

            lastErrors[PlatformType.Gemini] = null;
            await SaveAccountStateAsync(
                GeminiAccountId,
                PlatformType.Gemini,
                recommended,
                $"Google Gemini ({recommended})",
                ConnectionStatus.Connected,
                IntegrationStatusService.GeminiApiKeyName,
                null,
                verifiedAt,
                verifiedAt,
                ct);

            await LogAsync(
                "GEMINI_TEST_OK",
                "Information",
                "Accounts",
                $"Kiểm tra kết nối Gemini thành công: tìm thấy {models.Count} model văn bản, đề xuất {recommended}. Lưu ý: kết nối API chưa tự chứng minh gói Free Tier.",
                "CONNECTED",
                ct);

            RaiseChanged();
            return new GeminiConnectionTestResult(
                true,
                ConnectionStatus.Connected,
                models,
                recommended,
                verifiedAt,
                $"Kết nối thành công ({models.Count} model khả dụng). Lưu ý: vui lòng kiểm tra đúng dự án Free Tier trên Google AI Studio.");
        }
        catch (OperationCanceledException)
        {
            var restoredStatus = previous?.ConnectionStatus is ConnectionStatus.Connected
                ? ConnectionStatus.Connected
                : ConnectionStatus.Configured;
            await SaveAccountStateAsync(
                GeminiAccountId,
                PlatformType.Gemini,
                previous?.ExternalAccountId,
                previous?.DisplayName ?? "Google Gemini (Đã lưu khóa)",
                restoredStatus,
                IntegrationStatusService.GeminiApiKeyName,
                null,
                previous?.LastVerifiedUtc,
                clock.GetUtcNow(),
                CancellationToken.None);
            RaiseChanged();
            throw;
        }
        catch (Exception ex)
        {
            var safeError = redactor.Redact(ex.Message);
            var isKeyInvalid = safeError.Contains("từ chối API key", StringComparison.OrdinalIgnoreCase) ||
                               safeError.Contains("rejected the API key", StringComparison.OrdinalIgnoreCase);
            var nextStatus = isKeyInvalid ? ConnectionStatus.Expired : ConnectionStatus.Error;
            lastErrors[PlatformType.Gemini] = safeError;

            await SaveAccountStateAsync(
                GeminiAccountId,
                PlatformType.Gemini,
                previous?.ExternalAccountId,
                isKeyInvalid ? "Google Gemini (Khóa bị từ chối / hết hạn)" : "Google Gemini (Lỗi kết nối)",
                nextStatus,
                IntegrationStatusService.GeminiApiKeyName,
                null,
                previous?.LastVerifiedUtc,
                clock.GetUtcNow(),
                CancellationToken.None);

            await LogAsync(
                "GEMINI_TEST_FAILED",
                "Warning",
                "Accounts",
                $"Kiểm tra kết nối Gemini thất bại ({nextStatus}): {safeError}",
                nextStatus.ToString().ToUpperInvariant(),
                CancellationToken.None);

            RaiseChanged();
            return new GeminiConnectionTestResult(false, nextStatus, [], DefaultPreferredGeminiModel, previous?.LastVerifiedUtc, safeError);
        }
    }

    public async Task SaveGeminiSettingsAsync(
        string selectedModel,
        int dailyCallLimit,
        long dailyTokenLimit,
        bool freeTierConfirmed,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(selectedModel))
            throw new InvalidDataException("Vui lòng chọn model hợp lệ.");
        if (dailyCallLimit is <= 0 or > 500)
            throw new InvalidDataException("Giới hạn lượt tạo/ngày phải nằm trong khoảng 1 đến 500.");
        if (dailyTokenLimit is <= 0 or > 250_000)
            throw new InvalidDataException("Giới hạn token/ngày phải nằm trong khoảng 1 đến 250.000.");

        var now = clock.GetUtcNow();
        await repository.SetSettingAsync(DefaultSettingKeys.PreferredGeminiModel, selectedModel.Trim(), now, ct);
        await repository.SetSettingAsync(DefaultSettingKeys.DailyCallLimit, dailyCallLimit.ToString(), now, ct);
        await repository.SetSettingAsync(DefaultSettingKeys.DailyTokenLimit, dailyTokenLimit.ToString(), now, ct);
        await repository.SetSettingAsync(DefaultSettingKeys.PaidBillingEnabled, "false", now, ct);
        await repository.SetSettingAsync(AccountSettingKeys.GeminiFreeTierConfirmed, freeTierConfirmed ? "true" : "false", now, ct);

        var aiState = aiStateStore.ReadState();
        var today = aiState.Today(now).Date;
        if (freeTierConfirmed && credentialStore.HasSecret(IntegrationStatusService.GeminiApiKeyName))
        {
            aiState.Model = new AiModelSelection(
                selectedModel.Trim(),
                new AiLimits(15, 250_000, 500, dailyCallLimit, dailyTokenLimit),
                today);
            aiStateStore.SaveState(aiState);
        }

        await LogAsync(
            "GEMINI_SETTINGS_SAVED",
            "Information",
            "Accounts",
            $"Đã lưu cấu hình Gemini: model={selectedModel.Trim()}, trần={dailyCallLimit} lượt / {dailyTokenLimit:N0} token/ngày, xác nhận Free Tier={freeTierConfirmed}, billing=false.",
            "OK",
            ct);

        RaiseChanged();
    }

    public async Task<MuasamProSnapshot> GetMuasamProSnapshotAsync(CancellationToken ct = default)
    {
        var settings = await repository.GetAllSettingsAsync(ct);
        var manualEnabled = !string.Equals(settings.GetValueOrDefault(AccountSettingKeys.MuasamManualEnabled), "false", StringComparison.OrdinalIgnoreCase);
        var notes = settings.GetValueOrDefault(AccountSettingKeys.MuasamNotes) ?? "";
        return new MuasamProSnapshot(
            MuasamProUrl,
            ConnectionStatus.ManualOnly,
            manualEnabled,
            "BLOCKED — Chưa xác nhận quyền quảng bá công khai và hoa hồng đơn bên thứ ba",
            "REQUIRES PERMISSION — Chưa có API chính thức hay văn bản cho phép tự động hóa",
            notes);
    }

    public async Task SaveMuasamProConfigurationAsync(bool manualWorkflowEnabled, string? notes, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var cleanNotes = string.IsNullOrWhiteSpace(notes) ? "" : notes.Trim();
        await repository.SetSettingAsync(AccountSettingKeys.MuasamManualEnabled, manualWorkflowEnabled ? "true" : "false", now, ct);
        await repository.SetSettingAsync(AccountSettingKeys.MuasamNotes, cleanNotes, now, ct);

        // Strictly ManualOnly — never falsely mark manual configuration as Connected API!
        await SaveAccountStateAsync(
            MuasamAccountId,
            PlatformType.MuasamPro,
            null,
            manualWorkflowEnabled ? "vyto.muasam.pro (Nhập tay đã bật)" : "vyto.muasam.pro (Nhập tay tạm tắt)",
            ConnectionStatus.ManualOnly,
            null,
            null,
            null,
            now,
            ct);

        await LogAsync(
            "MUASAM_SETTINGS_SAVED",
            "Information",
            "Accounts",
            $"Đã cập nhật cấu hình nhập tay Muasam.pro (ManualOnly={manualWorkflowEnabled}). Không dùng tự động hóa trái phép.",
            "MANUAL_ONLY",
            ct);

        RaiseChanged();
    }

    public async Task<(string AppId, string RedirectUri)> GetThreadsAppConfigAsync(CancellationToken ct = default)
    {
        var appId = await repository.GetSettingAsync(AccountSettingKeys.ThreadsAppId, ct) ?? "";
        var redirect = await repository.GetSettingAsync(AccountSettingKeys.ThreadsRedirectUri, ct) ?? "";
        return (appId, redirect);
    }

    public async Task<ThreadsAuthorizationSession> BeginThreadsOAuthAsync(string appId, string redirectUri, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(redirectUri?.Trim(), UriKind.Absolute, out var uri))
            throw new MetaException(MetaIssue.BadCallback);

        var session = threadsAdapter.CreateAuthorizationSession(appId.Trim(), uri, usePkce: false);
        var now = clock.GetUtcNow();
        await repository.SetSettingAsync(AccountSettingKeys.ThreadsAppId, session.AppId, now, ct);
        await repository.SetSettingAsync(AccountSettingKeys.ThreadsRedirectUri, session.RedirectUri.AbsoluteUri, now, ct);

        await LogAsync(
            "THREADS_OAUTH_STARTED",
            "Information",
            "Accounts",
            "Đã tạo phiên OAuth Threads (state 256-bit, một lần). Đợi người vận hành đăng nhập thủ công trên trình duyệt.",
            "CONNECTING",
            ct);

        return session;
    }

    public void CancelThreadsOAuth(ThreadsAuthorizationSession session) => threadsAdapter.CancelAuthorization(session);

    public async Task<SocialTarget> CompleteThreadsOAuthAsync(
        ThreadsAuthorizationSession session,
        string callbackUrl,
        string appSecret,
        CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        ThreadsQuota = null;
        await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, null, "Threads (Đang xác thực OAuth...)",
            ConnectionStatus.Connecting, "oauth:threads", null, null, now, ct);
        RaiseChanged();

        try
        {
            var target = await threadsAdapter.CompleteAuthorizationAsync(session, callbackUrl.Trim(), appSecret.Trim(), ct);
            var grant = credentialStore.ReadGrant(SocialChannel.Threads);
            var verifiedAt = clock.GetUtcNow();
            lastErrors[PlatformType.Threads] = null;

            await SaveAccountStateAsync(
                ThreadsAccountId,
                PlatformType.Threads,
                target.Id,
                target.Name,
                ConnectionStatus.Connected,
                "oauth:threads",
                grant?.ExpiresUtc,
                verifiedAt,
                verifiedAt,
                ct);

            await LogAsync(
                "THREADS_CONNECTED",
                "Information",
                "Accounts",
                "Đã xác thực danh tính Threads và lưu phiên DPAPI. Quyền đăng kiểm tra riêng.",
                "CONNECTED",
                ct);

            RaiseChanged();
            return target;
        }
        catch (Exception ex)
        {
            var status = MapMetaFailure(ex);
            var safe = ThreadsFailure(ex);
            lastErrors[PlatformType.Threads] = safe;
            await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, null, "Threads (Chưa xác thực)",
                status, "oauth:threads", null, null, clock.GetUtcNow(), CancellationToken.None);
            await LogAsync("THREADS_OAUTH_FAILED", "Warning", "Accounts", $"Xác thực Threads thất bại ({status}): {safe}", status.ToString(), CancellationToken.None);
            RaiseChanged();
            if (ex is OperationCanceledException or MetaException) throw;
            throw new MetaException(MetaIssue.ApiFailure);
        }
    }

    public ThreadsQuota? ThreadsQuota { get; private set; }
    public string ThreadsPermissionLabel => ThreadsQuota?.Label ?? "Chưa xác minh quyền threads_content_publish";
    public static string ThreadsFailure(Exception ex) => ex switch
    {
        LocalOAuthException local => local.Message,
        MetaException { Issue: MetaIssue.BadCallback } => "Callback không đúng, hết hạn hoặc đã dùng. Tạo phiên mới.",
        MetaException { Issue: MetaIssue.NotConnected or MetaIssue.Expired } => "Thiếu phiên hoặc phiên hết hạn. Kết nối lại D02.",
        MetaException { Issue: MetaIssue.Denied } => "Meta từ chối quyền hoặc sai tài khoản. Kiểm tra tester và threads_content_publish.",
        MetaException { Issue: MetaIssue.RateLimited } => "Đạt hạn mức Threads. Chờ Meta cho phép rồi kiểm tra lại.",
        MetaException { Issue: MetaIssue.InvalidContent } => "Meta từ chối dữ liệu hoặc báo bài trùng.",
        MetaException { Issue: MetaIssue.NotReady } => "Chưa đủ điều kiện. Phiên ngắn cần đăng nhập lại, phiên dài phải còn hạn và đủ 24 giờ.",
        OperationCanceledException => "Đã hủy hoặc hết thời gian chờ.",
        _ => "Không thể xác minh với Threads. Kiểm tra mạng và cấu hình D02."
    };

    public async Task<(IThreadsSession Session, ThreadsQuota Quota)> CheckPublishingAsync(string expectedId, CancellationToken ct)
    {
        ThreadsQuota = null;
        if (threadsAdapter is not IThreadsGateway gateway) throw new MetaException(MetaIssue.NotConnected);
        var account = (await GetAllAccountsAsync(ct)).Single(a => a.Platform == PlatformType.Threads);
        if (account.Status != ConnectionStatus.Connected || account.ExternalAccountId != expectedId)
            throw new MetaException(MetaIssue.NotConnected);
        try
        {
            var session = await gateway.OpenAsync(expectedId, ct);
            var quota = await session.CheckQuotaAsync(ct);
            ThreadsQuota = quota;
            return (session, quota);
        }
        catch (MetaException ex) when (ex.Issue == MetaIssue.Expired)
        {
            await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, expectedId, account.DisplayName,
                ConnectionStatus.Expired, "oauth:threads", account.TokenExpiresUtc, account.LastVerifiedUtc,
                clock.GetUtcNow(), CancellationToken.None);
            throw;
        }
        finally { RaiseChanged(); }
    }

    internal async Task InvalidateThreadsPermissionAsync(string accountId, bool expired)
    {
        ThreadsQuota = null;
        var account = (await GetAllAccountsAsync()).Single(a => a.Platform == PlatformType.Threads);
        if (expired && account.ExternalAccountId == accountId && account.Status == ConnectionStatus.Connected)
            await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, accountId, account.DisplayName,
                ConnectionStatus.Expired, "oauth:threads", account.TokenExpiresUtc, account.LastVerifiedUtc,
                clock.GetUtcNow(), CancellationToken.None);
        RaiseChanged();
    }

    public async Task RefreshThreadsAsync(string? longLivedToken, CancellationToken ct)
    {
        var account = (await GetAllAccountsAsync(ct)).Single(a => a.Platform == PlatformType.Threads);
        if (threadsAdapter is not IThreadsGateway gateway || account.ExternalAccountId == null)
            throw new MetaException(MetaIssue.NotConnected);
        await gateway.RefreshAsync(account.ExternalAccountId, longLivedToken, ct);
        var current = await VerifyThreadsConnectionAsync(ct);
        if (current.Status != ConnectionStatus.Connected) throw new MetaException(MetaIssue.NotConnected);
    }

    public async Task<AccountOverview> VerifyThreadsConnectionAsync(CancellationToken ct = default)
    {
        ThreadsQuota = null;
        var grant = credentialStore.ReadGrant(SocialChannel.Threads);
        if (grant == null)
        {
            lastErrors[PlatformType.Threads] = "Chưa có token Threads. Cần thiết lập Meta App và hoàn tất OAuth.";
            await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, null, "Threads (Chờ Meta App)",
                ConnectionStatus.PermissionRequired, "oauth:threads", null, null, clock.GetUtcNow(), ct);
            RaiseChanged();
            return (await GetAllAccountsAsync(ct)).First(a => a.Platform == PlatformType.Threads);
        }

        try
        {
            var target = await threadsAdapter.AccountAsync(ct);
            var now = clock.GetUtcNow();
            lastErrors[PlatformType.Threads] = null;
            await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, target.Id, target.Name,
                ConnectionStatus.Connected, "oauth:threads", grant.ExpiresUtc, now, now, ct);
            await LogAsync("THREADS_VERIFY_OK", "Information", "Accounts", "Xác minh kết nối Threads thành công.", "CONNECTED", ct);
        }
        catch (Exception ex)
        {
            var status = MapMetaFailure(ex);
            var safe = ThreadsFailure(ex);
            lastErrors[PlatformType.Threads] = safe;
            await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, null, "Threads (Cần kiểm tra lại)",
                status, "oauth:threads", grant.ExpiresUtc, null, clock.GetUtcNow(), CancellationToken.None);
            await LogAsync("THREADS_VERIFY_FAILED", "Warning", "Accounts", $"Kiểm tra kết nối Threads thất bại ({status}): {safe}", status.ToString(), CancellationToken.None);
        }

        RaiseChanged();
        return (await GetAllAccountsAsync(ct)).First(a => a.Platform == PlatformType.Threads);
    }

    public async Task<RevocationResult> DisconnectThreadsAsync(CancellationToken ct = default)
    {
        ThreadsQuota = null;
        var result = await threadsAdapter.DisconnectAsync(ct);
        lastErrors[PlatformType.Threads] = null;
        await SaveAccountStateAsync(ThreadsAccountId, PlatformType.Threads, null, "Threads (Chờ Meta App)",
            ConnectionStatus.PermissionRequired, "oauth:threads", null, null, clock.GetUtcNow(), ct);
        await LogAsync("THREADS_DISCONNECTED", "Information", "Accounts", result.Message, "DISCONNECTED", ct);
        RaiseChanged();
        return result;
    }

    public Task<string?> FacebookAppIdAsync(CancellationToken ct) => repository.GetSettingAsync("facebook.app_id", ct);

    public async Task<FacebookLoginResult> FacebookLoginAsync(string id, string config, string secret,
        ILocalOAuthCallbackService callbacks, Action<string> open, CancellationToken ct)
    {
        var session = await facebookAdapter.LoginAsync(id, config, secret, callbacks, open, ct);
        await repository.SetSettingAsync("facebook.app_id", id, clock.GetUtcNow(), ct);
        await LogAsync("FACEBOOK_OAUTH_OK", "Information", "Accounts", "Đã xác minh người dùng Facebook.", "OK", ct);
        return session;
    }

    public Task<byte[]?> FacebookPictureAsync(CancellationToken ct) => facebookAdapter.PictureAsync(ct);

    public async Task<FacebookDiscoveryResult> DiscoverFacebookPagesAsync(string userToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userToken))
            throw new MetaException(MetaIssue.NotConnected);

        // User Token is strictly transient in memory — never written to DPAPI or SQLite.
        var pages = await facebookAdapter.DiscoverPagesAsync(userToken.Trim(), ct);
        var permissions = await facebookAdapter.InspectPermissionsAsync(userToken.Trim(), ct);

        await LogAsync(
            "FACEBOOK_DISCOVERY_OK",
            "Information",
            "Accounts",
            $"Khám phá được {pages.Count} Facebook Page quản lý và {permissions.Count} mục quyền. Không lưu User Token.",
            "OK",
            ct);

        return new FacebookDiscoveryResult(pages, permissions);
    }

    public async Task<SocialTarget> ConnectFacebookPageAsync(DiscoveredFacebookPage page, int expiresMinutes, CancellationToken ct = default, DateTimeOffset? until = null)
    {
        var clampedMinutes = Math.Clamp(expiresMinutes, 1, 60);
        var expiresUtc = until ?? clock.GetUtcNow().AddMinutes(clampedMinutes);

        try
        {
            var target = await facebookAdapter.ConnectPageAsync(page, expiresUtc, ct);
            expiresUtc = credentialStore.ReadGrant(SocialChannel.Facebook)?.ExpiresUtc ?? expiresUtc;
            var verifiedAt = clock.GetUtcNow();
            lastErrors[PlatformType.Facebook] = null;

            await repository.SetSettingAsync(AccountSettingKeys.FacebookPageTasks, string.Join(", ", page.Tasks), verifiedAt, ct);
            await SaveAccountStateAsync(
                FacebookAccountId,
                PlatformType.Facebook,
                target.Id,
                target.Name,
                ConnectionStatus.Connected,
                "oauth:facebook",
                expiresUtc,
                verifiedAt,
                verifiedAt,
                ct);

            await LogAsync(
                "FACEBOOK_PAGE_CONNECTED",
                "Information",
                "Accounts",
                "Đã xác minh Trang và lưu phiên Facebook bằng DPAPI.",
                "CONNECTED",
                ct);

            RaiseChanged();
            return target;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var status = MapMetaFailure(ex);
            var safe = FacebookPolicy.Error(ex);
            lastErrors[PlatformType.Facebook] = safe;
            await SaveAccountStateAsync(FacebookAccountId, PlatformType.Facebook, null, "Facebook Page (Chưa xác thực)",
                status, "oauth:facebook", null, null, clock.GetUtcNow(), CancellationToken.None);
            await LogAsync("FACEBOOK_CONNECT_FAILED", "Warning", "Accounts", $"Kết nối Facebook Page thất bại ({status}): {safe}", status.ToString(), CancellationToken.None);
            RaiseChanged();
            throw;
        }
    }

    public async Task<AccountOverview> VerifyFacebookConnectionAsync(CancellationToken ct = default)
    {
        var grant = credentialStore.ReadGrant(SocialChannel.Facebook);
        if (grant == null)
        {
            lastErrors[PlatformType.Facebook] = "Chưa có Page Access Token. Cần Meta App và khám phá Page quản lý.";
            await SaveAccountStateAsync(FacebookAccountId, PlatformType.Facebook, null, "Facebook Page (Chưa chọn Trang)",
                ConnectionStatus.PermissionRequired, "oauth:facebook", null, null, clock.GetUtcNow(), ct);
            RaiseChanged();
            return (await GetAllAccountsAsync(ct)).First(a => a.Platform == PlatformType.Facebook);
        }

        try
        {
            var target = await facebookAdapter.AccountAsync(ct);
            if (grant.VerifiedPageId != target.Id) throw new MetaException(MetaIssue.Denied);
            var now = clock.GetUtcNow();
            lastErrors[PlatformType.Facebook] = null;
            await SaveAccountStateAsync(FacebookAccountId, PlatformType.Facebook, target.Id, target.Name,
                ConnectionStatus.Connected, "oauth:facebook", grant.ExpiresUtc, now, now, ct);
            await LogAsync("FACEBOOK_VERIFY_OK", "Information", "Accounts", "Đã xác minh Facebook Page.", "CONNECTED", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var status = MapMetaFailure(ex);
            var safe = FacebookPolicy.Error(ex);
            lastErrors[PlatformType.Facebook] = safe;
            await SaveAccountStateAsync(FacebookAccountId, PlatformType.Facebook, null, "Facebook Page (Cần kiểm tra lại)",
                status, "oauth:facebook", grant.ExpiresUtc, null, clock.GetUtcNow(), CancellationToken.None);
            await LogAsync("FACEBOOK_VERIFY_FAILED", "Warning", "Accounts", $"Kiểm tra Facebook Page thất bại ({status}): {safe}", status.ToString(), CancellationToken.None);
        }

        RaiseChanged();
        return (await GetAllAccountsAsync(ct)).First(a => a.Platform == PlatformType.Facebook);
    }

    public async Task<RevocationResult> DisconnectFacebookAsync(CancellationToken ct = default)
    {
        var result = await facebookAdapter.DisconnectAsync(ct);
        var now = clock.GetUtcNow();
        lastErrors[PlatformType.Facebook] = null;
        await repository.SetSettingAsync(AccountSettingKeys.FacebookPageTasks, null, now, ct);
        await SaveAccountStateAsync(FacebookAccountId, PlatformType.Facebook, null, "Facebook Page (Chưa chọn Trang)",
            ConnectionStatus.PermissionRequired, "oauth:facebook", null, null, now, ct);
        await LogAsync("FACEBOOK_DISCONNECTED", "Information", "Accounts", result.Message, "DISCONNECTED", ct);
        RaiseChanged();
        return result;
    }

    private static ConnectionStatus ResolveGeminiStatus(Account? account, bool hasKey)
    {
        if (!hasKey) return ConnectionStatus.NotConfigured;
        return account?.ConnectionStatus switch
        {
            ConnectionStatus.Connected => ConnectionStatus.Connected,
            ConnectionStatus.Connecting => ConnectionStatus.Connecting,
            ConnectionStatus.Expired => ConnectionStatus.Expired,
            ConnectionStatus.Error => ConnectionStatus.Error,
            ConnectionStatus.Blocked => ConnectionStatus.Blocked,
            _ => ConnectionStatus.Configured
        };
    }

    private static ConnectionStatus ResolveSocialStatus(Account? account, SocialGrant? grant, DateTimeOffset nowUtc)
    {
        if (grant == null)
        {
            return account?.ConnectionStatus is ConnectionStatus.Blocked or ConnectionStatus.Error or ConnectionStatus.NotConfigured
                ? account.ConnectionStatus
                : ConnectionStatus.PermissionRequired;
        }

        if (grant.ExpiresUtc <= nowUtc)
            return ConnectionStatus.Expired;

        return account?.ConnectionStatus switch
        {
            ConnectionStatus.Connected => ConnectionStatus.Connected,
            ConnectionStatus.Connecting => ConnectionStatus.Connecting,
            ConnectionStatus.Expired => ConnectionStatus.Expired,
            ConnectionStatus.PermissionRequired => ConnectionStatus.PermissionRequired,
            ConnectionStatus.Blocked => ConnectionStatus.Blocked,
            ConnectionStatus.Error => ConnectionStatus.Error,
            _ => ConnectionStatus.Configured
        };
    }

    private static ConnectionStatus MapMetaFailure(Exception ex) => ex switch
    {
        MetaException { Issue: MetaIssue.Expired } => ConnectionStatus.Expired,
        MetaException { Issue: MetaIssue.Denied or MetaIssue.NotConnected or MetaIssue.NoPage } => ConnectionStatus.PermissionRequired,
        MetaException { Issue: MetaIssue.RateLimited } => ConnectionStatus.Blocked,
        _ => ConnectionStatus.Error
    };

    private async Task SaveAccountStateAsync(
        string id,
        PlatformType platform,
        string? externalId,
        string displayName,
        ConnectionStatus status,
        string? credentialKey,
        DateTimeOffset? expiresUtc,
        DateTimeOffset? lastVerifiedUtc,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var existing = (await repository.GetAccountsAsync(ct)).FirstOrDefault(a => a.Id == id);
        await repository.UpsertAccountAsync(new Account(
            id,
            platform,
            externalId,
            displayName,
            status,
            credentialKey,
            expiresUtc,
            lastVerifiedUtc,
            existing?.CreatedUtc ?? now,
            now), ct);
    }

    private Task LogAsync(string eventId, string level, string category, string message, string status, CancellationToken ct) =>
        repository.InsertActivityLogAsync(new ActivityLogEntry(
            Guid.NewGuid().ToString("N"),
            eventId,
            null,
            level,
            category,
            redactor.Redact(message),
            status,
            clock.GetUtcNow()), ct);

    private void RaiseChanged() => AccountsChanged?.Invoke(this, EventArgs.Empty);
}
