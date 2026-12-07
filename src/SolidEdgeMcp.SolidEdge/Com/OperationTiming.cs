// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Diagnostics;
using System.Globalization;

namespace SolidEdgeMcp.SolidEdge.Com;

/// <summary>
/// Where the time of one tool operation goes: waiting in the dispatcher queue, connecting to or starting Solid Edge, and the work
/// itself. The tool runner puts one in <see cref="Current"/> before it runs an operation; the dispatcher and the session add to it
/// from the STA thread. An operation that never reaches the dispatcher records nothing.
/// </summary>
public sealed class OperationTiming
{
    /// <summary>A wait longer than this is logged with the name of the operation it waited behind.</summary>
    public static readonly TimeSpan BehindThreshold = TimeSpan.FromMilliseconds(100);

    private static readonly AsyncLocal<OperationTiming?> Slot = new();

    private readonly object _gate = new();
    private Phase _phase;
    private long _mark;
    private bool _used;
    private bool _closed;
    private TimeSpan _longestWait;

    private enum Phase
    {
        None,
        Connect,
        Work,
    }

    /// <summary>The timing of the operation running in this flow, or <c>null</c> outside one.</summary>
    public static OperationTiming? Current
    {
        get => Slot.Value;
        set => Slot.Value = value;
    }

    public TimeSpan Queue { get; private set; }

    public TimeSpan Connect { get; private set; }

    public TimeSpan Work { get; private set; }

    /// <summary>The operation that was running when the longest wait began.</summary>
    public string? Behind { get; private set; }

    /// <summary>Whether any call reached the dispatcher.</summary>
    public bool Used => _used;

    /// <summary>"queue 3 ms, connect 0 ms, work 12 ms"; a queue over <see cref="BehindThreshold"/> also names what it waited behind.</summary>
    public static string Format(TimeSpan queue, TimeSpan connect, TimeSpan work, string? behind)
    {
        string waited = queue > BehindThreshold && behind is not null ? $"queue {Ms(queue)} ms behind {behind}" : $"queue {Ms(queue)} ms";
        return $"{waited}, connect {Ms(connect)} ms, work {Ms(work)} ms";
    }

    /// <summary>
    /// Stops the recording (what a call that was left running adds later is ignored) and describes it; a phase still open
    /// counts up to now. Returns <c>null</c> if no call reached the dispatcher.
    /// </summary>
    public string? Summarise()
    {
        lock (_gate)
        {
            if (!_closed)
            {
                Close(_phase == Phase.Work ? Phase.Work : Phase.Connect);
                _closed = true;
            }

            return _used ? Format(Queue, Connect, Work, Behind) : null;
        }
    }

    /// <summary>The call waited in the queue (it was given up before it started).</summary>
    internal void Waited(TimeSpan wait, string? behind)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _used = true;
            Queue += wait;
            if (wait >= _longestWait)
            {
                _longestWait = wait;
                Behind = behind;
            }
        }
    }

    /// <summary>The call left the queue and began on the STA thread: connecting, until <see cref="Connected"/>.</summary>
    internal void Started(TimeSpan wait, string? behind)
    {
        Waited(wait, behind);
        lock (_gate)
        {
            if (!_closed)
            {
                _phase = Phase.Connect;
                _mark = Stopwatch.GetTimestamp();
            }
        }
    }

    /// <summary>The connect or start step ended and the work begins.</summary>
    internal void Connected()
    {
        lock (_gate)
        {
            if (!_closed && _phase == Phase.Connect)
            {
                Close(Phase.Connect);
                _phase = Phase.Work;
                _mark = Stopwatch.GetTimestamp();
            }
        }
    }

    /// <summary>
    /// The call ended. A call that never marked the end of a connect step (status, quit) is all work: only the session's own
    /// operations connect first.
    /// </summary>
    internal void Finished()
    {
        lock (_gate)
        {
            if (!_closed && _phase != Phase.None)
            {
                Close(Phase.Work);
                _phase = Phase.None;
            }
        }
    }

    private void Close(Phase into)
    {
        if (_phase == Phase.None)
        {
            return;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(_mark);
        if (into == Phase.Work)
        {
            Work += elapsed;
        }
        else
        {
            Connect += elapsed;
        }
    }

    private static string Ms(TimeSpan time) => ((long)time.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
}
