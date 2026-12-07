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

/// <summary>PMI (3D) annotations of parts and sheet metal, attached to the edges of the model.</summary>
[McpServerToolType]
public sealed class PmiAnnotationTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_pmi_annotation", Title = "PMI annotations (3D)", Destructive = true, OpenWorld = false)]
    [Description("""
        3D (PMI) annotations of a part or sheet metal document, attached to its edges. Model points in mm.
        list (kind filter) | text (lines split by \n) | balloon | callout | leader | datum | datum_target | datum_point | surface_finish | feature_control_frame (rows, composite as in se_annotation) | weld | gost_weld | corner | center_mark | centerline | bolt_circle | move (annotation + position: its leader end, or a text, goes there; datum frames keep their leader square to the edge) | delete.
        Each new annotation is checked (attached to its edge, content and leader end read back) and removed if wrong. PMI dimensions: se_pmi dimension.
        Example: {"action":"feature_control_frame","plane":"3","points":[50,0,20],"characteristic":"flatness","tolerance":"0.05"}.
        """)]
    public Task<CallToolResult> PmiAnnotation(
        PmiAnnotationAction action,
        [Description("The plane the annotation is drawn parallel to, through the picked point: '1'-'3' or a reference plane handle; default: the locked PMI plane (se_pmi plane). move of a text: the text's own plane.")] string? plane = null,
        [Description("Model points [x1, y1, z1, ...] in mm on the edges to annotate (at an edge's end: the vertex). datum_point: a vertex or a point on an edge. center_mark: on a circular edge. centerline: on two straight edges (mid line) or two circular edges (centre to centre). bolt_circle: on three hole edges.")] double[]? points = null,
        [Description("Model point [x, y, z] in mm: where the leader ends (the balloon or symbol), projected onto the plane; default 15 mm along the plane's x and y. text: where the text goes. datum, datum_target, surface_finish: on a leader. move: the new place.")] double[]? position = null,
        [Description("text, balloon, callout: the text. datum: the letter. datum_target: e.g. 'A1'. surface_finish: roughness, e.g. 'Ra 3.2'. weld: size, e.g. 'a5'. gost_weld: 'above' or 'above|below' the shelf. corner: deviation in mm, '+0.3' or 'upper|lower'. feature_control_frame: the whole frame in Solid Edge codes.")] string? text = null,
        [Description("surface_finish: symbol type.")] SurfaceFinishType finish = SurfaceFinishType.Machined,
        [Description("feature_control_frame: geometric characteristic.")] GeometricCharacteristic? characteristic = null,
        [Description("feature_control_frame: tolerance value, e.g. '0.05'; '⌀0.1' or 'Ø0.1' gives a diameter zone.")] string? tolerance = null,
        [Description("feature_control_frame: datum labels in order, e.g. [\"A\",\"B\"].")] string[]? datums = null,
        [Description("feature_control_frame: up to 3 rows below the first, cells split by '|': 'perpendicularity|0.02|A'.")] string[]? rows = null,
        [Description("feature_control_frame: composite frame (the rows share the first characteristic).")] bool composite = false,
        [Description("weld: weld type.")] WeldType weld = WeldType.Fillet,
        [Description("weld: arrow, other or both sides.")] WeldSide weldSide = WeldSide.Arrow,
        [Description("weld, gost_weld: weld all around.")] bool allAround = false,
        [Description("weld, gost_weld: field weld.")] bool field = false,
        [Description("list: only this kind.")] AnnotationKind? kind = null,
        [Description("move, delete: annotation handle.")] string? annotation = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        var spec = new PmiAnnotationSpec(action, plane, points, position, text, finish, characteristic, tolerance, datums, rows,
            composite, weld, weldSide, allAround, field, annotation, kind);
        return runner.RunAsync("se_pmi_annotation", Snake(action), c => PmiAnnotationService.Run(c, document, spec), cancellationToken);
    }
}
