using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Application.Services;

public sealed record IntegrationStatusItem(
    string Component,
    IntegrationCapabilityStatus Status,
    string StatusLabel,
    string Mode,
    string Summary);

public sealed class IntegrationStatusService(ICredentialStore credentialStore)
{
    public const string GeminiApiKeyName = "gemini:api_key";

    public IReadOnlyList<IntegrationStatusItem> GetCurrentStatuses()
    {
        var hasGeminiKey = credentialStore.HasSecret(GeminiApiKeyName);
        var hasThreads = credentialStore.ReadGrant(SocialChannel.Threads) is { ExpiresUtc: var tExp } && tExp > DateTimeOffset.UtcNow;
        var hasFacebook = credentialStore.ReadGrant(SocialChannel.Facebook) is { ExpiresUtc: var fExp } && fExp > DateTimeOffset.UtcNow;

        return
        [
            new IntegrationStatusItem(
                "Google Gemini (IAIProvider)",
                hasGeminiKey ? IntegrationCapabilityStatus.Verified : IntegrationCapabilityStatus.ManualOnly,
                hasGeminiKey ? "ĐÃ LƯU KHÓA CỤC BỘ" : "CHƯA NHẬP KHÓA MỚI",
                "Ưu tiên gemini-3.5-flash-lite · 20 lượt / 50.000 token/ngày · Không billing",
                hasGeminiKey
                    ? "Đã mã hóa bằng DPAPI CurrentUser cục bộ. Không tự gọi API khi mở ứng dụng."
                    : "Không tự di chuyển khóa cũ từ T00. Người vận hành tự nhập khóa thay thế qua ô ẩn."),

            new IntegrationStatusItem(
                "Muasam.pro (vyto.muasam.pro)",
                IntegrationCapabilityStatus.ManualOnly,
                "MANUAL ONLY / BLOCKED",
                "Nhập tay (ManualAffiliate)",
                "Chưa có API chính thức, chưa được cấp phép tự động hóa Playwright và chưa xác nhận quyền hoa hồng bên thứ ba."),

            new IntegrationStatusItem(
                "Threads (Official Threads API)",
                hasThreads ? IntegrationCapabilityStatus.SupportedButNotTested : IntegrationCapabilityStatus.RequiresPermission,
                hasThreads ? "CÓ TOKEN CỤC BỘ (CHƯA ĐĂNG THẬT)" : "REQUIRES PERMISSION / BLOCKED",
                "Adapter giao thức sẵn sàng · Chỉ Dry Run",
                "Cần Meta App, Redirect HTTPS và tài khoản Threads Tester. Không tự đăng bài."),

            new IntegrationStatusItem(
                "Facebook Pages (Graph API v27.0)",
                hasFacebook ? IntegrationCapabilityStatus.SupportedButNotTested : IntegrationCapabilityStatus.RequiresPermission,
                hasFacebook ? "CÓ PAGE TOKEN (CHƯA ĐĂNG THẬT)" : "REQUIRES PERMISSION / BLOCKED",
                "Chỉ Page được quản lý · Không hỗ trợ cá nhân/Group",
                "Cần Meta App, quyền pages_manage_posts và Page thử có tác vụ CREATE_CONTENT."),

            new IntegrationStatusItem(
                "Opportunity Engine",
                IntegrationCapabilityStatus.RequiresPermission,
                "CỤC BỘ VERIFIED / XÃ HỘI REQUIRES PERMISSION",
                "Nguồn nội bộ tự soạn · Duyệt từng trả lời",
                "Không quét dữ liệu trái phép, không bình luận hàng loạt, không vượt CAPTCHA.")
        ];
    }
}
