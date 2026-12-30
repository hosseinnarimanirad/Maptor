using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: switch versioning on or off for a registered layer, with the rules of the switch. On is refused
/// for a table that cannot be versioned (<see cref="VersionedEntityContract"/>); off is refused while proposals
/// on the layer wait for review or approval (D43), as they could no longer be committed and editors would save
/// directly over the same features. Who may switch is the host's decision.
/// </summary>
public static class VersionedLayerSwitch
{
    /// <returns>The layer's registry entry after the switch.</returns>
    /// <exception cref="VersioningException">
    /// <c>UnknownVersionedLayer</c> (not found), <c>HasWaitingProposals</c> (conflict, with the number of waiting
    /// competitions) or <c>LayerNotVersionable</c>.
    /// </exception>
    public static async Task<VersionedLayerInfoDto> SetAsync(
        DbContext context, Guid layerKey, bool isEnabled, CancellationToken cancellationToken = default)
    {
        var layer = await context.Set<VersionedLayer>().FirstOrDefaultAsync(l => l.LayerKey == layerKey, cancellationToken)
            ?? throw new VersioningException("UnknownVersionedLayer", $"layer '{layerKey}' is not in the registry.")
            {
                ResultType = ExceptionType.NotFound,
            };

        if (layer.IsVersioningEnabled != isEnabled)
        {
            if (isEnabled)
            {
                // a table that lacks what versioning needs is refused now, not at the first submit
                VersionedEntityContract.Require(context, layer.EntityName);

                layer.EnabledAt = DateTime.UtcNow;
            }
            else
            {
                await RequireNothingWaitingAsync(context, layer, cancellationToken);
            }

            layer.IsVersioningEnabled = isEnabled;

            await context.SaveChangesAsync(cancellationToken);

            // The gate keeps the list of versioned layers for a minute; without this a direct save would still be
            // accepted (or refused) until then.
            VersionedLayerGate.InvalidateCache();
        }

        return (await VersioningQueryService.GetLayersAsync(context, cancellationToken)).First(l => l.LayerKey == layerKey);
    }

    private static async Task RequireNothingWaitingAsync(DbContext context, VersionedLayer layer, CancellationToken cancellationToken)
    {
        var waiting = await context.Set<Competition>().CountAsync(
            c => c.VersionedLayerId == layer.Id && (c.State == CompetitionState.Open || c.State == CompetitionState.Resolved),
            cancellationToken);

        if (waiting > 0)
            throw new VersioningException(
                "HasWaitingProposals",
                $"{waiting} competitions of '{layer.EntityName}' wait for review or approval.",
                [waiting])
            {
                ResultType = ExceptionType.Conflict,
            };
    }
}
