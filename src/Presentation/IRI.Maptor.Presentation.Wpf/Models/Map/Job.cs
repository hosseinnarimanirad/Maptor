using System;
using System.Threading;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Wpf.Models;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// One queued piece of render work of the map: what it draws (<see cref="Tag"/>), the dispatcher
/// operation that runs it, and the token that tells it nobody wants its result any more.
/// </summary>
public class Job
{
    private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();

    // 0 while the job is queued or running, 1 once it has ended
    private int _ended;

    public LayerTag Tag { get; set; }

    public DispatcherOperation Operation { get; set; }

    /// <summary>
    /// Cancelled by <see cref="Cancel"/>. Kept as a value because the token of a disposed source cannot be read.
    /// </summary>
    public CancellationToken Token { get; }

    public Job(LayerTag tag)
    {
        this.Tag = tag;

        this.Token = _cancellation.Token;
    }

    public Job(LayerTag tag, DispatcherOperation operation) : this(tag)
    {
        this.Operation = operation;
    }

    /// <summary>
    /// A job that has not started never runs; one that has started is told through <see cref="Token"/>.
    /// (Aborting the operation alone does nothing once its delegate has reached its first await.)
    /// </summary>
    public void Cancel()
    {
        if (Volatile.Read(ref _ended) == 0)
        {
            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // the job ended on another thread between the check and the call
            }
        }

        this.Operation?.Abort();
    }

    /// <summary>The job is over (finished, failed or cancelled before it started): its token source is released.</summary>
    public void End()
    {
        if (Interlocked.Exchange(ref _ended, 1) == 0)
            _cancellation.Dispose();
    }
}
