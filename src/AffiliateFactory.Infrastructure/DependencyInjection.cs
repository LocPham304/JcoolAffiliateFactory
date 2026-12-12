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
        services.AddSingleton<ThreadsClient>(sp => new ThreadsClient(sp.GetRequiredService<ICredentialStore>(), null, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<FacebookClient>(sp => new FacebookClient(sp.GetRequiredService<ICredentialStore>()));
        services.AddSingleton<IThreadsAccountAdapter>(sp => sp.GetRequiredService<ThreadsClient>());
        services.AddSingleton<IFacebookAccountAdapter>(sp => sp.GetRequiredService<FacebookClient>());
        services.AddSingleton<ISocialPublisher>(sp => sp.GetRequiredService<ThreadsClient>());
        services.AddSingleton<ISocialPublisher>(sp => sp.GetRequiredService<FacebookClient>());

        services.AddSingleton<AccountManagerService>();
        services.AddSingleton<ProductService>();
        services.AddSingleton<AffiliateLinkService>();
        services.AddSingleton<PromptTemplateLibrary>();
        services.AddSingleton<AIContentService>();
        services.AddSingleton<PublishingService>();
        services.AddSingleton<DraftReviewService>();
        services.AddSingleton<IntegrationStatusService>();
        services.AddSingleton<AppBootstrapService>();

        return services;
    }
}
