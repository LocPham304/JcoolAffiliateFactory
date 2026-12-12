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

        var (shopeeHttpMarket, shopeeHttpKey) = DomainValidation.ValidateSupportedProductUrl(
            "http://shopee.vn/product/1564590253/27989187101");
        Assert.Equal("Shopee", shopeeHttpMarket);
        Assert.Equal("shopee-vn-1564590253-27989187101", shopeeHttpKey);

        var (shopeeShortMarket, shopeeShortKey) = DomainValidation.ValidateSupportedProductUrl(
            "https://vn.shp.ee/abcXYZ123");
        Assert.Equal("Shopee", shopeeShortMarket);
        Assert.StartsWith("shopee-short-", shopeeShortKey);

        var (tiktokMarket, tiktokKey) = DomainValidation.ValidateSupportedProductUrl(
            "https://shop.tiktok.com/us/pdp/tune-500ml-stainless-steel-water-bottle/1732524914428318636");
        Assert.Equal("TikTokShop", tiktokMarket);
        Assert.Equal("tiktok-us-1732524914428318636", tiktokKey);

        var (lazadaMarket, lazadaKey) = DomainValidation.ValidateSupportedProductUrl(
            "https://www.lazada.vn/products/chuot-khong-day-i2458891234-s11928374650.html");
        Assert.Equal("Lazada", lazadaMarket);
        Assert.Equal("lazada-vn-2458891234", lazadaKey);

        var (otherMarket, otherKey) = DomainValidation.ValidateSupportedProductUrl(
            "https://store.example.com/items/usb-c-hub",
            allowOtherMarketplace: true);
        Assert.Equal("Other", otherMarket);
        Assert.StartsWith("other-", otherKey);

        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://store.example.com/items/usb-c-hub"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://shopee.vn.evil.test/product/1/2"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://shopee.vn/search?q=abc"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("https://shop.tiktok.com/invalid/path"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("javascript:alert(1)", allowOtherMarketplace: true));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("ftp://shopee.vn/product/1/2"));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateSupportedProductUrl("file:///C:/Windows/win.ini", allowOtherMarketplace: true));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateHttpsUri("http://shopee.vn/product/1/2"));
    }

    [Fact]
    public void PreservesConvertedAffiliateUrlAttributionAndCalculatesDecimalCommission()
    {
        var original = "https://shopee.vn/product/1564590253/27989187101";
        var converted = "https://s.shopee.vn/9fABC123?utm_source=muasam&sub_id=jcool_01&aff_sid=xyz-987#top";
        var preserved = DomainValidation.ValidateConvertedAffiliateUrl(converted, original);
        Assert.Equal(converted, preserved);

        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateConvertedAffiliateUrl(original, original));
        Assert.Throws<InvalidDataException>(() => DomainValidation.ValidateConvertedAffiliateUrl("javascript:void(0)", original));

        var calc = DomainValidation.CalculateCommission(299_000m, 4.75m, 14_000m);
        Assert.Equal(14_202.50m, calc.EstimatedGrossCommissionVnd);
        Assert.Equal(14_000m, calc.ProviderReportedEstimatedVnd);
        Assert.Null(calc.ActualConfirmedCommissionVnd);
        Assert.Null(calc.WithdrawableBalanceVnd);

        var missingPrice = DomainValidation.CalculateCommission(null, 5m, null);
        Assert.Null(missingPrice.EstimatedGrossCommissionVnd);
        Assert.Null(missingPrice.ProviderReportedEstimatedVnd);

        Assert.Throws<InvalidDataException>(() => DomainValidation.CalculateCommission(100_000m, -1m, null));
        Assert.Throws<InvalidDataException>(() => DomainValidation.CalculateCommission(100_000m, 100.5m, null));
        Assert.Throws<InvalidDataException>(() => DomainValidation.CalculateCommission(100_000m, 5m, -100m));
        Assert.Throws<InvalidDataException>(() => DomainValidation.CalculateCommission(-50_000m, 5m, null));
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
