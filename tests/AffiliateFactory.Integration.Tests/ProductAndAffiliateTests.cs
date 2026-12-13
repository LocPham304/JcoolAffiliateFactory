using System.IO;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop;
using AffiliateFactory.Desktop.ViewModels;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Infrastructure.Persistence;
using AffiliateFactory.Infrastructure.Providers;
using AffiliateFactory.Infrastructure.Security;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class ProductAndAffiliateTests : IDisposable
{
    private readonly DirectoryInfo tempDir = Directory.CreateTempSubdirectory("jcool-t05-");
    private readonly StoragePaths paths;

    public ProductAndAffiliateTests() => paths = StoragePaths.CreateForDirectory(tempDir.FullName);

    [Fact]
    public async Task ProductCatalogCrudDuplicateDetectionSearchFilterSortAndPersistenceWorkAcrossRestart()
    {
        string product1Id;
        string product2Id;

        using (var host1 = App.BuildHost(paths))
        {
            var bootstrap = host1.Services.GetRequiredService<AppBootstrapService>();
            await bootstrap.InitializeAsync();

            var products = host1.Services.GetRequiredService<ProductService>();
            var links = host1.Services.GetRequiredService<AffiliateLinkService>();

            var p1 = await products.CreateProductAsync(new ProductUpsertRequest(
                Id: null,
                SourceUrl: "https://shopee.vn/Chuột-không-dây-Logitech-M331-i.1564590253.27989187101",
                ExplicitMarketplace: null,
                Title: "Chuột không dây Logitech M331 Silent",
                Description: "Chuột văn phòng giảm tiếng ồn",
                Category: "Phụ kiện công nghệ",
                CurrentPriceVnd: 299_000m,
                OriginalPriceVnd: 399_000m,
                ShopName: "Logitech Flagship",
                ImageUrl: null,
                LocalImagePaths: null,
                Specifications: "Kết nối USB 2.4GHz",
                Notes: "Mẫu QA T05",
                MetadataSource: "OperatorManual",
                MarkVerified: true));
            product1Id = p1.Id;

            Assert.Equal("Shopee", p1.Marketplace);
            Assert.Equal("shopee-vn-1564590253-27989187101", p1.ProductKey);
            Assert.Equal(299_000m, p1.CurrentPriceVnd);

            // Duplicate product detection (same canonical Shopee item via different URL format)
            await Assert.ThrowsAsync<InvalidOperationException>(() => products.CreateProductAsync(new ProductUpsertRequest(
                Id: null,
                SourceUrl: "https://shopee.vn/product/1564590253/27989187101",
                ExplicitMarketplace: null,
                Title: "Bản trùng lặp",
                Description: null,
                Category: "Phụ kiện công nghệ",
                CurrentPriceVnd: 299_000m,
                OriginalPriceVnd: null,
                ShopName: null,
                ImageUrl: null,
                LocalImagePaths: null,
                Specifications: null,
                Notes: null)));

            // Second product with missing optional metadata (remains null, never fabricated)
            var p2 = await products.CreateProductAsync(new ProductUpsertRequest(
                Id: null,
                SourceUrl: "https://shop.tiktok.com/vn/pdp/binh-giu-nhiet-500ml/1732524914428318636",
                ExplicitMarketplace: null,
                Title: "Bình giữ nhiệt inox 500ml",
                Description: null,
                Category: "Đồ gia dụng",
                CurrentPriceVnd: 159_000m,
                OriginalPriceVnd: null,
                ShopName: null,
                ImageUrl: null,
                LocalImagePaths: null,
                Specifications: null,
                Notes: null));
            product2Id = p2.Id;
            Assert.Null(p2.ShopName);
            Assert.Null(p2.OriginalPriceVnd);
            Assert.Null(p2.Specifications);

            // Third product on explicit Other marketplace
            var p3 = await products.CreateProductAsync(new ProductUpsertRequest(
                Id: null,
                SourceUrl: "https://store.example.com/items/den-ban-hoc-led",
                ExplicitMarketplace: "Other",
                Title: "Đèn bàn học LED chống cận",
                Description: null,
                Category: "Đồ gia dụng",
                CurrentPriceVnd: 450_000m,
                OriginalPriceVnd: null,
                ShopName: "Store Example",
                ImageUrl: null,
                LocalImagePaths: null,
                Specifications: null,
                Notes: null));
            Assert.Equal("Other", p3.Marketplace);

            // Edit product 1
            var edited = await products.UpdateProductAsync(new ProductUpsertRequest(
                Id: product1Id,
                SourceUrl: p1.SourceUrl,
                ExplicitMarketplace: null,
                Title: "Chuột không dây Logitech M331 (Bản cập nhật)",
                Description: p1.Description,
                Category: p1.Category,
                CurrentPriceVnd: 289_000m,
                OriginalPriceVnd: 399_000m,
                ShopName: p1.ShopName,
                ImageUrl: null,
                LocalImagePaths: null,
                Specifications: p1.Specifications,
                Notes: "Đã cập nhật giá",
                MarkVerified: true));
            Assert.Equal(289_000m, edited.CurrentPriceVnd);

            // Attach manual affiliate link to product 1
            var convertedUrl = "https://s.shopee.vn/6fAffTest?sub_id=t05_qa&utm_source=muasam_pro&aff_id=999";
            var link = await links.SaveLinkAsync(new AffiliateLinkUpsertRequest(
                Id: null,
                ProductId: product1Id,
                ProviderName: AffiliateLinkService.DefaultProviderName,
                ConvertedUrl: convertedUrl,
                CommissionPercent: 5.5m,
                ProviderReportedEstimatedVnd: 15_500m,
                Notes: "Nhập tay từ Muasam.pro"));

            // Exact converted URL attribution preserved + Blocked public eligibility enforced
            Assert.Equal(convertedUrl, link.ConvertedUrl);
            Assert.Equal(ConversionMethod.ManualImport, link.ConversionMethod);
            Assert.Equal(AffiliateVerificationStatus.OperatorEntered, link.VerificationStatus);
            Assert.Equal(EligibilityStatus.Blocked, link.EligibilityStatus);

            // Duplicate converted URL rejected
            await Assert.ThrowsAsync<InvalidOperationException>(() => links.SaveLinkAsync(new AffiliateLinkUpsertRequest(
                Id: null,
                ProductId: product1Id,
                ProviderName: AffiliateLinkService.DefaultProviderName,
                ConvertedUrl: convertedUrl,
                CommissionPercent: 5.5m,
                ProviderReportedEstimatedVnd: 15_500m,
                Notes: null)));

            // Invalid commission values rejected
            await Assert.ThrowsAsync<InvalidDataException>(() => links.SaveLinkAsync(new AffiliateLinkUpsertRequest(
                Id: null,
                ProductId: product2Id,
                ProviderName: AffiliateLinkService.DefaultProviderName,
                ConvertedUrl: "https://example.invalid/bad-pct?sub=1",
                CommissionPercent: 120m,
                ProviderReportedEstimatedVnd: null,
                Notes: null)));
            await Assert.ThrowsAsync<InvalidDataException>(() => links.SaveLinkAsync(new AffiliateLinkUpsertRequest(
                Id: null,
                ProductId: product2Id,
                ProviderName: AffiliateLinkService.DefaultProviderName,
                ConvertedUrl: "https://example.invalid/bad-est?sub=1",
                CommissionPercent: 5m,
                ProviderReportedEstimatedVnd: -500m,
                Notes: null)));

            // Search, filter, and sorting
            var withAffiliate = await products.QueryProductsAsync(hasAffiliateLink: true);
            Assert.Single(withAffiliate);
            Assert.Equal(product1Id, withAffiliate[0].Product.Id);
            Assert.Equal(15_500m, withAffiliate[0].BestEstimatedCommissionVnd);

            var withoutAffiliate = await products.QueryProductsAsync(hasAffiliateLink: false);
            Assert.Equal(2, withoutAffiliate.Count);

            var sortedPriceAsc = await products.QueryProductsAsync(sortBy: ProductSortBy.PriceAsc);
            Assert.Equal(product2Id, sortedPriceAsc[0].Product.Id);

            var sortedCommission = await products.QueryProductsAsync(sortBy: ProductSortBy.EstimatedCommissionDesc);
            Assert.Equal(product1Id, sortedCommission[0].Product.Id);

            var homeOnly = await products.QueryProductsAsync(category: "Đồ gia dụng");
            Assert.Equal(2, homeOnly.Count);

            var searchHits = await products.QueryProductsAsync(search: "Logitech");
            Assert.Single(searchHits);

            // Archive and restore product 3
            await products.SetArchivedAsync(p3.Id, archived: true);
            var activeOnly = await products.QueryProductsAsync(includeArchived: false);
            Assert.Equal(2, activeOnly.Count);
            var summary = await products.GetSummaryMetricsAsync();
            Assert.Equal(2, summary.TotalActiveProducts);
            Assert.Equal(1, summary.ProductsWithAffiliateLinks);
            Assert.Equal(1, summary.ProductsWithoutAffiliateLinks);
            Assert.Equal(1, summary.ArchivedProducts);

            await products.SetArchivedAsync(p3.Id, archived: false);
            await products.DeleteProductAsync(p3.Id);
        }

        // Restart host and verify SQLite persistence
        using (var host2 = App.BuildHost(paths))
        {
            var bootstrap2 = host2.Services.GetRequiredService<AppBootstrapService>();
            await bootstrap2.InitializeAsync();

            var products2 = host2.Services.GetRequiredService<ProductService>();
            var links2 = host2.Services.GetRequiredService<AffiliateLinkService>();

            var all = await products2.QueryProductsAsync(includeArchived: true);
            Assert.Equal(2, all.Count);
            var p1Reloaded = Assert.Single(all, x => x.Product.Id == product1Id);
            Assert.Equal("Chuột không dây Logitech M331 (Bản cập nhật)", p1Reloaded.Product.Title);
            Assert.Equal(289_000m, p1Reloaded.Product.CurrentPriceVnd);
            Assert.True(p1Reloaded.HasAffiliateLink);

            var allLinks = await links2.QueryLinksAsync();
            Assert.Single(allLinks);
            Assert.Equal("https://s.shopee.vn/6fAffTest?sub_id=t05_qa&utm_source=muasam_pro&aff_id=999", allLinks[0].Link.ConvertedUrl);
            Assert.Equal(EligibilityStatus.Blocked, allLinks[0].Link.EligibilityStatus);
        }
    }

    [Fact]
    public async Task LocalImageStorageValidatesHeadersAndDeletesFilesOnProductDeletion()
    {
        var imageStorage = new LocalProductImageStorage(paths.ProductMediaDirectory);

        // Minimal valid PNG signature + header bytes
        var validPngPath = Path.Combine(tempDir.FullName, "sample.png");
        File.WriteAllBytes(validPngPath, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D]);

        // Spoofed text file renamed to .png must be rejected
        var spoofedPngPath = Path.Combine(tempDir.FullName, "spoofed.png");
        File.WriteAllText(spoofedPngPath, "not-a-real-png");
        await Assert.ThrowsAsync<InvalidDataException>(() => imageStorage.ImportLocalImageAsync("p-test", spoofedPngPath));

        // Unsupported extension rejected
        var exePath = Path.Combine(tempDir.FullName, "bad.exe");
        File.WriteAllBytes(exePath, [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00]);
        await Assert.ThrowsAsync<InvalidDataException>(() => imageStorage.ImportLocalImageAsync("p-test", exePath));

        using var host = App.BuildHost(paths);
        await host.Services.GetRequiredService<AppBootstrapService>().InitializeAsync();
        var products = host.Services.GetRequiredService<ProductService>();

        var storedImage = await imageStorage.ImportLocalImageAsync("prod-img-1", validPngPath);
        Assert.True(File.Exists(storedImage));
        Assert.StartsWith(paths.ProductMediaDirectory, storedImage, StringComparison.OrdinalIgnoreCase);

        var created = await products.CreateProductAsync(new ProductUpsertRequest(
            Id: null,
            SourceUrl: "https://www.lazada.vn/products/loa-mini-i123456789-s987654321.html",
            ExplicitMarketplace: null,
            Title: "Loa mini",
            Description: null,
            Category: "Phụ kiện công nghệ",
            CurrentPriceVnd: 199_000m,
            OriginalPriceVnd: null,
            ShopName: null,
            ImageUrl: null,
            LocalImagePaths: [storedImage],
            Specifications: null,
            Notes: null,
            MarkVerified: true));

        Assert.Single(created.LocalImagePaths!);
        await products.DeleteProductAsync(created.Id);
        Assert.False(File.Exists(storedImage));
    }

    [Fact]
    public async Task Migration002PreservesExistingT04DatabaseRowsAndSettings()
    {
        var dbPath = Path.Combine(tempDir.FullName, "legacy-t04.db");
        var factory = new SqliteConnectionFactory(dbPath);

        // Manually simulate a T04 database that only has 001_InitialSchema applied
        await using (var conn = factory.CreateConnection())
        {
            await conn.OpenAsync();
            await conn.ExecuteAsync("""
                CREATE TABLE SchemaMigrations (Version TEXT PRIMARY KEY NOT NULL, Name TEXT NOT NULL, AppliedUtc TEXT NOT NULL);
                CREATE TABLE Accounts (
                    Id TEXT PRIMARY KEY NOT NULL, Platform TEXT NOT NULL, ExternalAccountId TEXT NULL,
                    DisplayName TEXT NULL, ConnectionStatus TEXT NOT NULL, CredentialKey TEXT NULL,
                    TokenExpiresUtc TEXT NULL, LastVerifiedUtc TEXT NULL, CreatedUtc TEXT NOT NULL, UpdatedUtc TEXT NOT NULL
                );
                CREATE TABLE AppSettings (Key TEXT PRIMARY KEY NOT NULL, Value TEXT NOT NULL, UpdatedUtc TEXT NOT NULL);
                CREATE TABLE Products (
                    Id TEXT PRIMARY KEY NOT NULL, ProductKey TEXT NOT NULL UNIQUE, Marketplace TEXT NOT NULL,
                    SourceUrl TEXT NOT NULL UNIQUE, Title TEXT NULL, Category TEXT NULL, ImageUrl TEXT NULL,
                    MetadataStatus TEXT NOT NULL, Notes TEXT NULL, CreatedUtc TEXT NOT NULL, UpdatedUtc TEXT NOT NULL
                );
                CREATE TABLE AffiliateLinks (
                    Id TEXT PRIMARY KEY NOT NULL, ProductId TEXT NOT NULL, ProviderName TEXT NOT NULL,
                    OriginalUrl TEXT NOT NULL, ConvertedUrl TEXT NULL, CommissionPercent TEXT NULL,
                    EstimatedCommissionVnd TEXT NULL, AttributionStatus TEXT NOT NULL,
                    EligibilityStatus TEXT NOT NULL, CreatedUtc TEXT NOT NULL, UpdatedUtc TEXT NOT NULL,
                    FOREIGN KEY (ProductId) REFERENCES Products(Id) ON DELETE CASCADE
                );
                CREATE TABLE PublishingReceipts (
                    Id TEXT PRIMARY KEY, DeduplicationKey TEXT UNIQUE, Channel TEXT, TargetId TEXT, ContentDraftId TEXT,
                    ReplyDraftId TEXT, Status TEXT, RemotePostId TEXT, IsDryRun INTEGER, AttemptedUtc TEXT, UpdatedUtc TEXT
                );
                CREATE TABLE ContentDrafts (
                    Id TEXT PRIMARY KEY NOT NULL, ProductId TEXT NOT NULL, Channel TEXT NOT NULL,
                    TitleIntro TEXT NULL, BodyText TEXT NOT NULL, DisclosureText TEXT NOT NULL, MediaKey TEXT NULL,
                    ContentDigestSha256 TEXT NOT NULL, ReviewStatus TEXT NOT NULL, IsDryRun INTEGER NOT NULL DEFAULT 1,
                    ReviewedUtc TEXT NULL, CreatedUtc TEXT NOT NULL, UpdatedUtc TEXT NOT NULL,
                    FOREIGN KEY (ProductId) REFERENCES Products(Id) ON DELETE CASCADE
                );
                INSERT INTO SchemaMigrations (Version, Name, AppliedUtc) VALUES ('001', 'InitialSchema', '2026-12-12T09:00:00Z');
                INSERT INTO Accounts (Id, Platform, ExternalAccountId, DisplayName, ConnectionStatus, CredentialKey, LastVerifiedUtc, CreatedUtc, UpdatedUtc)
                VALUES ('acc-gemini', 'Gemini', 'gemini-3.5-flash-lite', 'Google Gemini', 'Connected', 'gemini_api_key', '2026-12-12T09:28:12Z', '2026-12-12T09:00:00Z', '2026-12-12T09:28:12Z');
                INSERT INTO AppSettings (Key, Value, UpdatedUtc)
                VALUES ('ai.preferred_model', 'gemini-3.5-flash-lite', '2026-12-12T09:28:12Z');
                INSERT INTO Products (Id, ProductKey, Marketplace, SourceUrl, Title, Category, MetadataStatus, CreatedUtc, UpdatedUtc)
                VALUES ('legacy-p1', 'shopee-vn-11-22', 'Shopee', 'https://shopee.vn/product/11/22', 'Sản phẩm từ T04', 'Gia dụng', 'ManualVerified', '2026-12-12T09:00:00Z', '2026-12-12T09:00:00Z');
                INSERT INTO AffiliateLinks (Id, ProductId, ProviderName, OriginalUrl, ConvertedUrl, CommissionPercent, EstimatedCommissionVnd, AttributionStatus, EligibilityStatus, CreatedUtc, UpdatedUtc)
                VALUES ('legacy-l1', 'legacy-p1', 'Muasam.pro', 'https://shopee.vn/product/11/22', 'https://example.invalid/t04-aff', '4.5', '9000', 'ManualOnly', 'Blocked', '2026-12-12T09:00:00Z', '2026-12-12T09:00:00Z');
                """);
        }

        // Run production initializer -> should apply 002, 003 & 004 transactionally without losing any T04 rows
        var initializer = new SqliteDatabaseInitializer(factory, TimeProvider.System);
        await initializer.InitializeAsync();
        var migrations = await initializer.GetAppliedMigrationsAsync();
        Assert.Equal(6, migrations.Count);
        Assert.Contains("006_ThreadsPublisher", migrations);
        Assert.Contains("005_ProductScoring", migrations);
        Assert.Contains("002_ProductCatalogAndAffiliateLinks", migrations);
        Assert.Contains("003_ContentStudioDrafts", migrations);
        Assert.Contains("004_ProductDiscovery", migrations);

        var repo = new SqliteAppRepository(factory, new SensitiveDataRedactor());
        var gemini = (await repo.GetAccountsAsync()).FirstOrDefault(a => a.Id == "acc-gemini");
        Assert.NotNull(gemini);
        Assert.Equal(ConnectionStatus.Connected, gemini!.ConnectionStatus);
        Assert.Equal("gemini-3.5-flash-lite", await repo.GetSettingAsync("ai.preferred_model"));

        var migratedProduct = await repo.GetProductByIdAsync("legacy-p1");
        Assert.NotNull(migratedProduct);
        Assert.Equal("Sản phẩm từ T04", migratedProduct!.Title);
        Assert.False(migratedProduct.IsArchived);
        Assert.Null(migratedProduct.CurrentPriceVnd);

        var migratedLinks = await repo.GetAffiliateLinksByProductAsync("legacy-p1");
        Assert.Single(migratedLinks);
        Assert.Equal("https://example.invalid/t04-aff", migratedLinks[0].ConvertedUrl);
        Assert.Equal(ConversionMethod.ManualImport, migratedLinks[0].ConversionMethod);
        Assert.Equal(EligibilityStatus.Blocked, migratedLinks[0].EligibilityStatus);
    }

    [Fact]
    public async Task ManualAffiliateCapabilitiesAndDashboardMetricsRemainTruthful()
    {
        using var host = App.BuildHost(paths);
        var bootstrap = host.Services.GetRequiredService<AppBootstrapService>();
        var snapshot = await bootstrap.InitializeAsync();

        var provider = host.Services.GetRequiredService<IAffiliateProvider>();
        Assert.True(provider.Capabilities.ManualLinkImport);
        Assert.False(provider.Capabilities.AutomaticConversion);
        Assert.False(provider.Capabilities.CommissionLookup);
        Assert.False(provider.Capabilities.ClickStatistics);
        Assert.False(provider.Capabilities.OrderStatistics);
        Assert.False(provider.Capabilities.PublicPromotionEligibility);
        Assert.Equal(ManualAffiliateProvider.MuasamLinksUrl, provider.Capabilities.ProviderUrl);

        var mainVm = host.Services.GetRequiredService<MainWindowViewModel>();
        await mainVm.InitializeAsync(snapshot);
        var dashboard = Assert.IsType<DashboardViewModel>(mainVm.CurrentViewModel);
        Assert.Equal("0", dashboard.CatalogProductsCountText);

        var productService = host.Services.GetRequiredService<ProductService>();
        var linkService = host.Services.GetRequiredService<AffiliateLinkService>();
        var p = await productService.CreateProductAsync(new ProductUpsertRequest(
            null, "https://shopee.vn/product/999/888", null, "Sản phẩm kiểm thử Dashboard",
            null, "Phụ kiện công nghệ", 200_000m, null, null, null, null, null, null, MarkVerified: true));
        await linkService.SaveLinkAsync(new AffiliateLinkUpsertRequest(
            null, p.Id, AffiliateLinkService.DefaultProviderName,
            "https://example.invalid/aff-dashboard?sub=1", 6m, 12_000m, null));

        // Dashboard refreshes local catalog metrics without fabricating clicks/revenue
        await dashboard.RefreshAsync();
        Assert.Equal("1", dashboard.CatalogProductsCountText);
        Assert.Contains("1 SP có link", dashboard.CatalogAffiliateCoverageText);
        Assert.Contains("1 link Affiliate", dashboard.CatalogAffiliateCoverageText);
        Assert.Equal("Chưa khả dụng", dashboard.TodayCommissionText);
        Assert.Equal("Chưa khả dụng", dashboard.ClickCountText);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (tempDir.Exists)
            tempDir.Delete(recursive: true);
    }
}
