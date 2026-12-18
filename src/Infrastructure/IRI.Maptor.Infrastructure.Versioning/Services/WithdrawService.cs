using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: an editor takes back their own proposals, one proposal or a whole session, while the
/// reviewer has not decided them (<see cref="VersioningGuards.CanWithdrawProposal"/>). A withdrawn
/// proposal is final and stays in the editor's history. A competition left with no proposal is
/// dissolved, so it leaves the review queue; one that still has other editors' proposals goes on
/// without this one. A proposal the reviewer has already decided cannot be withdrawn, whichever way it
/// was decided, so the refusal tells the editor nothing about the outcome.
/// </summary>
public static class WithdrawService
{
    public static Task WithdrawProposalAsync(
        DbContext context, long proposalId, int editorUserId, CancellationToken cancellationToken = default)
        => VersioningTransaction.RunAsync(context, async () =>
        {
            var proposal = await context.Set<Proposal>()
                    .Include(p => p.Competition)
                    .SingleOrDefaultAsync(p => p.Id == proposalId && p.EditorUserId == editorUserId, cancellationToken)
                ?? throw new VersioningException("UnknownProposal", $"no proposal {proposalId} of this editor.");

            if (!VersioningGuards.CanWithdrawProposal(proposal.State, proposal.Competition!.State))
                throw new VersioningException("CannotWithdraw", $"proposal {proposalId} is {proposal.State}; it can no longer be withdrawn.");

            await WithdrawAsync(context, new[] { proposal }, WithdrawCause.User, cancellationToken);

            return true;
        }, cancellationToken);

    /// <summary>Withdraws every waiting proposal of the session, or nothing when one of them is already decided.</summary>
    /// <returns>How many proposals were withdrawn.</returns>
    public static Task<int> WithdrawSessionAsync(
        DbContext context, long sessionId, int editorUserId, CancellationToken cancellationToken = default)
        => VersioningTransaction.RunAsync(context, async () =>
        {
            var session = await context.Set<VersionSession>()
                    .Include(s => s.Proposals).ThenInclude(p => p.Competition)
                    .SingleOrDefaultAsync(s => s.Id == sessionId && s.EditorUserId == editorUserId, cancellationToken)
                ?? throw new VersioningException("UnknownProposal", $"no session {sessionId} of this editor.");

            var waiting = session.Proposals.Where(p => p.State == ProposalState.Submitted).ToList();

            if (waiting.Count == 0
                || !VersioningGuards.CanWithdrawSession(session.State, session.Proposals.Select(p => p.State))
                || waiting.Any(p => !VersioningGuards.CanWithdrawProposal(p.State, p.Competition!.State)))
                throw new VersioningException("CannotWithdraw", $"session {sessionId} has proposals that are decided, or none that waits; it cannot be withdrawn as a whole.");

            await WithdrawAsync(context, waiting, WithdrawCause.SessionWithdrawn, cancellationToken);

            return waiting.Count;
        }, cancellationToken);

    private static async Task WithdrawAsync(
        DbContext context, IReadOnlyList<Proposal> proposals, WithdrawCause cause, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var ids = proposals.Select(p => p.Id).ToList();

        foreach (var proposal in proposals)
        {
            proposal.State = ProposalState.Withdrawn;
            proposal.WithdrawCause = cause;
            proposal.FinalizedAt = now;
        }

        // a competition with nobody left in it has nothing to review
        var competitionIds = proposals.Select(p => p.CompetitionId).Distinct().ToList();

        var stillInUse = await context.Set<Proposal>()
            .Where(p => competitionIds.Contains(p.CompetitionId)
                     && p.State <= ProposalState.ProvisionallyRejected
                     && !ids.Contains(p.Id))
            .Select(p => p.CompetitionId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var competition in proposals.Select(p => p.Competition!).DistinctBy(c => c.Id).Where(c => !stillInUse.Contains(c.Id)))
        {
            competition.State = CompetitionState.Dissolved;
            competition.FinalizedAt = now;
        }

        // a session none of whose proposals is left in play is a withdrawn session
        var sessionIds = proposals.Select(p => p.SessionId).Distinct().ToList();

        var sessionsInPlay = await context.Set<Proposal>()
            .Where(p => sessionIds.Contains(p.SessionId) && p.State != ProposalState.Withdrawn && !ids.Contains(p.Id))
            .Select(p => p.SessionId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var emptied = sessionIds.Where(id => !sessionsInPlay.Contains(id)).ToList();

        foreach (var session in await context.Set<VersionSession>().Where(s => emptied.Contains(s.Id)).ToListAsync(cancellationToken))
        {
            session.State = SessionState.Withdrawn;
            session.WithdrawnAt = now;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // the reviewer decided it at the same moment
            throw new VersioningException("ConcurrentModification", "the proposal or its competition changed while it was being withdrawn; refresh and retry.");
        }

        await OverlapScan.RemoveForAsync(context, ids, cancellationToken);
    }
}
