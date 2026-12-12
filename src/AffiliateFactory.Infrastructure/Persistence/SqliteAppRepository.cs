using System.Globalization;
using System.Text.Json;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using Dapper;
using Microsoft.Data.Sqlite;

namespace AffiliateFactory.Infrastructure.Persistence;

public sealed class SqliteAppRepository(SqliteConnectionFactory factory, ISensitiveDataRedactor redactor)
    : IAppRepository
{
    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var conn = factory.CreateConnection();
        await conn.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition("PRAGMA foreign_keys = ON;", cancellationToken: ct));
        return conn;
    }

    public async Task UpsertAccountAsync(Account account, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO Accounts (Id, Platform, ExternalAccountId, DisplayName, ConnectionStatus, CredentialKey, TokenExpiresUtc, LastVerifiedUtc, CreatedUtc, UpdatedUtc)
            VALUES (@Id, @Platform, @ExternalAccountId, @DisplayName, @ConnectionStatus, @CredentialKey, @TokenExpiresUtc, @LastVerifiedUtc, @CreatedUtc, @UpdatedUtc)
            ON CONFLICT(Id) DO UPDATE SET
                Platform = excluded.Platform,
                ExternalAccountId = excluded.ExternalAccountId,
                DisplayName = excluded.DisplayName,
                ConnectionStatus = excluded.ConnectionStatus,
                CredentialKey = excluded.CredentialKey,
                TokenExpiresUtc = excluded.TokenExpiresUtc,
                LastVerifiedUtc = excluded.LastVerifiedUtc,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                account.Id,
                Platform = account.Platform.ToString(),
                account.ExternalAccountId,
                account.DisplayName,
                ConnectionStatus = account.ConnectionStatus.ToString(),
                account.CredentialKey,
                TokenExpiresUtc = FormatUtc(account.TokenExpiresUtc),
                LastVerifiedUtc = FormatUtc(account.LastVerifiedUtc),
                CreatedUtc = account.CreatedUtc.ToString("O"),
                UpdatedUtc = account.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<AccountRow>(new CommandDefinition(
            "SELECT * FROM Accounts ORDER BY Platform, Id;", cancellationToken: ct));
        return rows.Select(r => new Account(
            r.Id, Enum.Parse<PlatformType>(r.Platform), r.ExternalAccountId, r.DisplayName,
            ParseConnectionStatus(r.ConnectionStatus), r.CredentialKey,
            ParseUtc(r.TokenExpiresUtc), ParseUtc(r.LastVerifiedUtc),
            DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture))).ToArray();
    }

    public async Task UpsertProductAsync(Product product, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO Products (
                Id, ProductKey, Marketplace, SourceUrl, Title, Category, ImageUrl, MetadataStatus, Notes,
                Description, CurrentPriceVnd, OriginalPriceVnd, ShopName, Specifications, LocalImagePathsJson,
                MetadataSource, LastVerifiedUtc, IsArchived, CreatedUtc, UpdatedUtc)
            VALUES (
                @Id, @ProductKey, @Marketplace, @SourceUrl, @Title, @Category, @ImageUrl, @MetadataStatus, @Notes,
                @Description, @CurrentPriceVnd, @OriginalPriceVnd, @ShopName, @Specifications, @LocalImagePathsJson,
                @MetadataSource, @LastVerifiedUtc, @IsArchived, @CreatedUtc, @UpdatedUtc)
            ON CONFLICT(Id) DO UPDATE SET
                ProductKey = excluded.ProductKey,
                Marketplace = excluded.Marketplace,
                SourceUrl = excluded.SourceUrl,
                Title = excluded.Title,
                Category = excluded.Category,
                ImageUrl = excluded.ImageUrl,
                MetadataStatus = excluded.MetadataStatus,
                Notes = excluded.Notes,
                Description = excluded.Description,
                CurrentPriceVnd = excluded.CurrentPriceVnd,
                OriginalPriceVnd = excluded.OriginalPriceVnd,
                ShopName = excluded.ShopName,
                Specifications = excluded.Specifications,
                LocalImagePathsJson = excluded.LocalImagePathsJson,
                MetadataSource = excluded.MetadataSource,
                LastVerifiedUtc = excluded.LastVerifiedUtc,
                IsArchived = excluded.IsArchived,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                product.Id,
                product.ProductKey,
                product.Marketplace,
                product.SourceUrl,
                product.Title,
                product.Category,
                product.ImageUrl,
                MetadataStatus = product.MetadataStatus.ToString(),
                product.Notes,
                product.Description,
                CurrentPriceVnd = FormatDecimal(product.CurrentPriceVnd),
                OriginalPriceVnd = FormatDecimal(product.OriginalPriceVnd),
                product.ShopName,
                product.Specifications,
                LocalImagePathsJson = product.LocalImagePaths is { Count: > 0 }
                    ? JsonSerializer.Serialize(product.LocalImagePaths)
                    : null,
                product.MetadataSource,
                LastVerifiedUtc = FormatUtc(product.LastVerifiedUtc),
                IsArchived = product.IsArchived ? 1 : 0,
                CreatedUtc = product.CreatedUtc.ToString("O"),
                UpdatedUtc = product.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<Product?> GetProductByIdAsync(string id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<ProductRow>(new CommandDefinition(
            "SELECT * FROM Products WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
        return row == null ? null : MapProduct(row);
    }

    public async Task<Product?> GetProductByKeyAsync(string productKey, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<ProductRow>(new CommandDefinition(
            "SELECT * FROM Products WHERE ProductKey = @ProductKey;",
            new { ProductKey = productKey },
            cancellationToken: ct));
        return row == null ? null : MapProduct(row);
    }

    public async Task<Product?> GetProductBySourceUrlAsync(string sourceUrl, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<ProductRow>(new CommandDefinition(
            "SELECT * FROM Products WHERE SourceUrl = @SourceUrl;",
            new { SourceUrl = sourceUrl },
            cancellationToken: ct));
        return row == null ? null : MapProduct(row);
    }

    public async Task<IReadOnlyList<Product>> GetProductsAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var sql = includeArchived
            ? "SELECT * FROM Products ORDER BY CreatedUtc DESC;"
            : "SELECT * FROM Products WHERE IsArchived = 0 ORDER BY CreatedUtc DESC;";
        var rows = await conn.QueryAsync<ProductRow>(new CommandDefinition(sql, cancellationToken: ct));
        return rows.Select(MapProduct).ToArray();
    }

    public async Task DeleteProductAsync(string id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "DELETE FROM Products WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
    }

    public async Task UpsertAffiliateLinkAsync(AffiliateLink link, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO AffiliateLinks (
                Id, ProductId, ProviderName, OriginalUrl, ConvertedUrl, CommissionPercent, EstimatedCommissionVnd,
                AttributionStatus, EligibilityStatus, ConversionMethod, VerificationStatus, LastVerifiedUtc, Notes,
                IsArchived, CreatedUtc, UpdatedUtc)
            VALUES (
                @Id, @ProductId, @ProviderName, @OriginalUrl, @ConvertedUrl, @CommissionPercent, @EstimatedCommissionVnd,
                @AttributionStatus, @EligibilityStatus, @ConversionMethod, @VerificationStatus, @LastVerifiedUtc, @Notes,
                @IsArchived, @CreatedUtc, @UpdatedUtc)
            ON CONFLICT(Id) DO UPDATE SET
                ProductId = excluded.ProductId,
                ProviderName = excluded.ProviderName,
                OriginalUrl = excluded.OriginalUrl,
                ConvertedUrl = excluded.ConvertedUrl,
                CommissionPercent = excluded.CommissionPercent,
                EstimatedCommissionVnd = excluded.EstimatedCommissionVnd,
                AttributionStatus = excluded.AttributionStatus,
                EligibilityStatus = excluded.EligibilityStatus,
                ConversionMethod = excluded.ConversionMethod,
                VerificationStatus = excluded.VerificationStatus,
                LastVerifiedUtc = excluded.LastVerifiedUtc,
                Notes = excluded.Notes,
                IsArchived = excluded.IsArchived,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                link.Id,
                link.ProductId,
                link.ProviderName,
                link.OriginalUrl,
                link.ConvertedUrl,
                CommissionPercent = FormatDecimal(link.CommissionPercent),
                EstimatedCommissionVnd = FormatDecimal(link.EstimatedCommissionVnd),
                AttributionStatus = link.AttributionStatus.ToString(),
                EligibilityStatus = link.EligibilityStatus.ToString(),
                ConversionMethod = link.ConversionMethod.ToString(),
                VerificationStatus = link.VerificationStatus.ToString(),
                LastVerifiedUtc = FormatUtc(link.LastVerifiedUtc),
                link.Notes,
                IsArchived = link.IsArchived ? 1 : 0,
                CreatedUtc = link.CreatedUtc.ToString("O"),
                UpdatedUtc = link.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<AffiliateLink?> GetAffiliateLinkByIdAsync(string id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<AffiliateLinkRow>(new CommandDefinition(
            "SELECT * FROM AffiliateLinks WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
        return row == null ? null : MapAffiliateLink(row);
    }

    public async Task<IReadOnlyList<AffiliateLink>> GetAffiliateLinksByProductAsync(string productId, bool includeArchived = false, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var sql = includeArchived
            ? "SELECT * FROM AffiliateLinks WHERE ProductId = @ProductId ORDER BY CreatedUtc DESC;"
            : "SELECT * FROM AffiliateLinks WHERE ProductId = @ProductId AND IsArchived = 0 ORDER BY CreatedUtc DESC;";
        var rows = await conn.QueryAsync<AffiliateLinkRow>(new CommandDefinition(
            sql,
            new { ProductId = productId },
            cancellationToken: ct));
        return rows.Select(MapAffiliateLink).ToArray();
    }

    public async Task<IReadOnlyList<AffiliateLink>> GetAllAffiliateLinksAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var sql = includeArchived
            ? "SELECT * FROM AffiliateLinks ORDER BY CreatedUtc DESC;"
            : "SELECT * FROM AffiliateLinks WHERE IsArchived = 0 ORDER BY CreatedUtc DESC;";
        var rows = await conn.QueryAsync<AffiliateLinkRow>(new CommandDefinition(sql, cancellationToken: ct));
        return rows.Select(MapAffiliateLink).ToArray();
    }

    public async Task UpsertContentDraftAsync(ContentDraft draft, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO ContentDrafts (
                Id, ProductId, Channel, TitleIntro, BodyText, DisclosureText, MediaKey, ContentDigestSha256,
                ReviewStatus, IsDryRun, ReviewedUtc, CreatedUtc, UpdatedUtc,
                AffiliateLinkId, ProviderName, ModelId, PromptVersion, ContentType, Style, Length,
                CallToAction, HashtagsJson, ReferencedFactsJson, ValidationWarningsJson,
                AppendedAffiliateUrl, AffiliateEligibilityStatus, VariantIndex, IsArchived)
            VALUES (
                @Id, @ProductId, @Channel, @TitleIntro, @BodyText, @DisclosureText, @MediaKey, @ContentDigestSha256,
                @ReviewStatus, @IsDryRun, @ReviewedUtc, @CreatedUtc, @UpdatedUtc,
                @AffiliateLinkId, @ProviderName, @ModelId, @PromptVersion, @ContentType, @Style, @Length,
                @CallToAction, @HashtagsJson, @ReferencedFactsJson, @ValidationWarningsJson,
                @AppendedAffiliateUrl, @AffiliateEligibilityStatus, @VariantIndex, @IsArchived)
            ON CONFLICT(Id) DO UPDATE SET
                TitleIntro = excluded.TitleIntro,
                BodyText = excluded.BodyText,
                DisclosureText = excluded.DisclosureText,
                MediaKey = excluded.MediaKey,
                ContentDigestSha256 = excluded.ContentDigestSha256,
                ReviewStatus = excluded.ReviewStatus,
                IsDryRun = excluded.IsDryRun,
                ReviewedUtc = excluded.ReviewedUtc,
                UpdatedUtc = excluded.UpdatedUtc,
                AffiliateLinkId = excluded.AffiliateLinkId,
                ProviderName = excluded.ProviderName,
                ModelId = excluded.ModelId,
                PromptVersion = excluded.PromptVersion,
                ContentType = excluded.ContentType,
                Style = excluded.Style,
                Length = excluded.Length,
                CallToAction = excluded.CallToAction,
                HashtagsJson = excluded.HashtagsJson,
                ReferencedFactsJson = excluded.ReferencedFactsJson,
                ValidationWarningsJson = excluded.ValidationWarningsJson,
                AppendedAffiliateUrl = excluded.AppendedAffiliateUrl,
                AffiliateEligibilityStatus = excluded.AffiliateEligibilityStatus,
                VariantIndex = excluded.VariantIndex,
                IsArchived = excluded.IsArchived;
            """,
            new
            {
                draft.Id,
                draft.ProductId,
                Channel = draft.Channel.ToString(),
                draft.TitleIntro,
                draft.BodyText,
                draft.DisclosureText,
                draft.MediaKey,
                draft.ContentDigestSha256,
                ReviewStatus = draft.ReviewStatus.ToString(),
                IsDryRun = draft.IsDryRun ? 1 : 0,
                ReviewedUtc = FormatUtc(draft.ReviewedUtc),
                CreatedUtc = draft.CreatedUtc.ToString("O"),
                UpdatedUtc = draft.UpdatedUtc.ToString("O"),
                draft.AffiliateLinkId,
                draft.ProviderName,
                draft.ModelId,
                draft.PromptVersion,
                ContentType = draft.ContentType.ToString(),
                Style = draft.Style.ToString(),
                Length = draft.Length.ToString(),
                draft.CallToAction,
                HashtagsJson = SerializeStringList(draft.Hashtags),
                ReferencedFactsJson = SerializeStringList(draft.ReferencedFacts),
                ValidationWarningsJson = SerializeStringList(draft.ValidationWarnings),
                draft.AppendedAffiliateUrl,
                AffiliateEligibilityStatus = draft.AffiliateEligibilityStatus.ToString(),
                draft.VariantIndex,
                IsArchived = draft.IsArchived ? 1 : 0
            },
            cancellationToken: ct));
    }

    public async Task<ContentDraft?> GetContentDraftByIdAsync(string id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<ContentDraftRow>(new CommandDefinition(
            "SELECT * FROM ContentDrafts WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
        return row == null ? null : MapContentDraft(row);
    }

    public async Task<IReadOnlyList<ContentDraft>> GetContentDraftsAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var sql = includeArchived
            ? "SELECT * FROM ContentDrafts ORDER BY CreatedUtc DESC;"
            : "SELECT * FROM ContentDrafts WHERE IsArchived = 0 ORDER BY CreatedUtc DESC;";
        var rows = await conn.QueryAsync<ContentDraftRow>(new CommandDefinition(sql, cancellationToken: ct));
        return rows.Select(MapContentDraft).ToArray();
    }

    public async Task DeleteContentDraftAsync(string id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "DELETE FROM ContentDrafts WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
    }

    public async Task InsertDiscoveryBatchAndCandidatesAsync(
        DiscoveryBatch batch,
        IReadOnlyList<ProductCandidate> candidates,
        CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO DiscoveryBatches (Id, ProviderId, SourceKind, SourceReference, TotalRows, ValidRows, DuplicateRows, InvalidRows, CreatedUtc)
                VALUES (@Id, @ProviderId, @SourceKind, @SourceReference, @TotalRows, @ValidRows, @DuplicateRows, @InvalidRows, @CreatedUtc);
                """,
                new
                {
                    batch.Id,
                    batch.ProviderId,
                    SourceKind = batch.SourceKind.ToString(),
                    batch.SourceReference,
                    batch.TotalRows,
                    batch.ValidRows,
                    batch.DuplicateRows,
                    batch.InvalidRows,
                    CreatedUtc = batch.CreatedUtc.ToString("O")
                },
                transaction: tx,
                cancellationToken: ct));

            if (candidates.Count > 0)
            {
                const string insertSql = """
                    INSERT INTO ProductCandidates (
                        Id, BatchId, Marketplace, OriginalUrl, CanonicalProductKey, ProductTitle, Description, Category,
                        CurrentPriceVnd, OriginalPriceVnd, ShopName, Specifications, ImageReference, AffiliateUrl,
                        CommissionRate, EstimatedCommissionVnd, SourceProvider, SourceReference, MetadataVerificationStatus,
                        DiscoveredAtUtc, LastVerifiedAtUtc, CandidateStatus, DuplicateProductId, DuplicateCandidateId,
                        ImportedProductId, ValidationWarningsJson, CreatedUtc, UpdatedUtc)
                    VALUES (
                        @Id, @BatchId, @Marketplace, @OriginalUrl, @CanonicalProductKey, @ProductTitle, @Description, @Category,
                        @CurrentPriceVnd, @OriginalPriceVnd, @ShopName, @Specifications, @ImageReference, @AffiliateUrl,
                        @CommissionRate, @EstimatedCommissionVnd, @SourceProvider, @SourceReference, @MetadataVerificationStatus,
                        @DiscoveredAtUtc, @LastVerifiedAtUtc, @CandidateStatus, @DuplicateProductId, @DuplicateCandidateId,
                        @ImportedProductId, @ValidationWarningsJson, @CreatedUtc, @UpdatedUtc);
                    """;

                foreach (var c in candidates)
                {
                    ct.ThrowIfCancellationRequested();
                    await conn.ExecuteAsync(new CommandDefinition(
                        insertSql,
                        ToCandidateParams(c),
                        transaction: tx,
                        cancellationToken: ct));
                }
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task UpsertProductCandidateAsync(ProductCandidate candidate, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO ProductCandidates (
                Id, BatchId, Marketplace, OriginalUrl, CanonicalProductKey, ProductTitle, Description, Category,
                CurrentPriceVnd, OriginalPriceVnd, ShopName, Specifications, ImageReference, AffiliateUrl,
                CommissionRate, EstimatedCommissionVnd, SourceProvider, SourceReference, MetadataVerificationStatus,
                DiscoveredAtUtc, LastVerifiedAtUtc, CandidateStatus, DuplicateProductId, DuplicateCandidateId,
                ImportedProductId, ValidationWarningsJson, CreatedUtc, UpdatedUtc)
            VALUES (
                @Id, @BatchId, @Marketplace, @OriginalUrl, @CanonicalProductKey, @ProductTitle, @Description, @Category,
                @CurrentPriceVnd, @OriginalPriceVnd, @ShopName, @Specifications, @ImageReference, @AffiliateUrl,
                @CommissionRate, @EstimatedCommissionVnd, @SourceProvider, @SourceReference, @MetadataVerificationStatus,
                @DiscoveredAtUtc, @LastVerifiedAtUtc, @CandidateStatus, @DuplicateProductId, @DuplicateCandidateId,
                @ImportedProductId, @ValidationWarningsJson, @CreatedUtc, @UpdatedUtc)
            ON CONFLICT(Id) DO UPDATE SET
                Marketplace = excluded.Marketplace,
                OriginalUrl = excluded.OriginalUrl,
                CanonicalProductKey = excluded.CanonicalProductKey,
                ProductTitle = excluded.ProductTitle,
                Description = excluded.Description,
                Category = excluded.Category,
                CurrentPriceVnd = excluded.CurrentPriceVnd,
                OriginalPriceVnd = excluded.OriginalPriceVnd,
                ShopName = excluded.ShopName,
                Specifications = excluded.Specifications,
                ImageReference = excluded.ImageReference,
                AffiliateUrl = excluded.AffiliateUrl,
                CommissionRate = excluded.CommissionRate,
                EstimatedCommissionVnd = excluded.EstimatedCommissionVnd,
                SourceReference = excluded.SourceReference,
                MetadataVerificationStatus = excluded.MetadataVerificationStatus,
                LastVerifiedAtUtc = excluded.LastVerifiedAtUtc,
                CandidateStatus = excluded.CandidateStatus,
                DuplicateProductId = excluded.DuplicateProductId,
                DuplicateCandidateId = excluded.DuplicateCandidateId,
                ImportedProductId = excluded.ImportedProductId,
                ValidationWarningsJson = excluded.ValidationWarningsJson,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            ToCandidateParams(candidate),
            cancellationToken: ct));
    }

    public async Task<ProductCandidate?> GetProductCandidateByIdAsync(string id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<ProductCandidateRow>(new CommandDefinition(
            "SELECT * FROM ProductCandidates WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
        return row == null ? null : MapCandidate(row);
    }

    public async Task<IReadOnlyList<ProductCandidate>> GetProductCandidatesAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var sql = includeArchived
            ? "SELECT * FROM ProductCandidates ORDER BY DiscoveredAtUtc DESC, Id DESC;"
            : "SELECT * FROM ProductCandidates WHERE CandidateStatus != 'Archived' ORDER BY DiscoveredAtUtc DESC, Id DESC;";
        var rows = await conn.QueryAsync<ProductCandidateRow>(new CommandDefinition(sql, cancellationToken: ct));
        return rows.Select(MapCandidate).ToArray();
    }

    public async Task<IReadOnlyList<DiscoveryBatch>> GetRecentDiscoveryBatchesAsync(int limit = 20, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<DiscoveryBatchRow>(new CommandDefinition(
            "SELECT * FROM DiscoveryBatches ORDER BY CreatedUtc DESC LIMIT @Limit;",
            new { Limit = Math.Clamp(limit, 1, 100) },
            cancellationToken: ct));
        return rows.Select(r => new DiscoveryBatch(
            r.Id,
            r.ProviderId,
            Enum.TryParse<DiscoverySourceKind>(r.SourceKind, out var sk) ? sk : DiscoverySourceKind.ManualUrl,
            r.SourceReference,
            r.TotalRows,
            r.ValidRows,
            r.DuplicateRows,
            r.InvalidRows,
            DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture))).ToArray();
    }

    public async Task PromoteCandidatesTransactionAsync(
        IReadOnlyList<CandidatePromotionEntry> entries,
        CancellationToken ct = default)
    {
        if (entries.Count == 0) return;

        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            const string insertProductSql = """
                INSERT INTO Products (
                    Id, ProductKey, Marketplace, SourceUrl, Title, Category, ImageUrl, MetadataStatus, Notes,
                    Description, CurrentPriceVnd, OriginalPriceVnd, ShopName, Specifications, LocalImagePathsJson,
                    MetadataSource, LastVerifiedUtc, IsArchived, CreatedUtc, UpdatedUtc)
                VALUES (
                    @Id, @ProductKey, @Marketplace, @SourceUrl, @Title, @Category, @ImageUrl, @MetadataStatus, @Notes,
                    @Description, @CurrentPriceVnd, @OriginalPriceVnd, @ShopName, @Specifications, @LocalImagePathsJson,
                    @MetadataSource, @LastVerifiedUtc, @IsArchived, @CreatedUtc, @UpdatedUtc);
                """;

            const string insertLinkSql = """
                INSERT INTO AffiliateLinks (
                    Id, ProductId, ProviderName, OriginalUrl, ConvertedUrl, CommissionPercent, EstimatedCommissionVnd,
                    AttributionStatus, EligibilityStatus, ConversionMethod, VerificationStatus, LastVerifiedUtc, Notes,
                    IsArchived, CreatedUtc, UpdatedUtc)
                VALUES (
                    @Id, @ProductId, @ProviderName, @OriginalUrl, @ConvertedUrl, @CommissionPercent, @EstimatedCommissionVnd,
                    @AttributionStatus, @EligibilityStatus, @ConversionMethod, @VerificationStatus, @LastVerifiedUtc, @Notes,
                    @IsArchived, @CreatedUtc, @UpdatedUtc);
                """;

            const string updateCandidateSql = """
                UPDATE ProductCandidates SET
                    CandidateStatus = @CandidateStatus,
                    ImportedProductId = @ImportedProductId,
                    ValidationWarningsJson = @ValidationWarningsJson,
                    UpdatedUtc = @UpdatedUtc
                WHERE Id = @Id;
                """;

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                var p = entry.NewProduct;
                await conn.ExecuteAsync(new CommandDefinition(
                    insertProductSql,
                    new
                    {
                        p.Id,
                        p.ProductKey,
                        p.Marketplace,
                        p.SourceUrl,
                        p.Title,
                        p.Category,
                        p.ImageUrl,
                        MetadataStatus = p.MetadataStatus.ToString(),
                        p.Notes,
                        p.Description,
                        CurrentPriceVnd = FormatDecimal(p.CurrentPriceVnd),
                        OriginalPriceVnd = FormatDecimal(p.OriginalPriceVnd),
                        p.ShopName,
                        p.Specifications,
                        LocalImagePathsJson = p.LocalImagePaths is { Count: > 0 } ? JsonSerializer.Serialize(p.LocalImagePaths) : null,
                        p.MetadataSource,
                        LastVerifiedUtc = FormatUtc(p.LastVerifiedUtc),
                        IsArchived = p.IsArchived ? 1 : 0,
                        CreatedUtc = p.CreatedUtc.ToString("O"),
                        UpdatedUtc = p.UpdatedUtc.ToString("O")
                    },
                    transaction: tx,
                    cancellationToken: ct));

                if (entry.OptionalAffiliateLink is { } link)
                {
                    await conn.ExecuteAsync(new CommandDefinition(
                        insertLinkSql,
                        new
                        {
                            link.Id,
                            link.ProductId,
                            link.ProviderName,
                            link.OriginalUrl,
                            link.ConvertedUrl,
                            CommissionPercent = FormatDecimal(link.CommissionPercent),
                            EstimatedCommissionVnd = FormatDecimal(link.EstimatedCommissionVnd),
                            AttributionStatus = link.AttributionStatus.ToString(),
                            EligibilityStatus = link.EligibilityStatus.ToString(),
                            ConversionMethod = link.ConversionMethod.ToString(),
                            VerificationStatus = link.VerificationStatus.ToString(),
                            LastVerifiedUtc = FormatUtc(link.LastVerifiedUtc),
                            link.Notes,
                            IsArchived = link.IsArchived ? 1 : 0,
                            CreatedUtc = link.CreatedUtc.ToString("O"),
                            UpdatedUtc = link.UpdatedUtc.ToString("O")
                        },
                        transaction: tx,
                        cancellationToken: ct));
                }

                await conn.ExecuteAsync(new CommandDefinition(
                    updateCandidateSql,
                    new
                    {
                        entry.UpdatedCandidate.Id,
                        CandidateStatus = entry.UpdatedCandidate.CandidateStatus.ToString(),
                        entry.UpdatedCandidate.ImportedProductId,
                        ValidationWarningsJson = SerializeStringList(entry.UpdatedCandidate.ValidationWarnings),
                        UpdatedUtc = entry.UpdatedCandidate.UpdatedUtc.ToString("O")
                    },
                    transaction: tx,
                    cancellationToken: ct));
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task UpsertOpportunityAsync(Opportunity opportunity, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO Opportunities (Id, SourceType, SourceExternalId, PromptSummary, Intent, MatchedProductId, Status, CreatedUtc, UpdatedUtc)
            VALUES (@Id, @SourceType, @SourceExternalId, @PromptSummary, @Intent, @MatchedProductId, @Status, @CreatedUtc, @UpdatedUtc)
            ON CONFLICT(Id) DO UPDATE SET
                PromptSummary = excluded.PromptSummary,
                Intent = excluded.Intent,
                MatchedProductId = excluded.MatchedProductId,
                Status = excluded.Status,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                opportunity.Id,
                SourceType = opportunity.SourceType.ToString(),
                opportunity.SourceExternalId,
                opportunity.PromptSummary,
                Intent = opportunity.Intent.ToString(),
                opportunity.MatchedProductId,
                Status = opportunity.Status.ToString(),
                CreatedUtc = opportunity.CreatedUtc.ToString("O"),
                UpdatedUtc = opportunity.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<Opportunity>> GetOpportunitiesAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<OpportunityRow>(new CommandDefinition(
            "SELECT * FROM Opportunities ORDER BY CreatedUtc DESC;", cancellationToken: ct));
        return rows.Select(r => new Opportunity(
            r.Id, Enum.Parse<OpportunitySourceType>(r.SourceType), r.SourceExternalId, r.PromptSummary,
            Enum.Parse<OpportunityIntent>(r.Intent), r.MatchedProductId, Enum.Parse<OpportunityStatus>(r.Status),
            DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture))).ToArray();
    }

    public async Task UpsertReplyDraftAsync(ReplyDraft replyDraft, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO ReplyDrafts (Id, OpportunityId, ProductId, Channel, ReplyText, DisclosureText, ContentDigestSha256, ReviewStatus, ReviewedUtc, CreatedUtc, UpdatedUtc)
            VALUES (@Id, @OpportunityId, @ProductId, @Channel, @ReplyText, @DisclosureText, @ContentDigestSha256, @ReviewStatus, @ReviewedUtc, @CreatedUtc, @UpdatedUtc)
            ON CONFLICT(Id) DO UPDATE SET
                ProductId = excluded.ProductId,
                ReplyText = excluded.ReplyText,
                DisclosureText = excluded.DisclosureText,
                ContentDigestSha256 = excluded.ContentDigestSha256,
                ReviewStatus = excluded.ReviewStatus,
                ReviewedUtc = excluded.ReviewedUtc,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                replyDraft.Id,
                replyDraft.OpportunityId,
                replyDraft.ProductId,
                Channel = replyDraft.Channel.ToString(),
                replyDraft.ReplyText,
                replyDraft.DisclosureText,
                replyDraft.ContentDigestSha256,
                ReviewStatus = replyDraft.ReviewStatus.ToString(),
                ReviewedUtc = FormatUtc(replyDraft.ReviewedUtc),
                CreatedUtc = replyDraft.CreatedUtc.ToString("O"),
                UpdatedUtc = replyDraft.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ReplyDraft>> GetReplyDraftsByOpportunityAsync(string opportunityId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<ReplyDraftRow>(new CommandDefinition(
            "SELECT * FROM ReplyDrafts WHERE OpportunityId = @OpportunityId ORDER BY CreatedUtc DESC;",
            new { OpportunityId = opportunityId },
            cancellationToken: ct));
        return rows.Select(r => new ReplyDraft(
            r.Id, r.OpportunityId, r.ProductId, Enum.Parse<SocialChannel>(r.Channel),
            r.ReplyText, r.DisclosureText, r.ContentDigestSha256, Enum.Parse<ReviewStatus>(r.ReviewStatus),
            ParseUtc(r.ReviewedUtc),
            DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture))).ToArray();
    }

    public async Task<PublishingReceipt?> GetPublishingReceiptByKeyAsync(string deduplicationKey, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<PublishingReceiptRow>(new CommandDefinition(
            "SELECT * FROM PublishingReceipts WHERE DeduplicationKey = @Key;",
            new { Key = deduplicationKey },
            cancellationToken: ct));
        return row == null ? null : MapReceipt(row);
    }

    public async Task UpsertPublishingReceiptAsync(PublishingReceipt receipt, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO PublishingReceipts (Id, DeduplicationKey, Channel, TargetId, ContentDraftId, ReplyDraftId, Status, RemotePostId, IsDryRun, AttemptedUtc, UpdatedUtc)
            VALUES (@Id, @DeduplicationKey, @Channel, @TargetId, @ContentDraftId, @ReplyDraftId, @Status, @RemotePostId, @IsDryRun, @AttemptedUtc, @UpdatedUtc)
            ON CONFLICT(DeduplicationKey) DO UPDATE SET
                Status = excluded.Status,
                RemotePostId = excluded.RemotePostId,
                IsDryRun = excluded.IsDryRun,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                receipt.Id,
                receipt.DeduplicationKey,
                Channel = receipt.Channel.ToString(),
                receipt.TargetId,
                receipt.ContentDraftId,
                receipt.ReplyDraftId,
                Status = receipt.Status.ToString(),
                receipt.RemotePostId,
                IsDryRun = receipt.IsDryRun ? 1 : 0,
                AttemptedUtc = receipt.AttemptedUtc.ToString("O"),
                UpdatedUtc = receipt.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<PublishingReceipt>> GetPublishingReceiptsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<PublishingReceiptRow>(new CommandDefinition(
            "SELECT * FROM PublishingReceipts ORDER BY AttemptedUtc DESC;", cancellationToken: ct));
        return rows.Select(MapReceipt).ToArray();
    }

    public async Task UpsertAiUsageAsync(AiUsageRecord usage, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO AIUsages (Id, ProviderName, ModelId, PacificDate, HttpRequests, GenerationCalls, CacheHits, InputTokens, OutputTokens, ThoughtTokens, TotalTokens, ReservedTokens, IsExhausted, RetryAfterUtc, UpdatedUtc)
            VALUES (@Id, @ProviderName, @ModelId, @PacificDate, @HttpRequests, @GenerationCalls, @CacheHits, @InputTokens, @OutputTokens, @ThoughtTokens, @TotalTokens, @ReservedTokens, @IsExhausted, @RetryAfterUtc, @UpdatedUtc)
            ON CONFLICT(ProviderName, PacificDate) DO UPDATE SET
                ModelId = excluded.ModelId,
                HttpRequests = excluded.HttpRequests,
                GenerationCalls = excluded.GenerationCalls,
                CacheHits = excluded.CacheHits,
                InputTokens = excluded.InputTokens,
                OutputTokens = excluded.OutputTokens,
                ThoughtTokens = excluded.ThoughtTokens,
                TotalTokens = excluded.TotalTokens,
                ReservedTokens = excluded.ReservedTokens,
                IsExhausted = excluded.IsExhausted,
                RetryAfterUtc = excluded.RetryAfterUtc,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new
            {
                usage.Id,
                usage.ProviderName,
                usage.ModelId,
                usage.PacificDate,
                usage.HttpRequests,
                usage.GenerationCalls,
                usage.CacheHits,
                usage.InputTokens,
                usage.OutputTokens,
                usage.ThoughtTokens,
                usage.TotalTokens,
                usage.ReservedTokens,
                IsExhausted = usage.IsExhausted ? 1 : 0,
                RetryAfterUtc = FormatUtc(usage.RetryAfterUtc),
                UpdatedUtc = usage.UpdatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<AiUsageRecord?> GetAiUsageAsync(string providerName, string pacificDate, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<AiUsageRow>(new CommandDefinition(
            "SELECT * FROM AIUsages WHERE ProviderName = @ProviderName AND PacificDate = @PacificDate;",
            new { ProviderName = providerName, PacificDate = pacificDate },
            cancellationToken: ct));
        if (row == null) return null;
        return new AiUsageRecord(
            row.Id, row.ProviderName, row.ModelId, row.PacificDate,
            row.HttpRequests, row.GenerationCalls, row.CacheHits,
            row.InputTokens, row.OutputTokens, row.ThoughtTokens, row.TotalTokens, row.ReservedTokens,
            row.IsExhausted != 0, ParseUtc(row.RetryAfterUtc),
            DateTimeOffset.Parse(row.UpdatedUtc, CultureInfo.InvariantCulture));
    }

    public async Task InsertActivityLogAsync(ActivityLogEntry entry, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO ActivityLogs (Id, EventId, CorrelationId, Level, Category, Message, Status, CreatedUtc)
            VALUES (@Id, @EventId, @CorrelationId, @Level, @Category, @Message, @Status, @CreatedUtc);
            """,
            new
            {
                entry.Id,
                entry.EventId,
                entry.CorrelationId,
                entry.Level,
                entry.Category,
                Message = redactor.Redact(entry.Message),
                entry.Status,
                CreatedUtc = entry.CreatedUtc.ToString("O")
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ActivityLogEntry>> GetRecentActivityLogsAsync(int limit = 25, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<ActivityLogRow>(new CommandDefinition(
            "SELECT * FROM ActivityLogs ORDER BY CreatedUtc DESC LIMIT @Limit;",
            new { Limit = Math.Clamp(limit, 1, 200) },
            cancellationToken: ct));
        return rows.Select(r => new ActivityLogEntry(
            r.Id, r.EventId, r.CorrelationId, r.Level, r.Category, r.Message, r.Status,
            DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture))).ToArray();
    }

    public async Task SetSettingAsync(string key, string? value, DateTimeOffset updatedUtc, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO AppSettings (Key, Value, UpdatedUtc)
            VALUES (@Key, @Value, @UpdatedUtc)
            ON CONFLICT(Key) DO UPDATE SET
                Value = excluded.Value,
                UpdatedUtc = excluded.UpdatedUtc;
            """,
            new { Key = key, Value = value, UpdatedUtc = updatedUtc.ToString("O") },
            cancellationToken: ct));
    }

    public async Task<string?> GetSettingAsync(string key, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT Value FROM AppSettings WHERE Key = @Key;",
            new { Key = key },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyDictionary<string, string?>> GetAllSettingsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var rows = await conn.QueryAsync<(string Key, string? Value)>(new CommandDefinition(
            "SELECT Key, Value FROM AppSettings ORDER BY Key;", cancellationToken: ct));
        return rows.ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal);
    }

    public async Task<DatabaseSummary> GetSummaryAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        var row = await conn.QuerySingleAsync<SummaryRow>(new CommandDefinition(
            """
            SELECT
                (SELECT COUNT(*) FROM Accounts) AS Accounts,
                (SELECT COUNT(*) FROM Products) AS Products,
                (SELECT COUNT(*) FROM AffiliateLinks) AS AffiliateLinks,
                (SELECT COUNT(*) FROM ContentDrafts) AS ContentDrafts,
                (SELECT COUNT(*) FROM Opportunities) AS Opportunities,
                (SELECT COUNT(*) FROM ReplyDrafts) AS ReplyDrafts,
                (SELECT COUNT(*) FROM PublishingReceipts) AS PublishingReceipts,
                (SELECT COUNT(*) FROM AIUsages) AS AiUsageRecords,
                (SELECT COUNT(*) FROM ActivityLogs) AS ActivityLogs,
                (SELECT COUNT(*) FROM AppSettings) AS AppSettings,
                (SELECT COUNT(*) FROM SchemaMigrations) AS AppliedMigrations,
                (SELECT COUNT(*) FROM ProductCandidates) AS ProductCandidates;
            """,
            cancellationToken: ct));

        return new DatabaseSummary(
            row.Accounts, row.Products, row.AffiliateLinks, row.ContentDrafts,
            row.Opportunities, row.ReplyDrafts, row.PublishingReceipts,
            row.AiUsageRecords, row.ActivityLogs, row.AppSettings, row.AppliedMigrations,
            row.ProductCandidates);
    }

    private static Product MapProduct(ProductRow r)
    {
        IReadOnlyList<string>? localImages = null;
        if (!string.IsNullOrWhiteSpace(r.LocalImagePathsJson))
        {
            try { localImages = JsonSerializer.Deserialize<string[]>(r.LocalImagePathsJson); }
            catch (JsonException) { localImages = null; }
        }

        return new Product(
            r.Id, r.ProductKey, r.Marketplace, r.SourceUrl, r.Title, r.Category, r.ImageUrl,
            Enum.Parse<MetadataStatus>(r.MetadataStatus), r.Notes,
            DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture),
            r.Description,
            ParseDecimal(r.CurrentPriceVnd),
            ParseDecimal(r.OriginalPriceVnd),
            r.ShopName,
            r.Specifications,
            localImages,
            string.IsNullOrWhiteSpace(r.MetadataSource) ? "OperatorManual" : r.MetadataSource,
            ParseUtc(r.LastVerifiedUtc),
            r.IsArchived != 0);
    }

    private static AffiliateLink MapAffiliateLink(AffiliateLinkRow r) => new(
        r.Id, r.ProductId, r.ProviderName, r.OriginalUrl, r.ConvertedUrl,
        ParseDecimal(r.CommissionPercent), ParseDecimal(r.EstimatedCommissionVnd),
        Enum.Parse<AttributionStatus>(r.AttributionStatus),
        Enum.Parse<EligibilityStatus>(r.EligibilityStatus),
        DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture),
        Enum.TryParse<ConversionMethod>(r.ConversionMethod, out var cm) ? cm : ConversionMethod.ManualImport,
        Enum.TryParse<AffiliateVerificationStatus>(r.VerificationStatus, out var vs) ? vs : AffiliateVerificationStatus.OperatorEntered,
        ParseUtc(r.LastVerifiedUtc),
        r.Notes,
        r.IsArchived != 0);

    private static ContentDraft MapContentDraft(ContentDraftRow r) => new(
        r.Id, r.ProductId, Enum.Parse<SocialChannel>(r.Channel), r.TitleIntro, r.BodyText, r.DisclosureText,
        r.MediaKey, r.ContentDigestSha256,
        Enum.TryParse<ReviewStatus>(r.ReviewStatus, out var rs) ? rs : ReviewStatus.NeedsReview,
        r.IsDryRun != 0,
        ParseUtc(r.ReviewedUtc),
        DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture),
        r.AffiliateLinkId,
        r.ProviderName,
        r.ModelId,
        r.PromptVersion,
        Enum.TryParse<ContentType>(r.ContentType, out var ct) ? ct : ContentType.ThreadsPost,
        Enum.TryParse<ContentStyle>(r.Style, out var cs) ? cs : ContentStyle.FriendlyConversational,
        Enum.TryParse<ContentLength>(r.Length, out var cl) ? cl : ContentLength.Medium,
        r.CallToAction,
        DeserializeStringList(r.HashtagsJson),
        DeserializeStringList(r.ReferencedFactsJson),
        DeserializeStringList(r.ValidationWarningsJson),
        r.AppendedAffiliateUrl,
        Enum.TryParse<EligibilityStatus>(r.AffiliateEligibilityStatus, out var es) ? es : EligibilityStatus.Blocked,
        r.VariantIndex <= 0 ? 1 : r.VariantIndex,
        r.IsArchived != 0);

    private static string? SerializeStringList(IReadOnlyList<string>? values) =>
        values is { Count: > 0 } ? JsonSerializer.Serialize(values) : null;

    private static IReadOnlyList<string>? DeserializeStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<string[]>(json); }
        catch (JsonException) { return null; }
    }

    private static PublishingReceipt MapReceipt(PublishingReceiptRow r) => new(
        r.Id, r.DeduplicationKey, Enum.Parse<SocialChannel>(r.Channel), r.TargetId,
        r.ContentDraftId, r.ReplyDraftId, Enum.Parse<PublishingStatus>(r.Status),
        r.RemotePostId, r.IsDryRun != 0,
        DateTimeOffset.Parse(r.AttemptedUtc, CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture));

    private static ConnectionStatus ParseConnectionStatus(string value) => value switch
    {
        "NotConnected" => ConnectionStatus.NotConfigured,
        "RequiresPermission" => ConnectionStatus.PermissionRequired,
        _ => Enum.TryParse<ConnectionStatus>(value, ignoreCase: true, out var parsed)
            ? parsed
            : ConnectionStatus.NotConfigured
    };

    private static string? FormatUtc(DateTimeOffset? value) => value?.ToString("O");
    private static DateTimeOffset? ParseUtc(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    private static string? FormatDecimal(decimal? value) =>
        value?.ToString(CultureInfo.InvariantCulture);
    private static decimal? ParseDecimal(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : decimal.Parse(value, CultureInfo.InvariantCulture);

    private sealed class AccountRow
    {
        public string Id { get; set; } = "";
        public string Platform { get; set; } = "";
        public string? ExternalAccountId { get; set; }
        public string? DisplayName { get; set; }
        public string ConnectionStatus { get; set; } = "";
        public string? CredentialKey { get; set; }
        public string? TokenExpiresUtc { get; set; }
        public string? LastVerifiedUtc { get; set; }
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }

    private sealed class ProductRow
    {
        public string Id { get; set; } = "";
        public string ProductKey { get; set; } = "";
        public string Marketplace { get; set; } = "";
        public string SourceUrl { get; set; } = "";
        public string? Title { get; set; }
        public string? Category { get; set; }
        public string? ImageUrl { get; set; }
        public string MetadataStatus { get; set; } = "";
        public string? Notes { get; set; }
        public string? Description { get; set; }
        public string? CurrentPriceVnd { get; set; }
        public string? OriginalPriceVnd { get; set; }
        public string? ShopName { get; set; }
        public string? Specifications { get; set; }
        public string? LocalImagePathsJson { get; set; }
        public string? MetadataSource { get; set; }
        public string? LastVerifiedUtc { get; set; }
        public int IsArchived { get; set; }
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }

    private sealed class AffiliateLinkRow
    {
        public string Id { get; set; } = "";
        public string ProductId { get; set; } = "";
        public string ProviderName { get; set; } = "";
        public string OriginalUrl { get; set; } = "";
        public string? ConvertedUrl { get; set; }
        public string? CommissionPercent { get; set; }
        public string? EstimatedCommissionVnd { get; set; }
        public string AttributionStatus { get; set; } = "";
        public string EligibilityStatus { get; set; } = "";
        public string? ConversionMethod { get; set; }
        public string? VerificationStatus { get; set; }
        public string? LastVerifiedUtc { get; set; }
        public string? Notes { get; set; }
        public int IsArchived { get; set; }
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }

    private sealed class ContentDraftRow
    {
        public string Id { get; set; } = "";
        public string ProductId { get; set; } = "";
        public string Channel { get; set; } = "";
        public string? TitleIntro { get; set; }
        public string BodyText { get; set; } = "";
        public string DisclosureText { get; set; } = "";
        public string? MediaKey { get; set; }
        public string ContentDigestSha256 { get; set; } = "";
        public string ReviewStatus { get; set; } = "";
        public int IsDryRun { get; set; }
        public string? ReviewedUtc { get; set; }
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
        public string? AffiliateLinkId { get; set; }
        public string? ProviderName { get; set; }
        public string? ModelId { get; set; }
        public string? PromptVersion { get; set; }
        public string? ContentType { get; set; }
        public string? Style { get; set; }
        public string? Length { get; set; }
        public string? CallToAction { get; set; }
        public string? HashtagsJson { get; set; }
        public string? ReferencedFactsJson { get; set; }
        public string? ValidationWarningsJson { get; set; }
        public string? AppendedAffiliateUrl { get; set; }
        public string? AffiliateEligibilityStatus { get; set; }
        public int VariantIndex { get; set; } = 1;
        public int IsArchived { get; set; }
    }

    private sealed class OpportunityRow
    {
        public string Id { get; set; } = "";
        public string SourceType { get; set; } = "";
        public string? SourceExternalId { get; set; }
        public string PromptSummary { get; set; } = "";
        public string Intent { get; set; } = "";
        public string? MatchedProductId { get; set; }
        public string Status { get; set; } = "";
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }

    private sealed class ReplyDraftRow
    {
        public string Id { get; set; } = "";
        public string OpportunityId { get; set; } = "";
        public string? ProductId { get; set; }
        public string Channel { get; set; } = "";
        public string ReplyText { get; set; } = "";
        public string DisclosureText { get; set; } = "";
        public string ContentDigestSha256 { get; set; } = "";
        public string ReviewStatus { get; set; } = "";
        public string? ReviewedUtc { get; set; }
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
        public string? AffiliateLinkId { get; set; }
        public string? ProviderName { get; set; }
        public string? ModelId { get; set; }
        public string? PromptVersion { get; set; }
        public string? ContentType { get; set; }
        public string? Style { get; set; }
        public string? Length { get; set; }
        public string? CallToAction { get; set; }
        public string? HashtagsJson { get; set; }
        public string? ReferencedFactsJson { get; set; }
        public string? ValidationWarningsJson { get; set; }
        public string? AppendedAffiliateUrl { get; set; }
        public string? AffiliateEligibilityStatus { get; set; }
        public int VariantIndex { get; set; } = 1;
        public int IsArchived { get; set; }
    }

    private sealed class PublishingReceiptRow
    {
        public string Id { get; set; } = "";
        public string DeduplicationKey { get; set; } = "";
        public string Channel { get; set; } = "";
        public string TargetId { get; set; } = "";
        public string? ContentDraftId { get; set; }
        public string? ReplyDraftId { get; set; }
        public string Status { get; set; } = "";
        public string? RemotePostId { get; set; }
        public int IsDryRun { get; set; }
        public string AttemptedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }

    private sealed class AiUsageRow
    {
        public string Id { get; set; } = "";
        public string ProviderName { get; set; } = "";
        public string ModelId { get; set; } = "";
        public string PacificDate { get; set; } = "";
        public int HttpRequests { get; set; }
        public int GenerationCalls { get; set; }
        public int CacheHits { get; set; }
        public long InputTokens { get; set; }
        public long OutputTokens { get; set; }
        public long ThoughtTokens { get; set; }
        public long TotalTokens { get; set; }
        public long ReservedTokens { get; set; }
        public int IsExhausted { get; set; }
        public string? RetryAfterUtc { get; set; }
        public string UpdatedUtc { get; set; } = "";
    }

    private sealed class ActivityLogRow
    {
        public string Id { get; set; } = "";
        public string EventId { get; set; } = "";
        public string? CorrelationId { get; set; }
        public string Level { get; set; } = "";
        public string Category { get; set; } = "";
        public string Message { get; set; } = "";
        public string? Status { get; set; }
        public string CreatedUtc { get; set; } = "";
    }

    private static object ToCandidateParams(ProductCandidate c) => new
    {
        c.Id,
        c.BatchId,
        c.Marketplace,
        c.OriginalUrl,
        c.CanonicalProductKey,
        c.ProductTitle,
        c.Description,
        c.Category,
        CurrentPriceVnd = FormatDecimal(c.CurrentPriceVnd),
        OriginalPriceVnd = FormatDecimal(c.OriginalPriceVnd),
        c.ShopName,
        c.Specifications,
        c.ImageReference,
        c.AffiliateUrl,
        CommissionRate = FormatDecimal(c.CommissionRate),
        EstimatedCommissionVnd = FormatDecimal(c.EstimatedCommissionVnd),
        c.SourceProvider,
        c.SourceReference,
        MetadataVerificationStatus = c.MetadataVerificationStatus.ToString(),
        DiscoveredAtUtc = c.DiscoveredAtUtc.ToString("O"),
        LastVerifiedAtUtc = FormatUtc(c.LastVerifiedAtUtc),
        CandidateStatus = c.CandidateStatus.ToString(),
        c.DuplicateProductId,
        c.DuplicateCandidateId,
        c.ImportedProductId,
        ValidationWarningsJson = SerializeStringList(c.ValidationWarnings),
        CreatedUtc = c.CreatedUtc.ToString("O"),
        UpdatedUtc = c.UpdatedUtc.ToString("O")
    };

    private static ProductCandidate MapCandidate(ProductCandidateRow r) => new(
        r.Id,
        r.BatchId,
        r.Marketplace,
        r.OriginalUrl,
        r.CanonicalProductKey,
        r.ProductTitle,
        r.Description,
        r.Category,
        ParseDecimal(r.CurrentPriceVnd),
        ParseDecimal(r.OriginalPriceVnd),
        r.ShopName,
        r.Specifications,
        r.ImageReference,
        r.AffiliateUrl,
        ParseDecimal(r.CommissionRate),
        ParseDecimal(r.EstimatedCommissionVnd),
        r.SourceProvider,
        r.SourceReference,
        Enum.TryParse<MetadataStatus>(r.MetadataVerificationStatus, out var ms) ? ms : MetadataStatus.Unverified,
        DateTimeOffset.Parse(r.DiscoveredAtUtc, CultureInfo.InvariantCulture),
        ParseUtc(r.LastVerifiedAtUtc),
        Enum.TryParse<CandidateStatus>(r.CandidateStatus, out var cs) ? cs : CandidateStatus.New,
        r.DuplicateProductId,
        r.DuplicateCandidateId,
        r.ImportedProductId,
        DeserializeStringList(r.ValidationWarningsJson),
        DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(r.UpdatedUtc, CultureInfo.InvariantCulture));

    private sealed class SummaryRow
    {
        public int Accounts { get; set; }
        public int Products { get; set; }
        public int AffiliateLinks { get; set; }
        public int ContentDrafts { get; set; }
        public int Opportunities { get; set; }
        public int ReplyDrafts { get; set; }
        public int PublishingReceipts { get; set; }
        public int AiUsageRecords { get; set; }
        public int ActivityLogs { get; set; }
        public int AppSettings { get; set; }
        public int AppliedMigrations { get; set; }
        public int ProductCandidates { get; set; }
    }

    private sealed class DiscoveryBatchRow
    {
        public string Id { get; set; } = "";
        public string ProviderId { get; set; } = "";
        public string SourceKind { get; set; } = "";
        public string? SourceReference { get; set; }
        public int TotalRows { get; set; }
        public int ValidRows { get; set; }
        public int DuplicateRows { get; set; }
        public int InvalidRows { get; set; }
        public string CreatedUtc { get; set; } = "";
    }

    private sealed class ProductCandidateRow
    {
        public string Id { get; set; } = "";
        public string? BatchId { get; set; }
        public string Marketplace { get; set; } = "";
        public string OriginalUrl { get; set; } = "";
        public string CanonicalProductKey { get; set; } = "";
        public string? ProductTitle { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string? CurrentPriceVnd { get; set; }
        public string? OriginalPriceVnd { get; set; }
        public string? ShopName { get; set; }
        public string? Specifications { get; set; }
        public string? ImageReference { get; set; }
        public string? AffiliateUrl { get; set; }
        public string? CommissionRate { get; set; }
        public string? EstimatedCommissionVnd { get; set; }
        public string SourceProvider { get; set; } = "";
        public string? SourceReference { get; set; }
        public string MetadataVerificationStatus { get; set; } = "";
        public string DiscoveredAtUtc { get; set; } = "";
        public string? LastVerifiedAtUtc { get; set; }
        public string CandidateStatus { get; set; } = "";
        public string? DuplicateProductId { get; set; }
        public string? DuplicateCandidateId { get; set; }
        public string? ImportedProductId { get; set; }
        public string? ValidationWarningsJson { get; set; }
        public string CreatedUtc { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }
}
