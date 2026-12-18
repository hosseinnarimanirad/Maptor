using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Versioning;
using Sta = IRI.Maptor.Core;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>
/// Transport delegate bundle for the review views: Jab.Wpf stays HTTP-agnostic, the
/// hosting app supplies implementations (typically wired to VersioningWebApi with its
/// shared authenticated client). Every operation throws on failure; the view models turn
/// exceptions into <see cref="ShowMessage"/> calls.
/// </summary>
public class ReviewFunctions
{
    public Func<CancellationToken, Task<List<ReviewQueueItemDto>>> LoadQueueAsync { get; set; }

    public Func<long, CancellationToken, Task<CompetitionCompareDto>> LoadCompareAsync { get; set; }

    public Func<SelectWinnerRequestDto, Task> SelectWinnerAsync { get; set; }

    public Func<CloseNoWinnerRequestDto, Task> CloseNoWinnerAsync { get; set; }

    public Func<GroupProposalsRequestDto, Task<long>> GroupProposalsAsync { get; set; }

    public Func<long, Task> DismissSuggestionAsync { get; set; }

    public Func<BulkAcceptRequestDto, Task<List<BulkAcceptResultItemDto>>> BulkAcceptAsync { get; set; }

    /// <summary>Rejects the chosen single proposals with one reason. Null when the application has no route for it: no button then.</summary>
    public Func<BulkRejectRequestDto, Task<List<BulkAcceptResultItemDto>>>? BulkRejectAsync { get; set; }

    /// <summary>User-facing message sink (host decides: dialog, snackbar, …).</summary>
    public Action<string> ShowMessage { get; set; } = _ => { };

    /// <summary>
    /// Map inspection hook: (live, proposal) in WebMercator — wire to the presenter's
    /// RequestShowGeometryComparison so the main map renders the pair.
    /// </summary>
    public Action<IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>?, IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>?>? ShowGeometryComparison { get; set; }
}
