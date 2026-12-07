// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Physical threads cut into cylindrical faces.</summary>
[McpServerToolType]
public sealed class ThreadTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_thread", Title = "Physical thread", Destructive = false, OpenWorld = false)]
    [Description("""
        Cuts a physical ISO metric thread (60° profile) into a cylindrical face of a part, as a helical cutout. mm.
        Outside on a shaft: depth 0.6134 x pitch, the shaft at the nominal diameter. Inside on a hole: the hole at the minor diameter, cut out to the nominal one. For a cosmetic thread use se_hole type tapped.
        The result gives the volume removed and the one expected from the profile (section area x 2π x centroid radius x turns).
        Example: {"face":"face:12","thread":"M10","length":20}.
        """)]
    public Task<CallToolResult> Thread(
        [Description("A full cylindrical face (se_geometry faces type cylinder).")] string face,
        [Description("Metric designation: 'M10' (coarse pitch) or 'M10x1.25'.")] string? thread = null,
        [Description("Pitch in mm instead of a designation; the thread is cut on the face's own diameter.")] double? pitch = null,
        [Description("Threaded length in mm from the start end (default: the whole face). The start is the end with the lower position along the axis direction se_geometry reports.")] double? length = null,
        [Description("Start at the other end of the face.")] bool reverse = false,
        HelixHand hand = HelixHand.Right,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_thread", "add", c => FeatureService.Thread(c, document,
            new ThreadSpec(face, thread, pitch, length, reverse, hand)), cancellationToken, timeout: TimeSpan.FromMinutes(3));
}
