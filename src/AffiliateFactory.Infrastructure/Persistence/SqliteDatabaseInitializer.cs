using AffiliateFactory.Core.Contracts;
using Dapper;
using Microsoft.Data.Sqlite;

namespace AffiliateFactory.Infrastructure.Persistence;

public sealed record SqlMigration(string Version, string Name, string UpSql);

public sealed class SqliteConnectionFactory(string databasePath)
{
    public string DatabasePath => databasePath;

    public SqliteConnection CreateConnection()
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
            ForeignKeys = true
        };
        return new SqliteConnection(builder.ConnectionString);
    }
}

public sealed class SqliteDatabaseInitializer(SqliteConnectionFactory connectionFactory, TimeProvider clock)
    : IDatabaseInitializer
{
    private static readonly SqlMigration[] Migrations =
    [
        new(
            "001",
            "InitialSchema",
            """
            CREATE TABLE IF NOT EXISTS Accounts (
                Id TEXT PRIMARY KEY NOT NULL,
                Platform TEXT NOT NULL,
                ExternalAccountId TEXT NULL,
                DisplayName TEXT NULL,
                ConnectionStatus TEXT NOT NULL,
                CredentialKey TEXT NULL,
                TokenExpiresUtc TEXT NULL,
                LastVerifiedUtc TEXT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Accounts_Platform ON Accounts(Platform);
            CREATE UNIQUE INDEX IF NOT EXISTS UX_Accounts_Platform_ExternalId
                ON Accounts(Platform, ExternalAccountId)
                WHERE ExternalAccountId IS NOT NULL;

            CREATE TABLE IF NOT EXISTS Products (
                Id TEXT PRIMARY KEY NOT NULL,
                ProductKey TEXT NOT NULL UNIQUE,
                Marketplace TEXT NOT NULL,
                SourceUrl TEXT NOT NULL UNIQUE,
                Title TEXT NULL,
                Category TEXT NULL,
                ImageUrl TEXT NULL,
                MetadataStatus TEXT NOT NULL,
                Notes TEXT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Products_Marketplace ON Products(Marketplace);
            CREATE INDEX IF NOT EXISTS IX_Products_MetadataStatus ON Products(MetadataStatus);

            CREATE TABLE IF NOT EXISTS AffiliateLinks (
                Id TEXT PRIMARY KEY NOT NULL,
                ProductId TEXT NOT NULL,
                ProviderName TEXT NOT NULL,
                OriginalUrl TEXT NOT NULL,
                ConvertedUrl TEXT NULL,
                CommissionPercent TEXT NULL,
                EstimatedCommissionVnd TEXT NULL,
                AttributionStatus TEXT NOT NULL,
                EligibilityStatus TEXT NOT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL,
                FOREIGN KEY (ProductId) REFERENCES Products(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_AffiliateLinks_ProductId ON AffiliateLinks(ProductId);
            CREATE UNIQUE INDEX IF NOT EXISTS UX_AffiliateLinks_Product_Provider_Converted
                ON AffiliateLinks(ProductId, ProviderName, ConvertedUrl)
                WHERE ConvertedUrl IS NOT NULL;

            CREATE TABLE IF NOT EXISTS ContentDrafts (
                Id TEXT PRIMARY KEY NOT NULL,
                ProductId TEXT NOT NULL,
                Channel TEXT NOT NULL,
                TitleIntro TEXT NULL,
                BodyText TEXT NOT NULL,
                DisclosureText TEXT NOT NULL,
                MediaKey TEXT NULL,
                ContentDigestSha256 TEXT NOT NULL,
                ReviewStatus TEXT NOT NULL,
                IsDryRun INTEGER NOT NULL DEFAULT 1,
                ReviewedUtc TEXT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL,
                FOREIGN KEY (ProductId) REFERENCES Products(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_ContentDrafts_Product_Channel ON ContentDrafts(ProductId, Channel);
            CREATE INDEX IF NOT EXISTS IX_ContentDrafts_ReviewStatus ON ContentDrafts(ReviewStatus);
            CREATE INDEX IF NOT EXISTS IX_ContentDrafts_Digest ON ContentDrafts(ContentDigestSha256);

            CREATE TABLE IF NOT EXISTS Opportunities (
                Id TEXT PRIMARY KEY NOT NULL,
                SourceType TEXT NOT NULL,
                SourceExternalId TEXT NULL,
                PromptSummary TEXT NOT NULL,
                Intent TEXT NOT NULL,
                MatchedProductId TEXT NULL,
                Status TEXT NOT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL,
                FOREIGN KEY (MatchedProductId) REFERENCES Products(Id) ON DELETE SET NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS UX_Opportunities_Source_ExternalId
                ON Opportunities(SourceType, SourceExternalId)
                WHERE SourceExternalId IS NOT NULL;
            CREATE INDEX IF NOT EXISTS IX_Opportunities_Status ON Opportunities(Status);

            CREATE TABLE IF NOT EXISTS ReplyDrafts (
                Id TEXT PRIMARY KEY NOT NULL,
                OpportunityId TEXT NOT NULL,
                ProductId TEXT NULL,
                Channel TEXT NOT NULL,
                ReplyText TEXT NOT NULL,
                DisclosureText TEXT NOT NULL,
                ContentDigestSha256 TEXT NOT NULL,
                ReviewStatus TEXT NOT NULL,
                ReviewedUtc TEXT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL,
                FOREIGN KEY (OpportunityId) REFERENCES Opportunities(Id) ON DELETE CASCADE,
                FOREIGN KEY (ProductId) REFERENCES Products(Id) ON DELETE SET NULL
            );
            CREATE INDEX IF NOT EXISTS IX_ReplyDrafts_OpportunityId ON ReplyDrafts(OpportunityId);
            CREATE INDEX IF NOT EXISTS IX_ReplyDrafts_ReviewStatus ON ReplyDrafts(ReviewStatus);

            CREATE TABLE IF NOT EXISTS PublishingReceipts (
                Id TEXT PRIMARY KEY NOT NULL,
                DeduplicationKey TEXT NOT NULL UNIQUE,
                Channel TEXT NOT NULL,
                TargetId TEXT NOT NULL,
                ContentDraftId TEXT NULL,
                ReplyDraftId TEXT NULL,
                Status TEXT NOT NULL,
                RemotePostId TEXT NULL,
                IsDryRun INTEGER NOT NULL DEFAULT 1,
                AttemptedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL,
                FOREIGN KEY (ContentDraftId) REFERENCES ContentDrafts(Id) ON DELETE SET NULL,
                FOREIGN KEY (ReplyDraftId) REFERENCES ReplyDrafts(Id) ON DELETE SET NULL
            );
            CREATE INDEX IF NOT EXISTS IX_PublishingReceipts_Channel_Status ON PublishingReceipts(Channel, Status);

            CREATE TABLE IF NOT EXISTS AIUsages (
                Id TEXT PRIMARY KEY NOT NULL,
                ProviderName TEXT NOT NULL,
                ModelId TEXT NOT NULL,
                PacificDate TEXT NOT NULL,
                HttpRequests INTEGER NOT NULL DEFAULT 0,
                GenerationCalls INTEGER NOT NULL DEFAULT 0,
                CacheHits INTEGER NOT NULL DEFAULT 0,
                InputTokens INTEGER NOT NULL DEFAULT 0,
                OutputTokens INTEGER NOT NULL DEFAULT 0,
                ThoughtTokens INTEGER NOT NULL DEFAULT 0,
                TotalTokens INTEGER NOT NULL DEFAULT 0,
                ReservedTokens INTEGER NOT NULL DEFAULT 0,
                IsExhausted INTEGER NOT NULL DEFAULT 0,
                RetryAfterUtc TEXT NULL,
                UpdatedUtc TEXT NOT NULL,
                UNIQUE (ProviderName, PacificDate)
            );
            CREATE INDEX IF NOT EXISTS IX_AIUsages_Date ON AIUsages(PacificDate);

            CREATE TABLE IF NOT EXISTS ActivityLogs (
                Id TEXT PRIMARY KEY NOT NULL,
                EventId TEXT NOT NULL,
                CorrelationId TEXT NULL,
                Level TEXT NOT NULL,
                Category TEXT NOT NULL,
                Message TEXT NOT NULL,
                Status TEXT NULL,
                CreatedUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_ActivityLogs_CreatedUtc ON ActivityLogs(CreatedUtc DESC);
            CREATE INDEX IF NOT EXISTS IX_ActivityLogs_CorrelationId ON ActivityLogs(CorrelationId);
            CREATE INDEX IF NOT EXISTS IX_ActivityLogs_Level ON ActivityLogs(Level);

            CREATE TABLE IF NOT EXISTS AppSettings (
                Key TEXT PRIMARY KEY NOT NULL,
                Value TEXT NULL,
                UpdatedUtc TEXT NOT NULL
            );
            """),
        new(
            "002",
            "ProductCatalogAndAffiliateLinks",
            """
            ALTER TABLE Products ADD COLUMN Description TEXT NULL;
            ALTER TABLE Products ADD COLUMN CurrentPriceVnd TEXT NULL;
            ALTER TABLE Products ADD COLUMN OriginalPriceVnd TEXT NULL;
            ALTER TABLE Products ADD COLUMN ShopName TEXT NULL;
            ALTER TABLE Products ADD COLUMN Specifications TEXT NULL;
            ALTER TABLE Products ADD COLUMN LocalImagePathsJson TEXT NULL;
            ALTER TABLE Products ADD COLUMN MetadataSource TEXT NOT NULL DEFAULT 'OperatorManual';
            ALTER TABLE Products ADD COLUMN LastVerifiedUtc TEXT NULL;
            ALTER TABLE Products ADD COLUMN IsArchived INTEGER NOT NULL DEFAULT 0;
            CREATE INDEX IF NOT EXISTS IX_Products_IsArchived_Category ON Products(IsArchived, Category);

            ALTER TABLE AffiliateLinks ADD COLUMN ConversionMethod TEXT NOT NULL DEFAULT 'ManualImport';
            ALTER TABLE AffiliateLinks ADD COLUMN VerificationStatus TEXT NOT NULL DEFAULT 'OperatorEntered';
            ALTER TABLE AffiliateLinks ADD COLUMN LastVerifiedUtc TEXT NULL;
            ALTER TABLE AffiliateLinks ADD COLUMN Notes TEXT NULL;
            ALTER TABLE AffiliateLinks ADD COLUMN IsArchived INTEGER NOT NULL DEFAULT 0;
            CREATE INDEX IF NOT EXISTS IX_AffiliateLinks_IsArchived ON AffiliateLinks(IsArchived);
            """),
        new(
            "003",
            "ContentStudioDrafts",
            """
            ALTER TABLE ContentDrafts ADD COLUMN AffiliateLinkId TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN ProviderName TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN ModelId TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN PromptVersion TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN ContentType TEXT NOT NULL DEFAULT 'ThreadsPost';
            ALTER TABLE ContentDrafts ADD COLUMN Style TEXT NOT NULL DEFAULT 'FriendlyConversational';
            ALTER TABLE ContentDrafts ADD COLUMN Length TEXT NOT NULL DEFAULT 'Medium';
            ALTER TABLE ContentDrafts ADD COLUMN CallToAction TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN HashtagsJson TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN ReferencedFactsJson TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN ValidationWarningsJson TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN AppendedAffiliateUrl TEXT NULL;
            ALTER TABLE ContentDrafts ADD COLUMN AffiliateEligibilityStatus TEXT NOT NULL DEFAULT 'Blocked';
            ALTER TABLE ContentDrafts ADD COLUMN VariantIndex INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE ContentDrafts ADD COLUMN IsArchived INTEGER NOT NULL DEFAULT 0;
            CREATE INDEX IF NOT EXISTS IX_ContentDrafts_IsArchived ON ContentDrafts(IsArchived);
            CREATE INDEX IF NOT EXISTS IX_ContentDrafts_AffiliateLinkId ON ContentDrafts(AffiliateLinkId);
            """),
        new(
            "004",
            "ProductDiscovery",
            """
            CREATE TABLE IF NOT EXISTS DiscoveryBatches (
                Id TEXT PRIMARY KEY NOT NULL,
                ProviderId TEXT NOT NULL,
                SourceKind TEXT NOT NULL,
                SourceReference TEXT NULL,
                TotalRows INTEGER NOT NULL DEFAULT 0,
                ValidRows INTEGER NOT NULL DEFAULT 0,
                DuplicateRows INTEGER NOT NULL DEFAULT 0,
                InvalidRows INTEGER NOT NULL DEFAULT 0,
                CreatedUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_DiscoveryBatches_CreatedUtc ON DiscoveryBatches(CreatedUtc DESC);

            CREATE TABLE IF NOT EXISTS ProductCandidates (
                Id TEXT PRIMARY KEY NOT NULL,
                BatchId TEXT NULL,
                Marketplace TEXT NOT NULL,
                OriginalUrl TEXT NOT NULL,
                CanonicalProductKey TEXT NOT NULL,
                ProductTitle TEXT NULL,
                Description TEXT NULL,
                Category TEXT NULL,
                CurrentPriceVnd TEXT NULL,
                OriginalPriceVnd TEXT NULL,
                ShopName TEXT NULL,
                Specifications TEXT NULL,
                ImageReference TEXT NULL,
                AffiliateUrl TEXT NULL,
                CommissionRate TEXT NULL,
                EstimatedCommissionVnd TEXT NULL,
                SourceProvider TEXT NOT NULL,
                SourceReference TEXT NULL,
                MetadataVerificationStatus TEXT NOT NULL DEFAULT 'Unverified',
                DiscoveredAtUtc TEXT NOT NULL,
                LastVerifiedAtUtc TEXT NULL,
                CandidateStatus TEXT NOT NULL,
                DuplicateProductId TEXT NULL,
                DuplicateCandidateId TEXT NULL,
                ImportedProductId TEXT NULL,
                ValidationWarningsJson TEXT NULL,
                CreatedUtc TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL,
                FOREIGN KEY (BatchId) REFERENCES DiscoveryBatches(Id) ON DELETE SET NULL,
                FOREIGN KEY (DuplicateProductId) REFERENCES Products(Id) ON DELETE SET NULL,
                FOREIGN KEY (ImportedProductId) REFERENCES Products(Id) ON DELETE SET NULL
            );
            CREATE INDEX IF NOT EXISTS IX_ProductCandidates_Key ON ProductCandidates(CanonicalProductKey);
            CREATE INDEX IF NOT EXISTS IX_ProductCandidates_Status ON ProductCandidates(CandidateStatus);
            CREATE INDEX IF NOT EXISTS IX_ProductCandidates_Marketplace ON ProductCandidates(Marketplace);
            CREATE INDEX IF NOT EXISTS IX_ProductCandidates_SourceProvider ON ProductCandidates(SourceProvider);
            CREATE INDEX IF NOT EXISTS IX_ProductCandidates_OriginalUrl ON ProductCandidates(OriginalUrl);
            """),
        new("005", "ProductScoring",
            """
            CREATE TABLE ScoringProfiles (
                Version INTEGER PRIMARY KEY, Settings TEXT NOT NULL, CreatedUtc TEXT NOT NULL
            );
            INSERT INTO ScoringProfiles VALUES (1, @DefaultProfile, @CreatedUtc);
            CREATE TABLE ScoringHistory (
                Id INTEGER PRIMARY KEY,
                ProductId TEXT REFERENCES Products(Id) ON DELETE CASCADE,
                CandidateId TEXT REFERENCES ProductCandidates(Id) ON DELETE CASCADE,
                Kind TEXT NOT NULL CHECK (Kind IN ('Demand','Score','AI')),
                ProfileVersion INTEGER REFERENCES ScoringProfiles(Version),
                Fingerprint TEXT, CreatedUtc TEXT NOT NULL, CacheHit INTEGER, Payload TEXT NOT NULL,
                CHECK ((ProductId IS NULL) <> (CandidateId IS NULL))
            );
            CREATE INDEX IX_ScoringLatest ON ScoringHistory(ProductId, CandidateId, Kind, Id DESC);
            CREATE INDEX IX_ScoringCandidate ON ScoringHistory(CandidateId, Kind, Id DESC);
            """),
        new("006", "ThreadsPublisher",
            """
            ALTER TABLE PublishingReceipts ADD COLUMN FinalHash TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN ContainerId TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN Permalink TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN PublishedUtc TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN SafeError TEXT;
            CREATE INDEX IX_ThreadsHistory ON PublishingReceipts(Channel, IsDryRun, AttemptedUtc DESC);
            """),
        new("007", "FacebookPublisher",
            """
            ALTER TABLE PublishingReceipts ADD COLUMN PostKind TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN PhotoHash TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN Destination TEXT;
            ALTER TABLE PublishingReceipts ADD COLUMN MessageHash TEXT;
            """)
    ];

    public string DatabasePath => connectionFactory.DatabasePath;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var connection = connectionFactory.CreateConnection();
        await connection.OpenAsync(ct);

        await connection.ExecuteAsync(new CommandDefinition(
            "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;",
            cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition(
            """
            CREATE TABLE IF NOT EXISTS SchemaMigrations (
                Version TEXT PRIMARY KEY NOT NULL,
                Name TEXT NOT NULL,
                AppliedUtc TEXT NOT NULL
            );
            """,
            cancellationToken: ct));

        var applied = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT Version FROM SchemaMigrations ORDER BY Version;",
            cancellationToken: ct))).ToHashSet(StringComparer.Ordinal);

        foreach (var migration in Migrations)
        {
            ct.ThrowIfCancellationRequested();
            if (applied.Contains(migration.Version))
                continue;

            await using var transaction = await connection.BeginTransactionAsync(ct);
            try
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    migration.UpSql,
                    migration.Version == "005" ? new
                    {
                        DefaultProfile = System.Text.Json.JsonSerializer.Serialize(Core.Entities.ScoringProfile.Default),
                        CreatedUtc = clock.GetUtcNow().ToString("O")
                    } : null,
                    transaction: transaction,
                    cancellationToken: ct));

                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO SchemaMigrations (Version, Name, AppliedUtc) VALUES (@Version, @Name, @AppliedUtc);",
                    new
                    {
                        migration.Version,
                        migration.Name,
                        AppliedUtc = clock.GetUtcNow().ToString("O")
                    },
                    transaction: transaction,
                    cancellationToken: ct));

                await transaction.CommitAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw;
            }
        }
    }

    public async Task<IReadOnlyList<string>> GetAppliedMigrationsAsync(CancellationToken ct = default)
    {
        await using var connection = connectionFactory.CreateConnection();
        await connection.OpenAsync(ct);
        var rows = await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT Version || '_' || Name FROM SchemaMigrations ORDER BY Version;",
            cancellationToken: ct));
        return rows.ToArray();
    }
}
