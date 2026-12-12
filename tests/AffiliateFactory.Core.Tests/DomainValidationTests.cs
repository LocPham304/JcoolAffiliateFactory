using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;
using Xunit;

namespace AffiliateFactory.Core.Tests;

public sealed class DomainValidationTests
{
    [Fact]
    public void ValidatesSupportedMarketplaceUrlsAndRejectsInvalidOnes()
    {
        var (shopeeMarket, shopeeKey) = DomainValidation.ValidateSupportedProductUrl(
            "https://shopee.vn/Quần-Jean-Nữ-Lưng-Cao-i.1564590253.27989187101");
        Assert.Equal("Shopee", shopeeMarket);
        Assert.Equal("shopee-vn-1564590253-27989187101", shopeeKey);

        var (tiktokMarket, tiktokKey) = DomainValidation.ValidateSupportedProductUrl(
            "https://shop.tiktok.com/us/pdp/tune-500ml-stainless-steel-water-bottle/1732524914428318636");
        Assert.Equal("TikTokShop", tiktokMarket);
        Assert.Equal("tiktok-us-1732524914428318636", tiktokKey);

        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://shopee.vn.evil.test/product/1/2"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://shopee.vn/search?q=abc"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("http://shopee.vn/product/1/2"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://shop.tiktok.com/invalid/path"));
    }

    [Fact]
    public void ValidatesAffiliateListingAndPreservesNullUnknownFields()
    {
        var minimal = DomainValidation.ValidateAffiliateListing(
            new AffiliateListing("https://shopee.vn/product/1564590253/27989187101"));
        Assert.Null(minimal.Title);
        Assert.Null(minimal.Image);
        Assert.Null(minimal.Converted);
        Assert.Null(minimal.Percentage);
        Assert.Null(minimal.EstimateVnd);

        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateAffiliateListing(
            minimal with { Percentage = 105 }));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateAffiliateListing(
            minimal with { EstimateVnd = -10 }));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateAffiliateListing(
            minimal with { Converted = minimal.Url }));
    }

    [Fact]
    public void ComputesStableDeduplicationKeyAndBlocksFabricationMarkers()
    {
        var key1 = DomainValidation.ComputePublishingDeduplicationKey(
            SocialChannel.Threads, "111", new SocialPost("  Gợi ý   sản phẩm  "));
        var key2 = DomainValidation.ComputePublishingDeduplicationKey(
            SocialChannel.Threads, "111", new SocialPost("Gợi ý sản phẩm"));
        Assert.Equal(key1, key2);

        var d1 = DomainValidation.ComputeDraftDigest(SocialChannel.Threads, "Bản nháp A", "Disclosure", ["HASH1"]);
        var d2 = DomainValidation.ComputeDraftDigest(SocialChannel.Threads, "Bản nháp A", "Disclosure", ["HASH2"]);
        Assert.NotEqual(d1, d2);

        Assert.Throws<InvalidDataException>(() => DomainValidation.EnsureNoProhibitedFabrication("Hàng chính hãng 100%"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.EnsureNoProhibitedFabrication("Sản phẩm trị bệnh hiệu quả"));
        DomainValidation.EnsureNoProhibitedFabrication("Gợi ý mẫu bình nước 500 ml để bạn tham khảo.");
    }

    [Fact]
    public void EnforcesValidAiLimits()
    {
        new AiLimits(15, 250_000, 500, 20, 50_000).Validate();
        Assert.Throws<AiError>(() => new AiLimits(0, 250_000, 500, 20, 50_000).Validate());
        Assert.Throws<AiError>(() => new AiLimits(15, 250_000, 10, 20, 50_000).Validate());
    }
}
