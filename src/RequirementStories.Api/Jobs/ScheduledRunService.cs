using RequirementStories.Api.Settings;

namespace RequirementStories.Api.Jobs;

// FR-AUT-01: the timer. Runs each configured schedule every IntervalHours. Off unless SchedulesEnabled is set.
// The run itself is ScheduledRunner.RunOnceAsync.
public sealed class ScheduledRunService(
    ScheduledRunner runner,
    RuntimeSettings runtime,
    ILogger<ScheduledRunService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var settings = runtime.Current;
        if (!settings.SchedulesEnabled || settings.Schedules.Count == 0)
            return;

        await Task.WhenAll(settings.Schedules.Select(schedule => RunForeverAsync(schedule, stop)));
    }

    private async Task RunForeverAsync(ScheduleSettings schedule, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await runner.RunOnceAsync(schedule, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // NFR-05: the log keeps the schedule name and the exception type only.
                log.LogError("schedule {Schedule} stopped with {ExceptionType}", schedule.Name, ex.GetType().Name);
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(schedule.IntervalHours), stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
