using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Application.Services;

public static class DefaultSettingKeys
{
    public const string DefaultAiProvider = "ai.default_provider";
    public const string PreferredGeminiModel = "ai.gemini.preferred_model";
    public const string DailyCallLimit = "ai.limits.daily_calls";
    public const string DailyTokenLimit = "ai.limits.daily_tokens";
    public const string PaidBillingEnabled = "ai.billing.enabled";
    public const string UiLanguage = "ui.language";
    public const string UiTheme = "ui.theme";
    public const string AppVersion = "app.version";
    public const string LastStartupUtc = "app.last_startup_utc";
    public const string StartupCount = "app.startup_count";
    public const string LastSmokeCheckUtc = "app.last_smoke_check_utc";
}

public sealed record BootstrapSnapshot(
    string AppVersion,
    string PreferredModel,
    int DailyCallLimit,
    long DailyTokenLimit,
    int StartupCount,
    DateTimeOffset LastStartupUtc,
    string? LastSmokeCheckUtc,
    DatabaseSummary Summary,
    IReadOnlyList<string> AppliedMigrations);

public sealed class AppBootstrapService(
    IDatabaseInitializer databaseInitializer,
    IAppRepository repository,
    TimeProvider clock)
{
    public const string CurrentAppVersion = "0.9.1-t09.1";

    public async Task<BootstrapSnapshot> InitializeAsync(CancellationToken ct = default)
    {
        await databaseInitializer.InitializeAsync(ct);
        var now = clock.GetUtcNow();

        await EnsureDefaultSettingAsync(DefaultSettingKeys.DefaultAiProvider, "Gemini", now, ct);
        await EnsureDefaultSettingAsync(DefaultSettingKeys.PreferredGeminiModel, "gemini-3.5-flash-lite", now, ct);
        await EnsureDefaultSettingAsync(DefaultSettingKeys.DailyCallLimit, AiLimits.DefaultInternalDailyCalls.ToString(), now, ct);
        await EnsureDefaultSettingAsync(DefaultSettingKeys.DailyTokenLimit, AiLimits.DefaultInternalDailyTokens.ToString(), now, ct);
        await EnsureDefaultSettingAsync(DefaultSettingKeys.PaidBillingEnabled, "false", now, ct);
        await EnsureDefaultSettingAsync(DefaultSettingKeys.UiLanguage, "vi-VN", now, ct);
        await EnsureDefaultSettingAsync(DefaultSettingKeys.UiTheme, "Dark", now, ct);

        var countText = await repository.GetSettingAsync(DefaultSettingKeys.StartupCount, ct);
        var nextCount = int.TryParse(countText, out var parsed) ? parsed + 1 : 1;

        await repository.SetSettingAsync(DefaultSettingKeys.AppVersion, CurrentAppVersion, now, ct);
        await repository.SetSettingAsync(DefaultSettingKeys.StartupCount, nextCount.ToString(), now, ct);
        await repository.SetSettingAsync(DefaultSettingKeys.LastStartupUtc, now.ToString("O"), now, ct);

        await EnsureBaselineAccountPlaceholdersAsync(now, ct);

        await repository.InsertActivityLogAsync(new ActivityLogEntry(
            Id: Guid.NewGuid().ToString("N"),
            EventId: "APP_STARTUP",
            CorrelationId: null,
            Level: "Information",
            Category: "Bootstrap",
            Message: $"Khởi tạo ứng dụng thành công (lần #{nextCount}, phiên bản {CurrentAppVersion}). Không gọi API ngoài khi khởi động.",
            Status: "OK",
            CreatedUtc: now), ct);

        return await ReadSnapshotAsync(ct);
    }

    public async Task<BootstrapSnapshot> RecordSmokeCheckAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        await repository.SetSettingAsync(DefaultSettingKeys.LastSmokeCheckUtc, now.ToString("O"), now, ct);
        await repository.InsertActivityLogAsync(new ActivityLogEntry(
            Id: Guid.NewGuid().ToString("N"),
            EventId: "SMOKE_CHECK",
            CorrelationId: null,
            Level: "Information",
            Category: "SmokeTest",
            Message: "Đã ghi dấu kiểm tra lưu trữ cục bộ SQLite (không phát sinh yêu cầu mạng).",
            Status: "VERIFIED_LOCAL",
            CreatedUtc: now), ct);

        return await ReadSnapshotAsync(ct);
    }

    public async Task<BootstrapSnapshot> ReadSnapshotAsync(CancellationToken ct = default)
    {
        var settings = await repository.GetAllSettingsAsync(ct);
        var summary = await repository.GetSummaryAsync(ct);
        var migrations = await databaseInitializer.GetAppliedMigrationsAsync(ct);

        var model = settings.GetValueOrDefault(DefaultSettingKeys.PreferredGeminiModel) ?? "gemini-3.5-flash-lite";
        var dailyCalls = int.TryParse(settings.GetValueOrDefault(DefaultSettingKeys.DailyCallLimit), out var c)
            ? c : AiLimits.DefaultInternalDailyCalls;
        var dailyTokens = long.TryParse(settings.GetValueOrDefault(DefaultSettingKeys.DailyTokenLimit), out var t)
            ? t : AiLimits.DefaultInternalDailyTokens;
        var startupCount = int.TryParse(settings.GetValueOrDefault(DefaultSettingKeys.StartupCount), out var s) ? s : 0;
        var lastStartup = DateTimeOffset.TryParse(settings.GetValueOrDefault(DefaultSettingKeys.LastStartupUtc), out var dt)
            ? dt : clock.GetUtcNow();
        var lastSmoke = settings.GetValueOrDefault(DefaultSettingKeys.LastSmokeCheckUtc);

        return new BootstrapSnapshot(
            CurrentAppVersion,
            model,
            dailyCalls,
            dailyTokens,
            startupCount,
            lastStartup,
            lastSmoke,
            summary,
            migrations);
    }

    private async Task EnsureDefaultSettingAsync(string key, string value, DateTimeOffset now, CancellationToken ct)
    {
        var existing = await repository.GetSettingAsync(key, ct);
        if (existing is null)
            await repository.SetSettingAsync(key, value, now, ct);
    }

    private async Task EnsureBaselineAccountPlaceholdersAsync(DateTimeOffset now, CancellationToken ct)
    {
        var existing = await repository.GetAccountsAsync(ct);
        if (existing.Count > 0) return;

        var defaults = new[]
        {
            new Account("acc-gemini", PlatformType.Gemini, null, "Google Gemini (Free Tier)", ConnectionStatus.NotConfigured, IntegrationStatusService.GeminiApiKeyName, null, null, now, now),
            new Account("acc-muasam", PlatformType.MuasamPro, null, "vyto.muasam.pro (Nhập tay)", ConnectionStatus.ManualOnly, null, null, null, now, now),
            new Account("acc-threads", PlatformType.Threads, null, "Threads (Chờ Meta App)", ConnectionStatus.PermissionRequired, "oauth:threads", null, null, now, now),
            new Account("acc-facebook", PlatformType.Facebook, null, "Facebook Page (Chờ Meta App)", ConnectionStatus.PermissionRequired, "oauth:facebook", null, null, now, now)
        };

        foreach (var account in defaults)
            await repository.UpsertAccountAsync(account, ct);
    }
}
