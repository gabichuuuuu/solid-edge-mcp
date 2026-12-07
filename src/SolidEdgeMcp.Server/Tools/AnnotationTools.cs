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

[McpServerToolType]
public sealed class AnnotationTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_annotation", Title = "Drawing annotations", Destructive = true, OpenWorld = false)]
    [Description("""
        Annotations of a drawing sheet. Sheet positions in mm from its lower-left corner; model points in mm pick what a view shows (as in se_dimension).
        list (sheet; kind filter) | text (text, lines split by \n, or a saved note) | requirements (title + items, numbered) | notes (saved notes) | balloon | callout (a balloon in a box) | center_mark | centerline | leader | surface_finish | datum | datum_target | datum_point | bolt_circle | corner | feature_control_frame | weld | gost_weld | delete (annotation handle).
        Annotations picked from a view take view + points (what the points pick is in 'points') and stay attached to it; each is checked and removed if wrong. Leaders end 15 mm up-right unless a position is given.
        feature_control_frame: characteristic + tolerance + datums, or text = the frame in Solid Edge codes; rows add up to 3 more rows. With view + points it sits on a leader from that edge, position = the frame; with only position it is a free frame.
        Example: {"action":"feature_control_frame","view":"drawing_view:2","points":[100,30,20],"characteristic":"flatness","tolerance":"0.05"}.
        """)]
    public Task<CallToolResult> Annotation(
        AnnotationAction action,
        [Description("Drawing view handle (all actions that take points).")] string? view = null,
        [Description("Model points [x1, y1, z1, ...] in mm that pick the edges, vertices or circles in the view. balloon, callout: a point on an edge, a vertex or a circle. center_mark: the centre of a circle, or a point on it. centerline: on two circles (centre to centre) or two straight edges (mid line). leader: the start. bolt_circle: three hole centres. Others: a point on the edge.")] double[]? points = null,
        [Description("Sheet point [x, y] in mm. text, requirements: the text box corner. balloon, callout: its centre. leader: the free end. surface_finish, datum, datum_target, corner, weld, gost_weld: on a leader (the start of the reference line). feature_control_frame: the frame.")] double[]? position = null,
        [Description("text, balloon, callout: the text (a balloon's item number or label). surface_finish: roughness, e.g. 'Ra 3.2'. datum: the letter. datum_target: e.g. 'A1'. corner: deviation in mm, e.g. \"+0.3\", or \"upper|lower\" as \"-0.1|-0.3\". weld: size, e.g. 'a5'. gost_weld: 'above' or 'above|below' the shelf. feature_control_frame: the whole frame in Solid Edge codes (cells split by %VB, e.g. '%PO%VB%DI0.1%MC%VBA').")] string? text = null,
        [Description("surface_finish: symbol type; machined means material removal required.")] SurfaceFinishType finish = SurfaceFinishType.Machined,
        [Description("feature_control_frame: geometric characteristic.")] GeometricCharacteristic? characteristic = null,
        [Description("feature_control_frame: tolerance value, e.g. '0.05'; '⌀0.1' or 'Ø0.1' gives a diameter zone; %MC / %LC add the maximum / least material symbol.")] string? tolerance = null,
        [Description("feature_control_frame: datum labels in order, e.g. [\"A\",\"B\"].")] string[]? datums = null,
        [Description("feature_control_frame: up to 3 rows below the first, cells split by '|': 'perpendicularity|0.02|A', or with composite '⌀0.05|A'.")] string[]? rows = null,
        [Description("feature_control_frame: composite frame, the rows share the characteristic cell of the first row.")] bool composite = false,
        [Description("weld: weld type.")] WeldType weld = WeldType.Fillet,
        [Description("weld: side of the reference line: arrow (below), other (above) or both.")] WeldSide weldSide = WeldSide.Arrow,
        [Description("weld, gost_weld: weld all around (circle at the bend of the leader).")] bool allAround = false,
        [Description("weld, gost_weld: field weld (flag).")] bool field = false,
        [Description("text: name of a saved note (action 'notes') to place instead of 'text'.")] string? note = null,
        [Description("requirements: the title above the list (default 'TECHNICAL REQUIREMENTS').")] string? title = null,
        [Description("requirements: the requirements, one line each, numbered 1., 2., ... in order.")] string[]? items = null,
        [Description("list: only this kind.")] AnnotationKind? kind = null,
        [Description("delete: annotation handle.")] string? annotation = null,
        [Description("Sheet handle or name (default: the active sheet).")] string? sheet = null,
        int offset = 0,
        int limit = 100,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_annotation";
        string act = Snake(action);
        return action switch
        {
            AnnotationAction.List => runner.RunAsync(tool, act, c => DrawingService.Annotations(c, document, sheet, kind, offset, limit), cancellationToken),
            AnnotationAction.Text => runner.RunAsync(tool, act, c => DrawingService.AddText(c, document, sheet, text, position, note), cancellationToken),
            AnnotationAction.Requirements => runner.RunAsync(tool, act, c => DrawingService.AddRequirements(c, document, sheet, title, items, position), cancellationToken),
            AnnotationAction.Notes => runner.RunAsync(tool, act, DrawingService.SavedNotes, cancellationToken),
            AnnotationAction.Balloon => runner.RunAsync(tool, act, c => DrawingService.AddBalloon(c, view, points, position, text, callout: false), cancellationToken),
            AnnotationAction.Callout => runner.RunAsync(tool, act, c => DrawingService.AddBalloon(c, view, points, position, text, callout: true), cancellationToken),
            AnnotationAction.CenterMark => runner.RunAsync(tool, act, c => DrawingService.AddCenterMark(c, view, points), cancellationToken),
            AnnotationAction.Centerline => runner.RunAsync(tool, act, c => DrawingService.AddCenterLine(c, view, points), cancellationToken),
            AnnotationAction.Leader => runner.RunAsync(tool, act, c => DrawingService.AddLeader(c, view, points, position), cancellationToken),
            AnnotationAction.SurfaceFinish => runner.RunAsync(tool, act, c => DrawingService.AddSurfaceFinish(c, view, points, position, text, finish), cancellationToken),
            AnnotationAction.Corner => runner.RunAsync(tool, act, c => DrawingService.AddCorner(c, view, points, position, text), cancellationToken),
            AnnotationAction.Datum => runner.RunAsync(tool, act, c => DrawingService.AddDatum(c, view, points, position, text), cancellationToken),
            AnnotationAction.FeatureControlFrame => runner.RunAsync(tool, act, c => DrawingService.AddFeatureControlFrame(c, document, sheet, view, points, position,
                characteristic, tolerance, datums, text, rows, composite), cancellationToken),
            AnnotationAction.GostWeld => runner.RunAsync(tool, act, c => DrawingService.AddGostWeld(c, view, points, position, text, allAround, field), cancellationToken),
            AnnotationAction.Weld => runner.RunAsync(tool, act, c => DrawingService.AddWeld(c, view, points, position, weld, weldSide, text, allAround, field), cancellationToken),
            AnnotationAction.BoltCircle => runner.RunAsync(tool, act, c => DrawingService.AddBoltCircle(c, view, points), cancellationToken),
            AnnotationAction.DatumTarget => runner.RunAsync(tool, act, c => DrawingService.AddDatumTarget(c, view, points, position, text), cancellationToken),
            AnnotationAction.DatumPoint => runner.RunAsync(tool, act, c => DrawingService.AddDatumPoint(c, view, points), cancellationToken),
            AnnotationAction.Delete => runner.RunAsync(tool, act, c => DrawingService.DeleteAnnotation(c, annotation), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
