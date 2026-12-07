// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using Microsoft.Extensions.Logging;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Com;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>The lines the tool runner writes to the log for an operation, with its time split.</summary>
public sealed class ToolRunnerLogTests
{
    private sealed class ListLogger : ILogger<ToolRunner>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    // RunLocalAsync does not touch the session, so the runner needs none here.
    private static ToolRunner Runner(ListLogger log) => new(null!, log);

    private static StaComDispatcher Dispatcher() => new(NullServerLog.Instance, TimeSpan.FromSeconds(1));

    [Fact]
    public async Task An_operation_that_went_through_the_dispatcher_logs_its_split_when_it_succeeds()
    {
        var log = new ListLogger();
        using StaComDispatcher dispatcher = Dispatcher();

        await Runner(log).RunLocalAsync("se_x", "go", async () =>
        {
            await dispatcher.InvokeAsync("se_x.go", () => true, TimeSpan.FromSeconds(30), CancellationToken.None);
            return null;
        });

        string line = Assert.Single(log.Lines, l => l.Contains(" ok in ", StringComparison.Ordinal));
        Assert.Matches(@"op#\d+ se_x\.go ok in \d+ ms \(queue \d+ ms, connect \d+ ms, work \d+ ms\), \d+ chars", line);
    }

    [Fact]
    public async Task An_operation_that_fails_after_the_dispatcher_logs_its_split_too()
    {
        var log = new ListLogger();
        using StaComDispatcher dispatcher = Dispatcher();

        await Runner(log).RunLocalAsync("se_x", "go", async () =>
        {
            await dispatcher.InvokeAsync("se_x.go", () => true, TimeSpan.FromSeconds(30), CancellationToken.None);
            throw new InvalidOperationException("boom");
        });

        string line = Assert.Single(log.Lines, l => l.Contains(" failed unexpectedly", StringComparison.Ordinal));
        Assert.Matches(@"failed unexpectedly \(queue \d+ ms, connect \d+ ms, work \d+ ms\)", line);

        log.Lines.Clear();
        await Runner(log).RunLocalAsync("se_x", "go", async () =>
        {
            await dispatcher.InvokeAsync("se_x.go", () => true, TimeSpan.FromSeconds(30), CancellationToken.None);
            throw ToolException.InvalidArgument("bad");
        });
        line = Assert.Single(log.Lines, l => l.Contains(" failed in ", StringComparison.Ordinal));
        Assert.Matches(@"failed in \d+ ms \(queue \d+ ms, connect \d+ ms, work \d+ ms\):", line);
    }

    [Fact]
    public async Task A_failure_before_any_call_reaches_the_dispatcher_has_no_split()
    {
        var log = new ListLogger();

        await Runner(log).RunLocalAsync("se_x", "go", () => throw ToolException.InvalidArgument("bad path"));

        string line = Assert.Single(log.Lines, l => l.Contains(" failed in ", StringComparison.Ordinal));
        Assert.DoesNotContain("queue", line, StringComparison.Ordinal);
        Assert.DoesNotContain("connect", line, StringComparison.Ordinal);
    }
}
