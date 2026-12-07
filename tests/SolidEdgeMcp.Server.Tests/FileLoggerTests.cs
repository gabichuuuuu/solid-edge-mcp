// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using Microsoft.Extensions.Logging;
using SolidEdgeMcp.Server.Infrastructure;

namespace SolidEdgeMcp.Server.Tests;

public sealed class FileLoggerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SolidEdgeMcpTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void Every_line_carries_the_process_id()
    {
        using var provider = new FileLoggerProvider(_directory, LogLevel.Information);
        ILogger logger = provider.CreateLogger("SolidEdgeMcp.Server.Infrastructure.ToolRunner");

        logger.LogInformation("op#1 se_x.y started");
        logger.LogWarning("op#1 se_x.y failed");

        string[] lines = File.ReadAllLines(Directory.EnumerateFiles(_directory, "solid-edge-mcp-*.log").Single());
        Assert.Equal(2, lines.Length);
        Assert.Contains($" INFO [pid {Environment.ProcessId}] ToolRunner: op#1 se_x.y started", lines[0], StringComparison.Ordinal);
        Assert.Contains($" WARN [pid {Environment.ProcessId}] ToolRunner: op#1 se_x.y failed", lines[1], StringComparison.Ordinal);
    }
}
