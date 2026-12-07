// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Structural frames and pipes of an assembly.</summary>
[McpServerToolType]
public sealed class FrameTools(ToolRunner runner, PathGuard guard)
{
    [McpServerTool(Name = "se_frame", Title = "Structural frames and pipes", Destructive = true, OpenWorld = false)]
    [Description("""
        Structural frames and pipes in an assembly, along a polyline of points (mm, assembly coordinates; one line segment per pair) or along 'lines' drawn with se_sketch line in the assembly.
        library (frame sections, or pipes and fittings, installed with Solid Edge, or the parts of a folder of your own) |
        list (frames with their total cut length, the cut length of each member (sectionCutLengths, in member order) and members, pipes with their segments and fittings) |
        frame (one member per segment, each an occurrence of the section; endCondition at the corners: miter | butt1 | butt2 | none) | pipe (pipe part; elbow at corners, tee, cross, coupling) | delete (a frame or pipe, with its members or segments) |
        repair (an assembly whose frames were made before any assembly feature, outside se_frame, where Solid Edge refuses assembly features: makes its frames again so that they work).
        Library parts are copied into the work folder and used from there. Members and segments report their boundingBox in the assembly; se_geometry with a member occurrence gives its real faces (e.g. for se_assembly_feature fillet_weld).
        A frame or pipe that makes no member or segment is removed.
        Example: {"action":"frame","section":"DIN/Square Tubing/SquareTubing 20x20x1.6","points":[0,0,0,500,0,0,500,300,0]}.
        """)]
    public Task<CallToolResult> Frame(
        FrameAction action,
        [Description("library: frame sections or pipes and fittings.")] FrameLibrary kind = FrameLibrary.Frames,
        [Description("library: only names containing this text.")] string? filter = null,
        [Description("library: a folder of your own with section or pipe parts (allowed folders), instead of the installed library.")] string? folder = null,
        [Description("frame: section part, a library name (e.g. 'DIN/Square Tubing/SquareTubing 20x20x1.6') or the absolute path of a part of your own.")] string? section = null,
        [Description("frame, pipe: polyline [x1,y1,z1, x2,y2,z2, ...] in mm (at least 2 points).")] double[]? points = null,
        [Description("frame, pipe: line handles from se_sketch line in the assembly, instead of points.")] string[]? lines = null,
        [Description("frame: end treatment at the corners where members meet (default: Solid Edge's).")] FrameEndCondition? endCondition = null,
        [Description("pipe: outside diameter in mm, e.g. 114.3 for DIN 100.")] double? diameter = null,
        [Description("pipe: pipe part (library name, e.g. 'DIN/Pipe/Pipe_100_mm', or absolute path).")] string? pipe = null,
        [Description("pipe: elbow part (e.g. 'DIN/Fitting/Butt/Butt_Elbow90_100_mm'), needed where the path turns.")] string? elbow = null,
        [Description("pipe: tee part.")] string? tee = null,
        [Description("pipe: cross part.")] string? cross = null,
        [Description("pipe: coupling part.")] string? coupling = null,
        [Description("frame, pipe: name of the new frame or pipe; delete: the name.")] string? name = null,
        [Description("library: results to skip.")] int offset = 0,
        [Description("library: maximum results.")] int limit = 100,
        [Description("Default: the active assembly; the 'lines' handles do not choose it.")] string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_frame";
        string act = Snake(action);
        (string Name, string? Value)[] files = action == FrameAction.Frame
            ? [("section", section)]
            : [("pipe", pipe), ("elbow", elbow), ("tee", tee), ("cross", cross), ("coupling", coupling)];
        Action precheck = () =>
        {
            foreach ((string argument, string? file) in files)
            {
                if (file is not null && Path.IsPathFullyQualified(file))
                {
                    guard.Check(file, argument);
                }
            }
        };
        return action switch
        {
            FrameAction.Library => runner.RunAsync(tool, act, c => FrameService.Library(c, kind, filter, offset, limit, folder), cancellationToken,
                precheck: folder is null ? null : () => guard.Check(folder, "folder")),
            FrameAction.List => runner.RunAsync(tool, act, c => FrameService.List(c, document), cancellationToken),
            FrameAction.Frame => runner.RunAsync(tool, act, c => FrameService.Frame(c, document, section, points, lines,
                endCondition, name), cancellationToken, precheck: precheck),
            FrameAction.Pipe => runner.RunAsync(tool, act, c => FrameService.Pipe(c, document, diameter, points, lines,
                new PipeParts(pipe, elbow, tee, cross, coupling), name), cancellationToken, precheck: precheck),
            FrameAction.Delete => runner.RunAsync(tool, act, c => FrameService.Delete(c, document, name), cancellationToken),
            FrameAction.Repair => runner.RunAsync(tool, act, c => FrameService.Repair(c, document), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
