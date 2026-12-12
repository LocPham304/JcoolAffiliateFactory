using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Infrastructure.Providers;

// Manual fallback while Muasam.pro official API & automation authorization remain unresolved.
public sealed class ManualAffiliateProvider : IAffiliateProvider
{
    public string Name => "ManualAffiliate (vyto.muasam.pro fallback)";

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
