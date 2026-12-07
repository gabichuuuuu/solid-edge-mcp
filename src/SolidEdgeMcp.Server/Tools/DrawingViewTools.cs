// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Display of a drawing view (its Properties dialog), broken views and conversion to 2D.</summary>
[McpServerToolType]
public sealed class DrawingViewTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_drawing_view", Title = "Drawing view display", Destructive = true, OpenWorld = false)]
    [Description("""
        Display of a drawing view (handle from se_drawing views), as in its Properties dialog.
        display (view or views) | set_display (view or views + property + value) | breaks | add_break (direction, from, to) | set_broken (broken) | remove_break (index) | broken_out (points + depth: that area is cut away and hatched) | to2d (the view becomes plain 2D elements and no longer follows the model) | alternates (the alternate positions an assembly view shows and can show) | add_alternate, remove_alternate (member: another position drawn as a phantom) | centerlines (centre lines of cylinders and centre marks of circles and arcs; returns the added ones) | remove_centerlines | activation (whether the drawing's views are active) | hide_edges, show_edges (points) | clear_edges (all back to the view's display).
        set_display: a view property (Shading, DisplayCaption) is read back and skipped if already equal. A model member property (ShowHiddenEdges, ShowTangentEdges, DisplayAsReference, DisplayType (seHidePart hides a part), VisibleEdgeStyleName) is set on the top member, which reaches the parts of an assembly, or on 'member'. Solid Edge does not report member values, so the edges before and after show the effect. Defaults_* only apply to members added later.
        Example: {"action":"set_display","view":"drawing_view:3","property":"ShowHiddenEdges","value":false}.
        """)]
    public Task<CallToolResult> DrawingView(
        DrawingViewAction action,
        [Description("Drawing view handle (se_drawing views).")] string? view = null,
        [Description("display, set_display: several view handles, one entry each in the result; instead of 'view'.")] string[]? views = null,
        [Description("display: names of the view properties to read (any case); default every one that has a value.")] string[]? properties = null,
        [Description("display: summary (default: properties with a value, model members, graphics) or full, which adds 'edges' (segments drawn by line style, e.g. {\"Visible\":4,\"Hidden\":2}; slow on views with thousands), readOnly and memberProperties.")] DisplayDetail? detail = null,
        [Description("set_display: property name from display (view properties) or display detail full (member ones).")] string? property = null,
        [Description("set_display: new value. Booleans, numbers in API units (metres), colours '#RRGGBB', enumerations by name or its end.")] JsonElement? value = null,
        [Description("set_display: model member number (from display) or component/file name; default the top members. add_alternate, remove_alternate: the alternate position.")] string? member = null,
        [Description("add_break: vertical lines (they shorten the view horizontally) or horizontal lines.")] BreakDirection? direction = null,
        [Description("add_break: position in mm on the sheet of the first break line (x for vertical lines, y for horizontal).")] double? from = null,
        [Description("add_break: position in mm on the sheet of the second break line.")] double? to = null,
        [Description("add_break: shape of the break lines (default straight).")] BreakShape? shape = null,
        [Description("add_break: gap in mm left between the two halves on the sheet.")] double? gap = null,
        [Description("set_broken: true shows the breaks, false shows the whole view.")] bool? broken = null,
        [Description("remove_break: break number from breaks (1-based).")] int? index = null,
        [Description("broken_out: corners of the outline [x1, y1, z1, ...] in mm, model points seen in the view (3 or more). hide_edges, show_edges: a model point on each edge.")] double[]? points = null,
        [Description("broken_out: depth of the cut in mm from the front of the part.")] double? depth = null,
        [Description("centerlines: also join centre marks in line with centre lines.")] bool connect = false,
        [Description("activation: true activates the drawing views, false inactivates them; omit to read.")] bool? active = null,
        [Description("activation: draft document handle; default: the document of 'view' or the active one.")] string? document = null,
        int offset = 0,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_drawing_view";
        string act = Snake(action);
        return action switch
        {
            DrawingViewAction.Display => runner.RunAsync(tool, act, c => DrawingService.ViewDisplay(c, view, views, properties, detail ?? DisplayDetail.Summary, offset, limit), cancellationToken),
            DrawingViewAction.SetDisplay => runner.RunAsync(tool, act, c => DrawingService.SetViewDisplay(c, view, views, property, value, member), cancellationToken),
            DrawingViewAction.Breaks => runner.RunAsync(tool, act, c => DrawingService.Breaks(c, view), cancellationToken),
            DrawingViewAction.BrokenOut => runner.RunAsync(tool, act, c => DrawingService.AddBrokenOut(c, view, points, depth), cancellationToken),
            DrawingViewAction.AddBreak => runner.RunAsync(tool, act, c => DrawingService.AddBreak(c, view,
                ToolRunner.RequireValue(direction, "direction", act), ToolRunner.RequireValue(from, "from", act),
                ToolRunner.RequireValue(to, "to", act), shape, gap), cancellationToken),
            DrawingViewAction.SetBroken => runner.RunAsync(tool, act, c => DrawingService.SetBroken(c, view,
                ToolRunner.RequireValue(broken, "broken", act)), cancellationToken),
            DrawingViewAction.RemoveBreak => runner.RunAsync(tool, act, c => DrawingService.RemoveBreak(c, view,
                ToolRunner.RequireValue(index, "index", act)), cancellationToken),
            DrawingViewAction.Alternates => runner.RunAsync(tool, act, c => DrawingService.Alternates(c, view), cancellationToken),
            DrawingViewAction.AddAlternate => runner.RunAsync(tool, act, c => DrawingService.SetAlternate(c, view, member, add: true), cancellationToken),
            DrawingViewAction.RemoveAlternate => runner.RunAsync(tool, act, c => DrawingService.SetAlternate(c, view, member, add: false), cancellationToken),
            DrawingViewAction.To2d => runner.RunAsync(tool, act, c => DrawingService.To2d(c, view), cancellationToken),
            DrawingViewAction.Centerlines => runner.RunAsync(tool, act, c => DrawingService.AutoCenterlines(c, view, connect, remove: false), cancellationToken),
            DrawingViewAction.RemoveCenterlines => runner.RunAsync(tool, act, c => DrawingService.AutoCenterlines(c, view, connect, remove: true), cancellationToken),
            DrawingViewAction.Activation => runner.RunAsync(tool, act, c => DrawingService.ViewActivation(c, document, view, active), cancellationToken),
            DrawingViewAction.HideEdges => runner.RunAsync(tool, act, c => DrawingService.EdgeOverride(c, view, points, "hide"), cancellationToken),
            DrawingViewAction.ShowEdges => runner.RunAsync(tool, act, c => DrawingService.EdgeOverride(c, view, points, "show"), cancellationToken),
            DrawingViewAction.ClearEdges => runner.RunAsync(tool, act, c => DrawingService.EdgeOverride(c, view, null, "clear"), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
