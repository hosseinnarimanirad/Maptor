using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The queue of a map's render work: a job is listed while it is queued or running and no longer; a
/// cancelled job that has not started never runs, and one that has started is told through its token.
/// </summary>
[Collection(WpfCollection.Name)]
public class RenderJobQueueTest
{
    private static LayerTag Tag() => new LayerTag(1);

    // lets the dispatcher run what is queued (render jobs are Background, continuations Normal) until the condition holds
    private static void PumpUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition() && watch.ElapsedMilliseconds < 5000)
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        Assert.True(condition(), "the dispatcher did not get there in 5 s");
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    [Fact]
    public void AJobThatRunsToItsEnd_IsListedUntilItHasRun()
    {
        WpfTestHost.Run(() =>
        {
            var queue = new RenderJobQueue(Dispatcher.CurrentDispatcher);

            var ran = false;

            queue.Enqueue(Tag(), () => ran = true);

            Assert.Equal(1, queue.Count);
            Assert.False(ran);

            PumpUntil(() => ran);

            Assert.Equal(0, queue.Count);
        });
    }

    [Fact]
    public void AJobThatAwaits_IsListedUntilItsWorkIsOver_NotUntilItsFirstAwait()
    {
        WpfTestHost.Run(() =>
        {
            var queue = new RenderJobQueue(Dispatcher.CurrentDispatcher);

            var gate = new TaskCompletionSource<bool>();

            var started = false;
            var finished = false;

            queue.Enqueue(Tag(), async _ =>
            {
                started = true;

                await gate.Task;

                finished = true;
            });

            PumpUntil(() => started);

            // the dispatcher operation is over here; the work is not
            Assert.Equal(1, queue.Count);

            gate.SetResult(true);

            PumpUntil(() => finished);
            PumpUntil(() => queue.Count == 0);
        });
    }

    [Fact]
    public void Cancelled_BeforeItStarts_NeverRuns()
    {
        WpfTestHost.Run(() =>
        {
            var queue = new RenderJobQueue(Dispatcher.CurrentDispatcher);

            var ran = false;

            var job = queue.Enqueue(Tag(), async _ => { ran = true; await Task.Yield(); });

            Assert.Equal(1, queue.CancelWhere(_ => true));

            Assert.Equal(0, queue.Count);
            Assert.True(job.Token.IsCancellationRequested);
            Assert.Equal(DispatcherOperationStatus.Aborted, job.Operation.Status);

            Pump();
            Pump();

            Assert.False(ran);
        });
    }

    [Fact]
    public void Cancelled_AfterItStarted_IsToldThroughItsToken_AndItsCancellationGoesNoFurther()
    {
        WpfTestHost.Run(() =>
        {
            var queue = new RenderJobQueue(Dispatcher.CurrentDispatcher);

            var gate = new TaskCompletionSource<bool>();

            var started = false;
            var sawCancellation = false;
            var wentOn = false;

            queue.Enqueue(Tag(), async token =>
            {
                started = true;

                await gate.Task;

                sawCancellation = token.IsCancellationRequested;

                // what a cancelled download does; it must not reach the dispatcher as an unhandled exception
                token.ThrowIfCancellationRequested();

                wentOn = true;
            });

            PumpUntil(() => started);

            Assert.Equal(1, queue.CancelWhere(_ => true));
            Assert.Equal(0, queue.Count);

            gate.SetResult(true);

            PumpUntil(() => sawCancellation);

            Pump();

            Assert.False(wentOn);
            Assert.Equal(0, queue.Count);

            // cancelling again, after everything is over, is harmless
            Assert.Equal(0, queue.CancelWhere(_ => true));
        });
    }

    [Fact]
    public void OnlyTheJobsTheRuleNames_AreCancelled()
    {
        WpfTestHost.Run(() =>
        {
            var queue = new RenderJobQueue(Dispatcher.CurrentDispatcher);

            var ran = new List<string>();

            queue.Enqueue(new LayerTag(1), () => ran.Add("kept"));
            queue.Enqueue(new LayerTag(2), () => ran.Add("cancelled"));

            Assert.Equal(1, queue.CancelWhere(job => job.Tag.Scale == 2));
            Assert.Equal(1, queue.Count);

            PumpUntil(() => queue.Count == 0);

            Assert.Equal(new[] { "kept" }, ran);
        });
    }

    [Fact]
    public void AJobQueuedFromAnotherThread_IsListedAndForgottenLikeAnyOther()
    {
        WpfTestHost.Run(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;

            var queue = new RenderJobQueue(dispatcher);

            var ran = 0;

            Task.Run(() =>
            {
                for (int i = 0; i < 50; i++)
                    queue.Enqueue(Tag(), () => Interlocked.Increment(ref ran));
            }).Wait();

            PumpUntil(() => ran == 50);

            Assert.Equal(0, queue.Count);
        });
    }
}
