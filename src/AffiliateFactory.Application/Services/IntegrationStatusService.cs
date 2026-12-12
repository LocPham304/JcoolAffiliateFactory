using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Application.Services;

public sealed record IntegrationStatusItem(
    string Component,
    IntegrationCapabilityStatus Status,
    string StatusLabel,
    string Mode,
    string Summary);

public sealed class IntegrationStatusService(
    ICredentialStore credentialStore,
    IAppRepository repository)
{
    public const string GeminiApiKeyName = "gemini:api_key";

    public async Task<IReadOnlyList<IntegrationStatusItem>> GetCurrentStatusesAsync(CancellationToken ct = default)
    {
        var accounts = (await repository.GetAccountsAsync(ct)).ToDictionary(a => a.Platform);
        var settings = await repository.GetAllSettingsAsync(ct);

        var hasGeminiKey = credentialStore.HasSecret(GeminiApiKeyName);
        var geminiAcc = accounts.GetValueOrDefault(PlatformType.Gemini);
        var preferredModel = settings.GetValueOrDefault(DefaultSettingKeys.PreferredGeminiModel) ?? AccountManagerService.DefaultPreferredGeminiModel;
        var dailyCalls = settings.GetValueOrDefault(DefaultSettingKeys.DailyCallLimit) ?? "20";
        var dailyTokens = settings.GetValueOrDefault(DefaultSettingKeys.DailyTokenLimit) ?? "50000";

        var geminiItem = BuildGeminiItem(geminiAcc, hasGeminiKey, preferredModel, dailyCalls, dailyTokens);

        var threadsAcc = accounts.GetValueOrDefault(PlatformType.Threads);
        var threadsGrant = credentialStore.ReadGrant(SocialChannel.Threads);
        var threadsItem = BuildSocialItem(
            "Threads (Official Threads API)",
            threadsAcc,
            threadsGrant,
            "Adapter OAuth + PKCE + State · T04 chỉ xác thực kết nối, chưa đăng bài",
            "Cần Meta App, Redirect HTTPS và tài khoản Threads Tester (threads_basic, threads_content_publish).");

        var fbAcc = accounts.GetValueOrDefault(PlatformType.Facebook);
        var fbGrant = credentialStore.ReadGrant(SocialChannel.Facebook);
        var fbItem = BuildSocialItem(
            "Facebook Pages (Graph API v27.0)",
            fbAcc,
            fbGrant,
            "Chỉ Page được quản lý (CREATE_CONTENT) · Không hỗ trợ cá nhân/Group",
            "Cần Meta App, quyền pages_manage_posts và Page thử được quản lý.");

        return
        [
            geminiItem,
            new IntegrationStatusItem(
                "Muasam.pro (vyto.muasam.pro)",
                IntegrationCapabilityStatus.ManualOnly,
                "MANUAL ONLY / BLOCKED",
                "Nhập tay (ManualAffiliate)",
                "Chưa có API chính thức, chưa được cấp phép tự động hóa Playwright và chưa xác nhận quyền hoa hồng bên thứ ba."),
            threadsItem,
            fbItem,
            new IntegrationStatusItem(
                "Opportunity Engine",
                IntegrationCapabilityStatus.RequiresPermission,
                "CỤC BỘ VERIFIED / XÃ HỘI REQUIRES PERMISSION",
                "Nguồn nội bộ tự soạn · Duyệt từng trả lời",
                "Không quét dữ liệu trái phép, không bình luận hàng loạt, không vượt CAPTCHA.")
        ];
    }

    public IReadOnlyList<IntegrationStatusItem> GetCurrentStatuses() =>
        GetCurrentStatusesAsync().GetAwaiter().GetResult();

    private static IntegrationStatusItem BuildGeminiItem(
        Core.Entities.Account? account,
        bool hasKey,
        string preferredModel,
        string dailyCalls,
        string dailyTokens)
    {
        var mode = $"Ưu tiên {preferredModel} · Trần {dailyCalls} lượt / {dailyTokens} token/ngày · Không billing";
        if (!hasKey)
        {
            return new IntegrationStatusItem(
                "Google Gemini (IAIProvider)",
                IntegrationCapabilityStatus.ManualOnly,
                "CHƯA CẤU HÌNH KHÓA",
                mode,
                "Không tự di chuyển khóa cũ từ T00. Nhập khóa thay thế trong mục D02 Tài khoản.");
        }

        return account?.ConnectionStatus switch
        {
            ConnectionStatus.Connected => new IntegrationStatusItem(
                "Google Gemini (IAIProvider)",
                IntegrationCapabilityStatus.Verified,
                "ĐÃ KẾT NỐI (VERIFIED)",
                mode,
                $"Đã xác minh kết nối lúc {account.LastVerifiedUtc:yyyy-MM-dd HH:mm} UTC. Khóa mã hóa DPAPI CurrentUser."),
            ConnectionStatus.Expired => new IntegrationStatusItem(
                "Google Gemini (IAIProvider)",
                IntegrationCapabilityStatus.Blocked,
                "KHÓA HẾT HẠN / BỊ TỪ CHỐI",
                mode,
                "Gemini từ chối khóa hiện tại. Vui lòng thay khóa mới tại D02 Tài khoản."),
            ConnectionStatus.Error => new IntegrationStatusItem(
                "Google Gemini (IAIProvider)",
                IntegrationCapabilityStatus.Blocked,
                "LỖI KẾT NỐI",
                mode,
                "Kiểm tra kết nối gần nhất thất bại (lỗi mạng/TLS hoặc API). Khóa vẫn được mã hóa an toàn."),
            _ => new IntegrationStatusItem(
                "Google Gemini (IAIProvider)",
                IntegrationCapabilityStatus.SupportedButNotTested,
                "ĐÃ LƯU KHÓA · CHƯA KIỂM TRA",
                mode,
                "Đã mã hóa khóa bằng DPAPI CurrentUser cục bộ. Chạy Kiểm tra kết nối tại D02 để xác minh.")
        };
    }

    private static IntegrationStatusItem BuildSocialItem(
        string component,
        Core.Entities.Account? account,
        SocialGrant? grant,
        string mode,
        string missingSummary)
    {
        if (grant == null)
        {
            return new IntegrationStatusItem(
                component,
                IntegrationCapabilityStatus.RequiresPermission,
                "REQUIRES PERMISSION / BLOCKED",
                mode,
                missingSummary);
        }

        if (grant.ExpiresUtc <= DateTimeOffset.UtcNow)
        {
            return new IntegrationStatusItem(
                component,
                IntegrationCapabilityStatus.Blocked,
                "TOKEN HẾT HẠN",
                mode,
                "Token OAuth đã hết hạn. Cần xác thực lại tại D02 Tài khoản.");
        }

        if (account?.ConnectionStatus == ConnectionStatus.Connected)
        {
            return new IntegrationStatusItem(
                component,
                IntegrationCapabilityStatus.Verified,
                "ĐÃ KẾT NỐI (CHƯA ĐĂNG BÀI)",
                mode,
                $"Đã xác minh {account.DisplayName} lúc {account.LastVerifiedUtc:yyyy-MM-dd HH:mm} UTC. T04 chưa bật đăng bài.");
        }

        return new IntegrationStatusItem(
            component,
            IntegrationCapabilityStatus.SupportedButNotTested,
            "ĐÃ LƯU TOKEN · CHƯA XÁC MINH",
            mode,
            "Đã lưu token mã hóa DPAPI. Chạy Kiểm tra kết nối tại D02 để xác minh.");
    }
}
