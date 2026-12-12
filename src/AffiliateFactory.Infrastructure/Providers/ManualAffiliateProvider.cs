using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Infrastructure.Providers;

// Manual fallback while Muasam.pro official API & automation authorization remain unresolved.
public sealed class ManualAffiliateProvider : IAffiliateProvider
{
    public const string MuasamLinksUrl = "https://vyto.muasam.pro/app/links";

    public string Name => "Muasam.pro (ManualOnly)";

    public AffiliateProviderCapabilities Capabilities { get; } = new(
        ProviderName: "Muasam.pro",
        ProviderUrl: MuasamLinksUrl,
        ManualLinkImport: true,
        AutomaticConversion: false,
        CommissionLookup: false,
        ClickStatistics: false,
        OrderStatistics: false,
        PublicPromotionEligibility: false,
        StatusSummary: "MANUAL ONLY · Chưa có API chính thức, chưa cho phép tự động hóa và chưa xác nhận quyền quảng bá công khai / hoa hồng bên thứ ba.");

    public AffiliateListing Import(AffiliateListing input) =>
        DomainValidation.ValidateAffiliateListing(input);
}

// Local authored opportunity prompts; never scrapes unauthorized social streams.
public sealed class LocalOpportunitySource : IOpportunitySource
{
    public IReadOnlyList<string> Questions =>
    [
        "Mình tìm một mẫu móc treo quần áo, có gợi ý nào không?",
        "Cần chuột không dây, nên tham khảo mẫu nào?",
        "Mình muốn bình nước bằng thép không gỉ dung tích 500 ml.",
        "Hôm nay mình dọn lại bàn làm việc."
    ];
}
