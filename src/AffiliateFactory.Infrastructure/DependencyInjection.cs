using AffiliateFactory.Application.Prompts;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Infrastructure.Persistence;
using AffiliateFactory.Infrastructure.Providers;
using AffiliateFactory.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;

namespace AffiliateFactory.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAffiliateFactoryInfrastructure(
        this IServiceCollection services,
        StoragePaths? paths = null)
    {
        var resolved = paths ?? StoragePaths.CreateDefault();
        services.AddSingleton(resolved);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISensitiveDataRedactor, SensitiveDataRedactor>();

        services.AddSingleton(new SqliteConnectionFactory(resolved.DatabasePath));
        services.AddSingleton<IDatabaseInitializer, SqliteDatabaseInitializer>();
        services.AddSingleton<IAppRepository, SqliteAppRepository>();

        services.AddSingleton<ICredentialStore>(_ => new DpapiCredentialStore(resolved.CredentialDirectory));
        services.AddSingleton<IAiStateStore>(_ => new DpapiAiStateStore(resolved.AiStateDirectory));
        services.AddSingleton<IProductImageStorage>(_ => new LocalProductImageStorage(resolved.ProductMediaDirectory));

        services.AddSingleton<IAIProvider>(sp => new GeminiProvider(
            sp.GetRequiredService<ICredentialStore>(),
            sp.GetRequiredService<IAiStateStore>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<AiEngine>();

        services.AddSingleton<IAffiliateProvider, ManualAffiliateProvider>();
        services.AddSingleton<IOpportunitySource, LocalOpportunitySource>();
        services.AddSingleton<IProductDiscoveryProvider, ManualUrlDiscoveryProvider>();
        services.AddSingleton<IProductDiscoveryProvider, ClipboardDiscoveryProvider>();
        services.AddSingleton<IProductDiscoveryProvider, CsvDiscoveryProvider>();
        services.AddSingleton<IProductDiscoveryProvider>(_ => new UnavailableMarketplaceApiProvider(
            "shopee-open-api",
            "Shopee Open Platform API",
            "Cần đăng ký ứng dụng đối tác Shopee Open Platform và khóa API chính thức. Cấm quét trang trái phép hoặc tái sử dụng cookie."));
        services.AddSingleton<IProductDiscoveryProvider>(_ => new UnavailableMarketplaceApiProvider(
            "tiktok-shop-api",
            "TikTok Shop Partner API",
            "Cần tài khoản TikTok Shop Partner được cấp quyền API sản phẩm. Không hỗ trợ vượt CAPTCHA hay tự động cào dữ liệu."));
        services.AddSingleton<IProductDiscoveryProvider>(_ => new UnavailableMarketplaceApiProvider(
            "lazada-open-api",
            "Lazada Open Platform API",
            "Cần khóa đối tác Lazada Open Platform API. Không sử dụng endpoint nội bộ không được phép."));
        services.AddSingleton<LocalCertificateProvider>();
        services.AddSingleton<LocalOAuthEnvironmentValidator>();
        services.AddSingleton<ILocalOAuthCallbackService, LocalOAuthCallbackService>();
        services.AddSingleton<ThreadsClient>(sp => new ThreadsClient(sp.GetRequiredService<ICredentialStore>(), null, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<FacebookClient>(sp => new FacebookClient(sp.GetRequiredService<ICredentialStore>()));
        services.AddSingleton<IThreadsAccountAdapter>(sp => sp.GetRequiredService<ThreadsClient>());
        services.AddSingleton<IFacebookAccountAdapter>(sp => sp.GetRequiredService<FacebookClient>());
        services.AddSingleton<ISocialPublisher>(sp => sp.GetRequiredService<ThreadsClient>());
        services.AddSingleton<ISocialPublisher>(sp => sp.GetRequiredService<FacebookClient>());

        services.AddSingleton<AccountManagerService>();
        services.AddSingleton<ProductService>();
        services.AddSingleton<AffiliateLinkService>();
        services.AddSingleton<ProductHunterService>();
        services.AddSingleton<PromptTemplateLibrary>();
        services.AddSingleton<AIContentService>();
        services.AddSingleton<IScoringStore, SqliteScoringStore>();
        services.AddSingleton<ProductScoringService>();
        services.AddSingleton<ProductEvaluationService>();
        services.AddSingleton<PublishingService>();
        services.AddSingleton<IThreadsGateway>(sp => sp.GetRequiredService<ThreadsClient>());
        services.AddSingleton<IThreadsJournal, SqliteThreadsJournal>();
        services.AddSingleton<ThreadsPublishingService>();
        services.AddSingleton<IFacebookJournal, SqliteFacebookJournal>();
        services.AddSingleton<IFacebookGateway>(sp => sp.GetRequiredService<FacebookClient>());
        services.AddSingleton<IFacebookPhotoReader, FacebookPhotoReader>();
        services.AddSingleton<FacebookPublishingService>();
        services.AddSingleton<DraftReviewService>();
        services.AddSingleton<IntegrationStatusService>();
        services.AddSingleton<AppBootstrapService>();

        return services;
    }
}
