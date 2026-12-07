// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Com;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>The COM dispatcher with a fake dialog finder: no Solid Edge needed.</summary>
public sealed class StaComDispatcherTests
{
    private static readonly DialogInfo Tips = new("Command Tips", "The Command Tips are currently providing information.", ["OK", "Cancel"], false);
    private static readonly DialogInfo Progress = new("Exporting", "Writing the file", ["Cancel"], true);

    private static StaComDispatcher Dispatcher(params DialogInfo[] dialogs) =>
        new(NullServerLog.Instance, TimeSpan.FromSeconds(1), () => dialogs, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(50));

    [Fact]
    public async Task A_dialog_that_waits_for_an_answer_fails_the_call_early_and_names_it()
    {
        using var release = new ManualResetEventSlim();
        using StaComDispatcher dispatcher = Dispatcher(Tips);
        try
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            ToolException error = await Assert.ThrowsAsync<ToolException>(() =>
                dispatcher.InvokeAsync("se_drawing.sheets", () => release.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30), CancellationToken.None));

            Assert.Equal("dialog_open", error.Code);
            Assert.Contains("Command Tips", error.Message, StringComparison.Ordinal);
            Assert.Contains("[OK, Cancel]", error.Message, StringComparison.Ordinal);
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(10), $"took {started.Elapsed}");

            // The abandoned call still holds Solid Edge: the next one is refused at once and names the dialog too.
            ToolException busy = await Assert.ThrowsAsync<ToolException>(() =>
                dispatcher.InvokeAsync("se_documents.list", () => 1, TimeSpan.FromSeconds(30), CancellationToken.None));
            Assert.Equal("solid_edge_busy", busy.Code);
            Assert.Contains("Command Tips", busy.Message, StringComparison.Ordinal);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task A_progress_window_does_not_fail_the_call()
    {
        using StaComDispatcher dispatcher = Dispatcher(Progress);
        int result = await dispatcher.InvokeAsync("se_export.step", () =>
        {
            Thread.Sleep(600);
            return 42;
        }, TimeSpan.FromSeconds(30), CancellationToken.None);

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task A_timeout_names_the_open_dialog()
    {
        using var release = new ManualResetEventSlim();
        using StaComDispatcher dispatcher = Dispatcher(Progress);
        try
        {
            ToolException error = await Assert.ThrowsAsync<ToolException>(() =>
                dispatcher.InvokeAsync("se_export.step", () => release.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromMilliseconds(300), CancellationToken.None));

            Assert.Equal("timeout", error.Code);
            Assert.Contains("'Exporting'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public void A_dialog_with_a_choice_names_its_options_and_the_selected_one()
    {
        var links = new DialogInfo("Update Model Links", "Some part copies are out of date.", ["OK", "Help"], false)
        {
            Options = ["Update now", "Don't update now"],
            Selected = ["Update now"],
        };

        Assert.True(links.WaitsForAnswer);
        Assert.Equal("'Update Model Links': \"Some part copies are out of date.\" [OK, Help] options [Update now (selected), Don't update now]", links.ToString());
    }

    [Fact]
    public async Task Without_dialogs_a_call_returns_its_result()
    {
        using StaComDispatcher dispatcher = Dispatcher();
        Assert.Equal("ok", await dispatcher.InvokeAsync("status", () => "ok", TimeSpan.FromSeconds(5), CancellationToken.None));
        Assert.Empty(dispatcher.OpenDialogs());
    }

    [Fact]
    public async Task A_call_records_the_time_it_queued_and_the_operation_it_waited_behind()
    {
        using var release = new ManualResetEventSlim();
        using StaComDispatcher dispatcher = Dispatcher();
        Task<bool> first = dispatcher.InvokeAsync("se_a.slow", () => release.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30), CancellationToken.None);
        SpinWait.SpinUntil(() => dispatcher.Current is not null, TimeSpan.FromSeconds(5));

        var timing = new OperationTiming();
        OperationTiming.Current = timing;
        Task<int> second = dispatcher.InvokeAsync("se_b.fast", () =>
        {
            Thread.Sleep(60);
            return 7;
        }, TimeSpan.FromSeconds(30), CancellationToken.None);
        OperationTiming.Current = null;

        await Task.Delay(250, TestContext.Current.CancellationToken);
        release.Set();
        Assert.True(await first);
        Assert.Equal(7, await second);

        Assert.True(timing.Used);
        Assert.InRange(timing.Queue.TotalMilliseconds, 200, 5_000);
        Assert.Equal("se_a.slow", timing.Behind);
        Assert.InRange(timing.Work.TotalMilliseconds, 50, 5_000);
        Assert.True(timing.Connect < TimeSpan.FromMilliseconds(50), $"connect {timing.Connect}");
        string? text = timing.Summarise();
        Assert.StartsWith("queue ", text, StringComparison.Ordinal);
        Assert.Contains(" behind se_a.slow, connect ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_call_that_times_out_while_queued_records_its_wait_and_what_it_waited_behind()
    {
        using var release = new ManualResetEventSlim();
        using StaComDispatcher dispatcher = Dispatcher();
        Task<bool> first = dispatcher.InvokeAsync("se_a.slow", () => release.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30), CancellationToken.None);
        SpinWait.SpinUntil(() => dispatcher.Current is not null, TimeSpan.FromSeconds(5));

        var timing = new OperationTiming();
        OperationTiming.Current = timing;
        Task<int> second = dispatcher.InvokeAsync("se_b.fast", () => 1, TimeSpan.FromMilliseconds(300), CancellationToken.None);
        OperationTiming.Current = null;
        ToolException error = await Assert.ThrowsAsync<ToolException>(() => second);
        release.Set();
        await first;

        Assert.Equal("timeout", error.Code);
        Assert.True(timing.Used);
        Assert.InRange(timing.Queue.TotalMilliseconds, 250, 5_000);
        Assert.Equal("se_a.slow", timing.Behind);
        Assert.Equal(TimeSpan.Zero, timing.Work);
    }

    [Fact]
    public async Task A_step_that_marks_the_end_of_connecting_splits_connect_from_work()
    {
        using StaComDispatcher dispatcher = Dispatcher();
        var timing = new OperationTiming();
        OperationTiming.Current = timing;
        await dispatcher.InvokeAsync("se_a.start", () =>
        {
            Thread.Sleep(80);
            OperationTiming.Current?.Connected();
            Thread.Sleep(40);
            return true;
        }, TimeSpan.FromSeconds(30), CancellationToken.None);
        OperationTiming.Current = null;

        Assert.InRange(timing.Connect.TotalMilliseconds, 70, 5_000);
        Assert.InRange(timing.Work.TotalMilliseconds, 30, 5_000);
        Assert.True(timing.Queue < TimeSpan.FromMilliseconds(100), $"queue {timing.Queue}");
    }

    [Fact]
    public async Task A_call_that_fails_still_closes_its_timing()
    {
        using StaComDispatcher dispatcher = Dispatcher();
        var timing = new OperationTiming();
        OperationTiming.Current = timing;
        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.InvokeAsync<int>("se_a.boom", () =>
        {
            Thread.Sleep(30);
            throw new InvalidOperationException("boom");
        }, TimeSpan.FromSeconds(30), CancellationToken.None));
        OperationTiming.Current = null;

        Assert.InRange(timing.Work.TotalMilliseconds, 20, 5_000);
        Assert.NotNull(timing.Summarise());
    }

    [Fact]
    public void An_operation_that_never_reached_the_dispatcher_has_no_split()
    {
        Assert.Null(new OperationTiming().Summarise());
    }

    [Theory]
    [InlineData(3, 0, 12, null, "queue 3 ms, connect 0 ms, work 12 ms")]
    [InlineData(100, 5, 12, "se_a.slow", "queue 100 ms, connect 5 ms, work 12 ms")]
    [InlineData(450, 44012, 120, "se_drawing_view.display", "queue 450 ms behind se_drawing_view.display, connect 44012 ms, work 120 ms")]
    [InlineData(450, 0, 1, null, "queue 450 ms, connect 0 ms, work 1 ms")]
    public void The_split_names_the_operation_only_after_a_long_wait(int queue, int connect, int work, string? behind, string expected)
    {
        Assert.Equal(expected, OperationTiming.Format(TimeSpan.FromMilliseconds(queue), TimeSpan.FromMilliseconds(connect), TimeSpan.FromMilliseconds(work), behind));
    }
}
