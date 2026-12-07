// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Editing of sketch and drawing sheet geometry, as the sketch editing commands do.</summary>
[McpServerToolType]
public sealed class SketchEditTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_sketch_edit", Title = "Sketch editing", Destructive = true, OpenWorld = false)]
    [Description("""
        Edits the 2D elements of a sketch (before 'close') or of a drawing sheet, as the sketch editing commands do; mm and degrees (counter-clockwise positive). elements: handles from se_sketch (draw actions, info).
        move | rotate | scale | mirror: copy=true edits copies (default for mirror) and returns their handles, connected like the originals. Elements tied by relations move as a set, keeping the relations among them: include every element they are tied to (a rectangle: its four lines).
        trim | extend | split | corner (both elements are trimmed or extended to meet) | offset (the whole connected chain is offset) | construction (true = construction geometry, not part of the profile) | pattern_rectangular | pattern_circular | delete.
        Sheets only: order (drawing order) | group (returns the group handle) | ungroup. construction and patterns: sketches only.
        Each result is measured; edited and new elements come back with their geometry (a trimmed circle becomes an arc with a new handle).
        Example: {"action":"mirror","sketch":"sketch:5","elements":["line2d:7","arc2d:8"],"line":[0,0,0,10]}.
        """)]
    public Task<CallToolResult> SketchEdit(
        SketchEditAction action,
        [Description("Sketch handle, or a drawing sheet / drawing document handle.")] string? sketch = null,
        [Description("Handles of the elements to edit (corner: the two elements; group: 2 or more).")] string[]? elements = null,
        [Description("trim, extend, split: handle of the element; ungroup: the group (none: every group of the sheet).")] string? element = null,
        [Description("trim: 1-2 elements that cut the element; extend: the element to reach.")] string[]? bounds = null,
        [Description("move: displacement [dx, dy] in mm.")] double[]? delta = null,
        [Description("rotate, scale, pattern_circular: centre [x, y] in mm.")] double[]? center = null,
        [Description("rotate: degrees; pattern_circular: sweep from the original (default 360 = evenly round, negative = clockwise); pattern_rectangular: direction of the columns (default 0).")] double? angle = null,
        [Description("scale: factor (> 0) about 'center'.")] double? factor = null,
        [Description("mirror: two points of the mirror line [x1, y1, x2, y2] in mm.")] double[]? line = null,
        [Description("move, rotate, scale, mirror: edit copies and keep the originals (default false; mirror: true).")] bool? copy = null,
        [Description("trim: a point on the part to remove; extend: a point near the end to extend; split: the point; offset: a point on the chain. [x, y] in mm.")] double[]? at = null,
        [Description("corner: a point on the part of each element to keep [x1, y1, x2, y2] in mm.")] double[]? keep = null,
        [Description("offset: a point on the side of the copy [x, y] in mm.")] double[]? side = null,
        [Description("offset: distance in mm (symmetric: on each side, width = 2 x distance).")] double? distance = null,
        [Description("offset: Symmetric Offset, a copy on each side of the chain (default false).")] bool symmetric = false,
        [Description("offset with symmetric, the caps of an open chain: arc (a half circle round each end, default), line or none.")] OffsetCap cap = OffsetCap.Arc,
        [Description("pattern_rectangular: columns; pattern_circular: occurrences round the centre; both with the original.")] int? count = null,
        [Description("pattern_rectangular: rows (default 1).")] int? rows = null,
        [Description("pattern_rectangular: [dx, dy] in mm between columns and between rows; negative = to the left / down.")] double[]? spacing = null,
        [Description("construction: true = construction geometry, false = normal geometry (default true).")] bool? value = null,
        [Description("order: front, back, forward (one step up) or backward (one step down).")] DrawOrder? to = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_sketch_edit";
        string act = Snake(action);
        string handle = ToolRunner.Require(sketch, "sketch", act);
        return action switch
        {
            SketchEditAction.Move => runner.RunAsync(tool, act, c => SketchService.Move(c, handle, elements, delta, copy ?? false), cancellationToken),
            SketchEditAction.Rotate => runner.RunAsync(tool, act, c => SketchService.Rotate(c, handle, elements, center, angle, copy ?? false), cancellationToken),
            SketchEditAction.Scale => runner.RunAsync(tool, act, c => SketchService.Scale(c, handle, elements, center, factor, copy ?? false), cancellationToken),
            SketchEditAction.Mirror => runner.RunAsync(tool, act, c => SketchService.Mirror(c, handle, elements, line, copy ?? true), cancellationToken),
            SketchEditAction.Trim => runner.RunAsync(tool, act, c => SketchService.Trim(c, handle,
                ToolRunner.Require(element, "element", act), at, bounds), cancellationToken),
            SketchEditAction.Extend => runner.RunAsync(tool, act, c => SketchService.Extend(c, handle,
                ToolRunner.Require(element, "element", act), at, bounds), cancellationToken),
            SketchEditAction.Split => runner.RunAsync(tool, act, c => SketchService.Split(c, handle,
                ToolRunner.Require(element, "element", act), at), cancellationToken),
            SketchEditAction.Corner => runner.RunAsync(tool, act, c => SketchService.Corner(c, handle, elements, keep), cancellationToken),
            SketchEditAction.Offset => runner.RunAsync(tool, act, c => SketchService.Offset(c, handle, at, side, distance, symmetric, cap), cancellationToken),
            SketchEditAction.Construction => runner.RunAsync(tool, act, c => SketchService.Construction(c, handle, elements, value ?? true), cancellationToken),
            SketchEditAction.PatternRectangular => runner.RunAsync(tool, act, c => SketchService.RectangularPattern(c, handle, elements, count, rows, spacing, angle), cancellationToken),
            SketchEditAction.PatternCircular => runner.RunAsync(tool, act, c => SketchService.CircularPattern(c, handle, elements, center, count, angle), cancellationToken),
            SketchEditAction.Delete => runner.RunAsync(tool, act, c => SketchService.DeleteElements(c, handle, elements), cancellationToken),
            SketchEditAction.Order => runner.RunAsync(tool, act, c => SketchService.Order(c, handle, elements, to), cancellationToken),
            SketchEditAction.Group => runner.RunAsync(tool, act, c => SketchService.Group(c, handle, elements), cancellationToken),
            SketchEditAction.Ungroup => runner.RunAsync(tool, act, c => SketchService.Ungroup(c, handle, element), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
