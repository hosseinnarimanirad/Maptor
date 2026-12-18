using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: run a piece of the pipeline in one transaction. An ambient transaction on the context is
/// used as it is (test harnesses roll it back). Otherwise the work runs inside the execution strategy:
/// contexts configured with EnableRetryOnFailure reject user transactions outside it, and because the
/// work may run again after a transient failure, the tracker is cleared first so a rolled-back attempt
/// leaves no doubled Adds.
/// </summary>
internal static class VersioningTransaction
{
    public static async Task<T> RunAsync<T>(DbContext context, Func<Task<T>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
            return await work();

        var strategy = context.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();

            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            var result = await work();

            await transaction.CommitAsync(cancellationToken);

            return result;
        });
    }
}
