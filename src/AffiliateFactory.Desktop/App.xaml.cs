using System.Windows;
using System.Windows.Threading;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;
using AffiliateFactory.Desktop.ViewModels;
using AffiliateFactory.Infrastructure;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace AffiliateFactory.Desktop;

public partial class App : System.Windows.Application
{
    private IHost? host;
    private ISensitiveDataRedactor redactor = new SensitiveDataRedactor();

    public static IHost BuildHost(StoragePaths? storagePaths = null)
    {
        var paths = storagePaths ?? StoragePaths.CreateDefault();
        var redactor = new SensitiveDataRedactor();
        var serilogLogger = LoggingSetup.CreateLogger(paths.LogDirectory, redactor);
        Log.Logger = serilogLogger;

        return Host.CreateDefaultBuilder()
            .UseSerilog(serilogLogger, dispose: true)
            .ConfigureServices((_, services) =>
            {
                services.AddAffiliateFactoryInfrastructure(paths);
                services.AddAffiliateFactoryWorker();

                services.AddSingleton<ShellFeedbackHub>();
                services.AddSingleton<IShellFeedbackService>(sp => sp.GetRequiredService<ShellFeedbackHub>());

                // Register all 10 screen ViewModels lazily via factory resolution
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<AccountsViewModel>();
                services.AddSingleton<ScoringViewModel>();
                services.AddTransient<ProductsViewModel>();
                services.AddTransient<AffiliateLinksViewModel>();
                services.AddTransient<CampaignsViewModel>();
                services.AddSingleton<ThreadsPublisherViewModel>();
                services.AddSingleton<FacebookPublisherViewModel>();
                services.AddTransient<ContentViewModel>();
                services.AddTransient<OpportunitiesViewModel>();
                services.AddTransient<RevenueViewModel>();
                services.AddTransient<ActivityLogsViewModel>();
                services.AddTransient<SettingsViewModel>();

                services.AddSingleton<INavigationService>(sp => new NavigationService(
                    new Dictionary<NavigationSection, Func<ObservableObject>>
                    {
                        [NavigationSection.Dashboard] = () => sp.GetRequiredService<DashboardViewModel>(),
                        [NavigationSection.Accounts] = () => sp.GetRequiredService<AccountsViewModel>(),
                        [NavigationSection.Products] = () => sp.GetRequiredService<ProductsViewModel>(),
                        [NavigationSection.AffiliateLinks] = () => sp.GetRequiredService<AffiliateLinksViewModel>(),
                        [NavigationSection.Campaigns] = () => sp.GetRequiredService<CampaignsViewModel>(),
                        [NavigationSection.Content] = () => sp.GetRequiredService<ContentViewModel>(),
                        [NavigationSection.Opportunities] = () => sp.GetRequiredService<OpportunitiesViewModel>(),
                        [NavigationSection.Revenue] = () => sp.GetRequiredService<RevenueViewModel>(),
                        [NavigationSection.ActivityLogs] = () => sp.GetRequiredService<ActivityLogsViewModel>(),
                        [NavigationSection.Settings] = () => sp.GetRequiredService<SettingsViewModel>()
                    }));

                services.AddSingleton<MainWindowViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterGlobalExceptionHandlers();

        try
        {
            host = BuildHost();
            redactor = host.Services.GetRequiredService<ISensitiveDataRedactor>();
            var logger = host.Services.GetRequiredService<ILogger<App>>();
            logger.LogInformation("[Event:APP_LAUNCH] Đang khởi động Jcool Affiliate Factory ({Version}).", AppBootstrapService.CurrentAppVersion);

            var bootstrap = host.Services.GetRequiredService<AppBootstrapService>();
            var snapshot = await bootstrap.InitializeAsync();

            await host.StartAsync();

            var mainWindow = host.Services.GetRequiredService<MainWindow>();
            var viewModel = host.Services.GetRequiredService<MainWindowViewModel>();
            await viewModel.InitializeAsync(snapshot);

            MainWindow = mainWindow;
            mainWindow.Show();
            logger.LogInformation("[Event:APP_READY] Cửa sổ chính đã hiển thị. Lần khởi động #{Count}.", snapshot.StartupCount);
        }
        catch (Exception ex)
        {
            LogSanitizedFatal("APP_STARTUP_FAILED", ex);
            MessageBox.Show(
                "Không thể khởi động Jcool Affiliate Factory. Vui lòng kiểm tra nhật ký cục bộ trong %LOCALAPPDATA%\\JcoolAffiliateFactory\\App\\logs.",
                "Jcool Affiliate Factory",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (host != null)
        {
            try
            {
                var logger = host.Services.GetRequiredService<ILogger<App>>();
                logger.LogInformation("[Event:APP_SHUTDOWN] Đang đóng Jcool Affiliate Factory an toàn.");
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await host.StopAsync(cts.Token);
            }
            catch (Exception ex)
            {
                LogSanitizedFatal("APP_SHUTDOWN_ERROR", ex);
            }
            finally
            {
                host.Dispose();
                host = null;
            }
        }

        Log.CloseAndFlush();
        base.OnExit(e);
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogSanitizedFatal("UI_UNHANDLED_EXCEPTION", e.Exception);
        e.Handled = true;
        MessageBox.Show(
            "Đã phát sinh lỗi ngoài dự kiến trên giao diện. Thông tin đã được lọc dữ liệu nhạy cảm và ghi vào nhật ký cục bộ.",
            "Jcool Affiliate Factory",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            LogSanitizedFatal("DOMAIN_UNHANDLED_EXCEPTION", ex);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogSanitizedFatal("TASK_UNOBSERVED_EXCEPTION", e.Exception);
        e.SetObserved();
    }

    private void LogSanitizedFatal(string eventId, Exception ex)
    {
        var safeMessage = redactor.Redact(ex.Message);
        Log.Error("[Event:{EventId}] {ExceptionType}: {Message}", eventId, ex.GetType().Name, safeMessage);
    }
}
