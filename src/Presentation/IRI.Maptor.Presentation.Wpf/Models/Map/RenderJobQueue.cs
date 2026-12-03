using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// The render work of a map that is queued or running: it queues a job on the dispatcher, cancels the jobs
/// a rule names, and forgets a job when it ends. It does not decide which jobs are still wanted; the map does.
/// </summary>
public sealed class RenderJobQueue
{
    private readonly object _locker = new object();

    private readonly List<Job> _jobs = new List<Job>();

    private readonly Dispatcher _dispatcher;

    public RenderJobQueue(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    /// <summary>The jobs that are queued or running.</summary>
    public int Count
    {
        get { lock (_locker) { return _jobs.Count; } }
    }

    /// <summary>True when a queued or running job is one <paramref name="rule"/> names. The rule runs under the queue's lock, so it must only read.</summary>
    public bool Any(Func<Job, bool> rule)
    {
        if (rule is null) throw new ArgumentNullException(nameof(rule));

        lock (_locker)
        {
            foreach (var job in _jobs)
            {
                if (rule(job))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Queues work that runs to its end inside the dispatcher operation.</summary>
    public Job Enqueue(LayerTag tag, Action body, DispatcherPriority priority = DispatcherPriority.Background)
    {
        if (body is null) throw new ArgumentNullException(nameof(body));

        var job = new Job(tag);

        Action run = () =>
        {
            try
            {
                body();
            }
            finally
            {
                Finish(job);
            }
        };

        return Queue(job, run, priority);
    }

    /// <summary>
    /// Queues work that awaits. It gets the job's token; a cancellation it throws for that token is the
    /// expected end of a cancelled job and goes no further.
    /// </summary>
    public Job Enqueue(LayerTag tag, Func<CancellationToken, Task> body, DispatcherPriority priority = DispatcherPriority.Background)
    {
        if (body is null) throw new ArgumentNullException(nameof(body));

        var job = new Job(tag);

        Action run = async () =>
        {
            try
            {
                await body(job.Token);
            }
            catch (OperationCanceledException) when (job.Token.IsCancellationRequested)
            {
            }
            finally
            {
                Finish(job);
            }
        };

        return Queue(job, run, priority);
    }

    /// <summary>
    /// Takes the jobs <paramref name="isUnwanted"/> names out of the queue and cancels them. The rule runs
    /// under the queue's lock, so it must only read; the cancelling itself is done after the lock is released.
    /// </summary>
    public int CancelWhere(Func<Job, bool> isUnwanted)
    {
        if (isUnwanted is null) throw new ArgumentNullException(nameof(isUnwanted));

        List<Job>? cancelled = null;

        lock (_locker)
        {
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                var job = _jobs[i];

                if (!isUnwanted(job))
                    continue;

                _jobs.RemoveAt(i);

                (cancelled ??= new List<Job>()).Add(job);
            }
        }

        if (cancelled is null)
            return 0;

        foreach (var job in cancelled)
        {
            job.Cancel();

            // a job that had started ends itself (Finish); one that never starts has nobody else to do it
            if (job.Operation is null || job.Operation.Status == DispatcherOperationStatus.Aborted)
                job.End();
        }

        return cancelled.Count;
    }

    // The job is in the list before its operation can run, and both under the lock: a caller on another
    // thread cannot have the job finish (and be removed) before it was added, and a cancel pass never
    // sees a job without its operation.
    private Job Queue(Job job, Action run, DispatcherPriority priority)
    {
        lock (_locker)
        {
            _jobs.Add(job);

            job.Operation = _dispatcher.BeginInvoke(run, priority, null);

            // a dispatcher that has shut down hands back an operation that never runs
            if (job.Operation.Status == DispatcherOperationStatus.Aborted)
            {
                _jobs.Remove(job);

                job.End();
            }
        }

        return job;
    }

    private void Finish(Job job)
    {
        lock (_locker)
        {
            _jobs.Remove(job);
        }

        job.End();
    }
}
