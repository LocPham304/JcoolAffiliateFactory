using System.Diagnostics;
using System.IO;
using System.Text;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop;
using AffiliateFactory.Desktop.Navigation;
using AffiliateFactory.Desktop.ViewModels;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Infrastructure.Persistence;
using AffiliateFactory.Infrastructure.Providers;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class ProductHunterTests : IDisposable
{
    private readonly DirectoryInfo tempDir = Directory.CreateTempSubdirectory("jcool-t07-");
    private readonly StoragePaths paths;

    public ProductHunterTests() => paths = StoragePaths.CreateForDirectory(tempDir.FullName);

    [Fact]
    public async Task BulkUrlClipboardAndDuplicateDetectionAcrossBatchCandidatesAndCatalogWork()
    {
        using var host = App.BuildHost(paths);
        await host.Services.GetRequiredService<AppBootstrapService>().InitializeAsync();

        var productService = host.Services.GetRequiredService<ProductService>();
        var hunter = host.Services.GetRequiredService<ProductHunterService>();

        // Pre-existing D03 product for catalog duplicate detection
        var existing = await productService.CreateProductAsync(new ProductUpsertRequest(
            null, "https://shopee.vn/Chuột-Logitech-M331-i.1564590253.27989187101", null,
            "Chuột không dây Logitech M331", null, "Phụ kiện công nghệ", 289_000m,
            null, null, null, null, null, null, MarkVerified: true));

        // Mixed batch: 1 single Shopee, 1 TikTok Shop, 1 Lazada, 1 D03 duplicate via alternate URL format,
        // 1 in-batch duplicate, 1 invalid URL, empty lines & whitespace
        var rawBatch = """

              https://shopee.vn/Den-ban-LED-chong-can-i.111111.222222  
            https://shop.tiktok.com/vn/pdp/tai-nghe-bluetooth-mini/987654321012345
            https://www.lazada.vn/products/gia-do-laptop-nhom-i554433221-s998877665.html
            https://shopee.vn/product/1564590253/27989187101
            https://shopee.vn/product/111111/222222
            javascript:alert(1)
            https://not-a-supported-shop.invalid/item/1
            """;

        var preview = await hunter.PreviewDiscoveryAsync(ManualUrlDiscoveryProvider.Id, new DiscoveryRequest(RawText: rawBatch));
        Assert.Equal(7, preview.TotalRows);
        Assert.Equal(3, preview.ValidUniqueRows);
        Assert.Equal(2, preview.DuplicateRows);
        Assert.Equal(2, preview.InvalidRows);

        var catalogDup = Assert.Single(preview.Rows, r => r.IsDuplicateInCatalog);
        Assert.Equal(existing.Id, catalogDup.MatchedProductId);

        var batchDup = Assert.Single(preview.Rows, r => r.IsDuplicateInBatch);
        Assert.Equal("shopee-vn-111111-222222", batchDup.Row.CanonicalProductKey);

        var commit = await hunter.CommitPreviewAsync(preview, saveDuplicatesForAudit: true);
        Assert.Equal(4, commit.SavedCandidates); // 3 valid unique + 1 catalog duplicate for audit (in-batch dup + 2 invalid skipped)
        Assert.Equal(1, commit.SavedDuplicates);
        Assert.Equal(3, commit.SkippedInvalidOrInBatchDuplicates);

        // Clipboard provider detects existing candidate duplicate on repeated import
        var clipPreview = await hunter.PreviewDiscoveryAsync(ClipboardDiscoveryProvider.Id, new DiscoveryRequest(
            RawText: "https://shop.tiktok.com/vn/pdp/tai-nghe-bluetooth-mini/987654321012345"));
        Assert.Single(clipPreview.Rows);
        Assert.True(clipPreview.Rows[0].IsDuplicateInCandidates);
        Assert.Equal(CandidateStatus.Duplicate, clipPreview.Rows[0].ProjectedStatus);

        // Unavailable marketplace API providers report honest unavailable status
        var providers = hunter.GetProviderStatuses();
        Assert.Equal(3, providers.Count(p => p.Capabilities.IsAvailable));
        Assert.Equal(3, providers.Count(p => !p.Capabilities.IsAvailable));
        var shopeeApi = await hunter.PreviewDiscoveryAsync("shopee-open-api", new DiscoveryRequest());
        Assert.NotEmpty(shopeeApi.Errors);
    }

    [Fact]
    public async Task Utf8VietnameseCsvQuotedFieldsMalformedRowsEditPromotionAndD06AvailabilityWorkAcrossRestart()
    {
        var csvPath = Path.Combine(tempDir.FullName, "vietnamese-candidates.csv");
        var csvContent = """"
            ProductUrl,Marketplace,ProductTitle,Description,Category,CurrentPriceVnd,OriginalPriceVnd,ShopName,Specifications,ImageUrl,AffiliateUrl,CommissionRate,EstimatedCommissionVnd,SourceName,SourceReference,VerifiedAtUtc
            "https://shopee.vn/Gia-do-dien-thoai-i.77001.88001",Shopee,"Giá đỡ điện thoại, hợp kim nhôm ""Gấp gọn""","Mô tả tiếng Việt có dấu phẩy, xuống dòng ổn định","Phụ kiện công nghệ",89000,129000,"=ShopCôngThức","Hợp kim nhôm",https://cdn.example.com/stand.jpg,"https://example.invalid/muasam-t07?sub_id=csv_01&utm_source=muasam",5.5,4895,"CsvPartner","batch-01",2026-12-12T10:00:00Z
            "https://www.lazada.vn/products/hop-cap-sac-i77002-s88002.html",Lazada,,"Mô tả thiếu tiêu đề","Đồ gia dụng",65000,,,,,,,,"CsvPartner","batch-01",
            "https://shopee.vn/Gia-loi-i.77003.88003",Shopee,"Giá âm không hợp lệ",,"Đồ gia dụng",-5000,,,,,,,,"CsvPartner","batch-01",
            "not-a-url",Shopee,"URL lỗi",,"Đồ gia dụng",50000,,,,,,,,"CsvPartner","batch-01",
            """";
        // Write with UTF-8 BOM to verify BOM stripping + Vietnamese encoding
        File.WriteAllText(csvPath, csvContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        string promotedId1;
        string promotedId2;

        using (var host1 = App.BuildHost(paths))
        {
            var bootstrap = host1.Services.GetRequiredService<AppBootstrapService>();
            var snap = await bootstrap.InitializeAsync();
            var hunter = host1.Services.GetRequiredService<ProductHunterService>();
            var links = host1.Services.GetRequiredService<AffiliateLinkService>();
            var nav = host1.Services.GetRequiredService<INavigationService>();
            var mainVm = host1.Services.GetRequiredService<MainWindowViewModel>();
            await mainVm.InitializeAsync(snap);

            // Load D06 BEFORE promotion so we prove D06 refreshes immediately on CatalogChanged without restart!
            nav.NavigateTo(NavigationSection.Content);
            var contentVm = Assert.IsType<ContentViewModel>(nav.CurrentViewModel);
            await contentVm.EnsureLoadedAsync();
            Assert.Empty(contentVm.FilteredProducts);

            var preview = await hunter.PreviewDiscoveryAsync(CsvDiscoveryProvider.Id, new DiscoveryRequest(FilePath: csvPath));
            Assert.Equal(4, preview.TotalRows);
            Assert.Equal(2, preview.ValidUniqueRows);
            Assert.Equal(2, preview.InvalidRows); // negative price + invalid URL

            // Verify quoted comma & escaped quotes preserved + formula prefix neutralized
            var row1 = preview.Rows[0].Row;
            Assert.Equal("Giá đỡ điện thoại, hợp kim nhôm \"Gấp gọn\"", row1.ProductTitle);
            Assert.Equal("ShopCôngThức", row1.ShopName);
            Assert.Contains(row1.Warnings, w => w.Contains("công thức", StringComparison.OrdinalIgnoreCase));

            var commit = await hunter.CommitPreviewAsync(preview);
            Assert.Equal(2, commit.SavedCandidates);

            var candidates = await hunter.QueryCandidatesAsync();
            var ready = Assert.Single(candidates, c => c.Candidate.CandidateStatus == CandidateStatus.ReadyForReview);
            var needsMeta = Assert.Single(candidates, c => c.Candidate.CandidateStatus == CandidateStatus.NeedsMetadata);

            // Promoting NeedsMetadata before adding title must be skipped
            var skippedPromo = await hunter.PromoteCandidatesToCatalogAsync([needsMeta.Candidate.Id]);
            Assert.Equal(0, skippedPromo.PromotedCount);
            Assert.Equal(1, skippedPromo.SkippedCount);

            // Edit missing title on candidate 2 -> becomes ReadyForReview
            var edited = await hunter.UpdateCandidateAsync(new CandidateEditRequest(
                needsMeta.Candidate.Id, "Hộp đựng cáp sạc để bàn", needsMeta.Candidate.Description,
                needsMeta.Candidate.Category, needsMeta.Candidate.CurrentPriceVnd, null, "Gia dụng Demo",
                "Nhựa PP", null, null, null, null, MarkVerified: true));
            Assert.Equal(CandidateStatus.ReadyForReview, edited.CandidateStatus);

            // Bulk promote both selected candidates atomically into D03
            var promo = await hunter.PromoteCandidatesToCatalogAsync([ready.Candidate.Id, edited.Id]);
            Assert.Equal(2, promo.PromotedCount);
            Assert.Equal(1, promo.AffiliateLinksCreatedCount);
            promotedId1 = promo.PromotedProductIds[0];
            promotedId2 = promo.PromotedProductIds[1];

            // Verify exact affiliate URL attribution preserved + Blocked public eligibility enforced
            var savedLinks = await links.QueryLinksAsync();
            var aff = Assert.Single(savedLinks);
            Assert.Equal("https://example.invalid/muasam-t07?sub_id=csv_01&utm_source=muasam", aff.Link.ConvertedUrl);
            Assert.Equal(AttributionStatus.ManualOnly, aff.Link.AttributionStatus);
            Assert.Equal(EligibilityStatus.Blocked, aff.Link.EligibilityStatus);

            // Repeated promotion is idempotent (skipped, never duplicates or overwrites)
            var repeatPromo = await hunter.PromoteCandidatesToCatalogAsync([ready.Candidate.Id]);
            Assert.Equal(0, repeatPromo.PromotedCount);
            Assert.Equal(1, repeatPromo.SkippedCount);

            // Verify D06 sees promoted products immediately without restart
            await contentVm.RefreshAsync();
            Assert.Equal(2, contentVm.FilteredProducts.Count);

            // Verify D01 reflects real discovery metrics without fabricating revenue/clicks
            nav.NavigateTo(NavigationSection.Dashboard);
            var dashboard = Assert.IsType<DashboardViewModel>(nav.CurrentViewModel);
            await dashboard.RefreshAsync();
            Assert.Contains("2 ứng viên", dashboard.HunterSummaryCaption);
            Assert.Contains("2 đã nhập", dashboard.HunterSummaryCaption);
            Assert.Equal("Chưa khả dụng", dashboard.TodayCommissionText);
        }

        // Restart persistence check
        using (var host2 = App.BuildHost(paths))
        {
            await host2.Services.GetRequiredService<AppBootstrapService>().InitializeAsync();
            var hunter2 = host2.Services.GetRequiredService<ProductHunterService>();
            var productService2 = host2.Services.GetRequiredService<ProductService>();

            var candidates2 = await hunter2.QueryCandidatesAsync();
            Assert.Equal(2, candidates2.Count);
            Assert.All(candidates2, c => Assert.Equal(CandidateStatus.Imported, c.Candidate.CandidateStatus));

            var catalog2 = await productService2.QueryProductsAsync();
            Assert.Contains(catalog2, p => p.Product.Id == promotedId1);
            Assert.Contains(catalog2, p => p.Product.Id == promotedId2);
        }
    }

    [Fact]
    public async Task BulkPromotionRollsBackAtomicallyOnDatabaseConstraintFailure()
    {
        var factory = new SqliteConnectionFactory(paths.DatabasePath);
        await new SqliteDatabaseInitializer(factory, TimeProvider.System).InitializeAsync();
        var repo = new SqliteAppRepository(factory, new SensitiveDataRedactor());
        var now = DateTimeOffset.UtcNow;

        // Pre-seed candidate 1 and candidate 2
        var c1 = new ProductCandidate("c1", null, "Shopee", "https://shopee.vn/product/10/11", "shopee-vn-10-11",
            "SP 1", null, null, 100_000m, null, null, null, null, null, null, null, "ManualUrl", null,
            MetadataStatus.ManualVerified, now, null, CandidateStatus.ReadyForReview, null, null, null, null, now, now);
        var c2 = new ProductCandidate("c2", null, "Shopee", "https://shopee.vn/product/10/11", "shopee-vn-10-11",
            "SP 2 trùng khóa", null, null, 100_000m, null, null, null, null, null, null, null, "ManualUrl", null,
            MetadataStatus.ManualVerified, now, null, CandidateStatus.ReadyForReview, null, null, null, null, now, now);
        await repo.UpsertProductCandidateAsync(c1);
        await repo.UpsertProductCandidateAsync(c2);

        // Two entries with the same ProductKey force a UNIQUE constraint violation on row 2 -> row 1 MUST rollback!
        var p1 = new Product("p1", "shopee-vn-10-11", "Shopee", c1.OriginalUrl, "SP 1", null, null, MetadataStatus.ManualVerified, null, now, now);
        var p2 = new Product("p2", "shopee-vn-10-11", "Shopee", c2.OriginalUrl, "SP 2", null, null, MetadataStatus.ManualVerified, null, now, now);

        await Assert.ThrowsAsync<SqliteException>(() => repo.PromoteCandidatesTransactionAsync([
            new CandidatePromotionEntry(c1 with { CandidateStatus = CandidateStatus.Imported, ImportedProductId = "p1" }, p1, null),
            new CandidatePromotionEntry(c2 with { CandidateStatus = CandidateStatus.Imported, ImportedProductId = "p2" }, p2, null)
        ]));

        // Confirm complete rollback: 0 products inserted & c1 remains ReadyForReview
        Assert.Empty(await repo.GetProductsAsync());
        var c1After = await repo.GetProductCandidateByIdAsync("c1");
        Assert.Equal(CandidateStatus.ReadyForReview, c1After!.CandidateStatus);
        Assert.Null(c1After.ImportedProductId);
    }

    [Fact]
    public async Task Handles1000RowCsvBatchImportPerformanceAndCancellationCleanly()
    {
        using var host = App.BuildHost(paths);
        await host.Services.GetRequiredService<AppBootstrapService>().InitializeAsync();
        var hunter = host.Services.GetRequiredService<ProductHunterService>();

        // Cancellation test
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            hunter.PreviewDiscoveryAsync(ManualUrlDiscoveryProvider.Id, new DiscoveryRequest(RawText: "https://shopee.vn/product/1/2"), ct: cts.Token));

        // 1,000-row CSV batch performance test (single batch SQLite transaction)
        var sb = new StringBuilder();
        sb.AppendLine("ProductUrl,Marketplace,ProductTitle,Category,CurrentPriceVnd,SourceName");
        for (int i = 1; i <= 1000; i++)
        {
            sb.AppendLine($"\"https://shopee.vn/San-pham-hieu-nang-{i}-i.5000.{i}\",Shopee,\"Sản phẩm kiểm thử hiệu năng #{i}\",\"Phụ kiện công nghệ\",{50_000 + i * 100},\"PerfBatch\"");
        }

        var sw = Stopwatch.StartNew();
        var preview = await hunter.PreviewDiscoveryAsync(CsvDiscoveryProvider.Id, new DiscoveryRequest(RawText: sb.ToString(), SourceReference: "perf-1000.csv"));
        Assert.Equal(1000, preview.TotalRows);
        Assert.Equal(1000, preview.ValidUniqueRows);
        Assert.Equal(0, preview.InvalidRows);

        var commit = await hunter.CommitPreviewAsync(preview);
        sw.Stop();

        Assert.Equal(1000, commit.SavedCandidates);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15), $"1,000-row batch took too long: {sw.Elapsed}");

        var metrics = await hunter.GetSummaryMetricsAsync();
        Assert.Equal(1000, metrics.TotalActiveCandidates);
    }

    [Fact]
    public async Task Migration004PreservesExistingT06Data()
    {
        var dbPath = Path.Combine(tempDir.FullName, "legacy-t06.db");
        var factory = new SqliteConnectionFactory(dbPath);
        var fullInit = new SqliteDatabaseInitializer(factory, TimeProvider.System);
        await fullInit.InitializeAsync();

        // Roll back 004 manually to simulate a T06 DB at migration 003 with existing Products & ContentDrafts
        await using (var conn = factory.CreateConnection())
        {
            await conn.OpenAsync();
            await conn.ExecuteAsync("""
                DROP TABLE ProductCandidates;
                DROP TABLE DiscoveryBatches;
                DELETE FROM SchemaMigrations WHERE Version = '004';
                INSERT INTO Products (Id, ProductKey, Marketplace, SourceUrl, Title, MetadataStatus, CurrentPriceVnd, CreatedUtc, UpdatedUtc)
                VALUES ('t06-p1', 'shopee-vn-77-88', 'Shopee', 'https://shopee.vn/product/77/88', 'SP từ T06', 'ManualVerified', '159000', '2026-12-12T10:00:00Z', '2026-12-12T10:00:00Z');
                """);
        }

        await fullInit.InitializeAsync();
        var applied = await fullInit.GetAppliedMigrationsAsync();
        Assert.Equal(6, applied.Count);
        Assert.Contains("006_ThreadsPublisher", applied);
        Assert.Contains("005_ProductScoring", applied);
        Assert.Contains("004_ProductDiscovery", applied);

        var repo = new SqliteAppRepository(factory, new SensitiveDataRedactor());
        var preserved = await repo.GetProductByIdAsync("t06-p1");
        Assert.NotNull(preserved);
        Assert.Equal("SP từ T06", preserved!.Title);
        Assert.Empty(await repo.GetProductCandidatesAsync());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (tempDir.Exists)
            tempDir.Delete(recursive: true);
    }
}
