using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AffiliateFactory.Worker;

// Minimal local background execution foundation. Remains idle on startup; never auto-publishes or scrapes.
public sealed class BackgroundExecutionService(
    ILogger<BackgroundExecutionService> logger,
    ISensitiveDataRedactor redactor,
    TimeProvider clock) : BackgroundService, IWorkerCoordinator
{
    private readonly Lock sync = new();
    private CancellationTokenSource? hostShutdownCts;
    private CancellationTokenSource? activeJobCts;
    private Task? activeJobTask;
    private WorkerStatusSnapshot status = new(WorkerJobState.Idle, null, null, null, null, 0);

    public event EventHandler<WorkerStatusSnapshot>? StatusChanged;

    public WorkerStatusSnapshot GetStatus()
    {
        lock (sync) return status;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        hostShutdownCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        logger.LogInformation("[Event:WORKER_STARTED] BackgroundExecutionService đã sẵn sàng ở trạng thái Idle (không tự động gọi ngoài).");

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected on graceful host shutdown.
        }
        finally
        {
            await StopCurrentJobAsync();
            UpdateStatus(s => s with { State = WorkerJobState.Stopped, CurrentJobName = null });
            logger.LogInformation("[Event:WORKER_STOPPED] BackgroundExecutionService đã dừng an toàn.");
            hostShutdownCts.Dispose();
            hostShutdownCts = null;
        }
    }

    public async Task<string> RunJobAsync(string jobName, Func<CancellationToken, Task> work, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(work);

        var correlationId = Guid.NewGuid().ToString("N")[..12];
        CancellationTokenSource jobCts;

        lock (sync)
        {
            if (status.State == WorkerJobState.Running)
                throw new InvalidOperationException("Đang có tác vụ nền đang chạy. Hãy đợi hoàn tất hoặc dừng trước.");

            var hostToken = hostShutdownCts?.Token ?? CancellationToken.None;
            jobCts = CancellationTokenSource.CreateLinkedTokenSource(ct, hostToken);
            activeJobCts = jobCts;
            status = status with
            {
                State = WorkerJobState.Running,
                CurrentJobName = jobName,
                LastCorrelationId = correlationId,
                LastErrorMessage = null
            };
        }

        RaiseStatusChanged();
        logger.LogInformation(
            "[Event:WORKER_JOB_START] [Corr:{CorrelationId}] Bắt đầu tác vụ nền: {JobName}",
            correlationId, jobName);

        var task = ExecuteIsolatedAsync(jobName, correlationId, work, jobCts);
        lock (sync) activeJobTask = task;

        await task;
        return correlationId;
    }

    public async Task StopCurrentJobAsync()
    {
        CancellationTokenSource? cts;
        Task? running;
        lock (sync)
        {
            cts = activeJobCts;
            running = activeJobTask;
            if (cts != null && status.State == WorkerJobState.Running)
                status = status with { State = WorkerJobState.Stopping };
        }

        if (cts != null)
        {
            RaiseStatusChanged();
            await cts.CancelAsync();
        }

        if (running != null)
        {
            try { await running; }
            catch (OperationCanceledException) { /* Expected when stopping. */ }
        }
    }

    private async Task ExecuteIsolatedAsync(
        string jobName,
        string correlationId,
        Func<CancellationToken, Task> work,
        CancellationTokenSource jobCts)
    {
        try
        {
            await work(jobCts.Token);
            UpdateStatus(s => s with
            {
                State = WorkerJobState.Idle,
                CurrentJobName = null,
                LastErrorMessage = null,
                LastCompletedUtc = clock.GetUtcNow(),
                CompletedJobsCount = s.CompletedJobsCount + 1
            });
            logger.LogInformation(
                "[Event:WORKER_JOB_DONE] [Corr:{CorrelationId}] Hoàn tất tác vụ nền: {JobName}",
                correlationId, jobName);
        }
        catch (OperationCanceledException)
        {
            UpdateStatus(s => s with
            {
                State = WorkerJobState.Stopped,
                CurrentJobName = null,
                LastErrorMessage = "Tác vụ nền đã được hủy an toàn."
            });
            logger.LogWarning(
                "[Event:WORKER_JOB_CANCELLED] [Corr:{CorrelationId}] Đã hủy tác vụ nền: {JobName}",
                correlationId, jobName);
        }
        catch (Exception ex)
        {
            var safeMessage = redactor.Redact(ex.Message);
            UpdateStatus(s => s with
            {
                State = WorkerJobState.Faulted,
                CurrentJobName = null,
                LastErrorMessage = safeMessage
            });
            logger.LogError(
                "[Event:WORKER_JOB_FAILED] [Corr:{CorrelationId}] Lỗi cô lập ở tác vụ nền {JobName}: {Error}",
                correlationId, jobName, safeMessage);
        }
        finally
        {
            lock (sync)
            {
                if (ReferenceEquals(activeJobCts, jobCts))
                {
                    activeJobCts = null;
                    activeJobTask = null;
                }
            }
            jobCts.Dispose();
        }
    }

    private void UpdateStatus(Func<WorkerStatusSnapshot, WorkerStatusSnapshot> transform)
    {
        lock (sync) status = transform(status);
        RaiseStatusChanged();
    }

    private void RaiseStatusChanged() => StatusChanged?.Invoke(this, GetStatus());
}

public static class WorkerDependencyInjection
{
    public static IServiceCollection AddAffiliateFactoryWorker(this IServiceCollection services)
    {
        services.AddSingleton<BackgroundExecutionService>();
        services.AddSingleton<IWorkerCoordinator>(sp => sp.GetRequiredService<BackgroundExecutionService>());
        services.AddHostedService(sp => sp.GetRequiredService<BackgroundExecutionService>());
        return services;
    }
}
