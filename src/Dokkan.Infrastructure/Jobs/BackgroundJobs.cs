using System.Linq.Expressions;
using Dokkan.Application.Imports;
using Hangfire;

namespace Dokkan.Infrastructure.Jobs;

public sealed class HangfireBackgroundJobs(IBackgroundJobClient client) : IBackgroundJobs
{
    public bool IsEnabled => true;

    public string Enqueue<T>(Expression<Func<T, Task>> call) where T : notnull => client.Enqueue(call);
}

/// <summary>Used when Hangfire is switched off (tests, small installs): callers then run the work inline.</summary>
public sealed class NoBackgroundJobs : IBackgroundJobs
{
    public bool IsEnabled => false;

    public string Enqueue<T>(Expression<Func<T, Task>> call) where T : notnull =>
        throw new InvalidOperationException("Background jobs are disabled.");
}
