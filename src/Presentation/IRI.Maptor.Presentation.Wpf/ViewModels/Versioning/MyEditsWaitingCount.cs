using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>
/// One job: how many of the signed-in editor's edits still wait for a reviewer or an approver, for the label of the
/// application's "My edits" button ("My edits (3)"). Counted from the server's "my proposals" list; refreshed when the
/// application asks (sign-in, a versioned save, the My edits page refreshing), never on a timer.
/// </summary>
public class MyEditsWaitingCount : Notifier
{
    private readonly Func<CancellationToken, Task<List<MyProposalDto>>> _loadMine;

    public MyEditsWaitingCount(string title, Func<CancellationToken, Task<List<MyProposalDto>>> loadMine)
    {
        Title = title;
        _loadMine = loadMine;
    }

    public string Title { get; }

    private int _count;
    public int Count
    {
        get => _count;
        private set
        {
            if (_count == value)
                return;

            _count = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(Header));
        }
    }

    /// <summary>The button's label: the title, and the count in brackets while something waits (Persian digits in Persian).</summary>
    public string Header => Count == 0 ? Title : $"{Title} ({FormatCount(Count)})";

    /// <summary>Counts again. A failure leaves the last count: the label is a hint, not worth an error message.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var mine = await _loadMine(CancellationToken.None);

            Count = mine.Count(p => p.Status.IsWaiting());
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Signed out: nothing is counted.</summary>
    public void Clear() => Count = 0;

    private static string FormatCount(int count)
    {
        var text = count.ToString(CultureInfo.InvariantCulture);

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fa" ? text.LatinNumbersToFarsiNumbers() : text;
    }
}
