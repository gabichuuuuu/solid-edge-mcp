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

/// <summary>Read-only model queries: geometry, measurements and physical properties (mm).</summary>
[McpServerToolType]
public sealed class InspectTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_geometry", Title = "Model geometry", ReadOnly = true, OpenWorld = false)]
    [Description("""
        Geometry of a part or sheet metal body, in mm. summary (volume mm3, bounding box, face/edge/vertex counts) |
        faces (handle, type, area mm2, bounding box, outward normal of planes, radius and axis of cylinders) |
        edges (handle, type, start/end points, length, direction of lines, centre and radius of circles) |
        draft (each face's least and greatest draft, asin(normal . direction), and its class positive | negative | insufficient | mixed, with counts).
        In an assembly, an occurrence handle (se_assembly) as 'source' gives the summary or the faces/edges of its part in assembly coordinates. Those handles are tied to the occurrence: use them for se_relations and se_measure; they stay valid when the occurrence moves (query again for new coordinates).
        Face and edge handles expire when the model changes.
        Example: {"action":"faces","type":"plane","direction":[0,0,1]}.
        """)]
    public Task<CallToolResult> Geometry(
        GeometryAction action = GeometryAction.Summary,
        [Description("Feature handle (se_feature_tree: its faces or edges), face handle (its edges) or assembly occurrence handle (its part; also for summary). Default: the whole body.")] string? source = null,
        [Description("faces: all | plane | cylinder | cone | sphere | torus. edges: all | line | circle | spline | open (open: edges of one face only, the free edges of a surface).")] string type = "all",
        [Description("faces, edges: [x,y,z] filter; planar faces whose outward normal points this way, or straight edges parallel to it (e.g. [0,0,1]: top faces, vertical edges). draft: the pull direction of the mould (required).")] double[]? direction = null,
        int offset = 0,
        int limit = 100,
        [Description("draft: least draft a face needs, in degrees (0 to less than 90).")] double minDraft = 1,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_geometry";
        string name = action.ToString();
        return action switch
        {
            GeometryAction.Summary => runner.RunAsync(tool, name, c => InspectService.Summary(c, document, source), cancellationToken),
            GeometryAction.Faces => runner.RunAsync(tool, name, c => InspectService.Faces(c, document, source, type, direction, offset, limit), cancellationToken),
            GeometryAction.Edges => runner.RunAsync(tool, name, c => InspectService.Edges(c, document, source, type, direction, offset, limit), cancellationToken),
            GeometryAction.Draft => runner.RunAsync(tool, name, c => InspectService.Draft(c, document, source, direction, minDraft, offset, limit), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_measure", Title = "Measure", ReadOnly = true, OpenWorld = false)]
    [Description("""
        Measures between model elements (faces, edges, vertices, bodies, planes), in mm and degrees.
        distance (between two elements, with the points it runs between) |
        angle (between planar faces or reference planes by their normals, or straight edges by their directions) |
        normal_distance (along the normal of 'first' to an end of the edge 'second', with its x, y, z components) |
        wall_thickness (part or sheet metal, no first or second: Solid Edge's wall thickness analysis of the body: the thinnest and thickest wall and where, and the thinnest uniform wall). It measures along each point's inward normal, at the end of a wall that runs along it, so the thickest can be a wall's length; an edge, such as the open rim of a shell, can read near 0.
        In an assembly (distance, angle): occurrences, assembly planes and face or edge handles from se_geometry with 'source' = an occurrence (assembly coordinates).
        Example: {"action":"distance","first":"face:12","second":"face:15","type":"maximum"}.
        """)]
    public Task<CallToolResult> Measure(
        MeasureAction action,
        [Description("First element handle. normal_distance: a reference plane ('1'-'3' or 'xy') or a planar face.")] string? first = null,
        [Description("Second element handle. normal_distance: an edge.")] string? second = null,
        [Description("distance: minimum or maximum distance.")] DistanceType type = DistanceType.Minimum,
        [Description("normal_distance: the end of the edge 'second' measured.")] EdgeEnd at = EdgeEnd.Start,
        [Description("wall_thickness: mesh of the analysis.")] ThicknessResolution resolution = ThicknessResolution.Standard,
        [Description("wall_thickness: also report the area of the walls thinner than this, in mm.")] double? threshold = null,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        action switch
        {
            MeasureAction.Distance => runner.RunAsync("se_measure", "distance", c => InspectService.Distance(c, document, first, second, type), cancellationToken),
            MeasureAction.Angle => runner.RunAsync("se_measure", "angle", c => InspectService.Angle(c,
                first ?? throw ToolException.InvalidArgument("angle needs 'first' and 'second': element handles."),
                second ?? throw ToolException.InvalidArgument("angle needs 'second': an element handle.")), cancellationToken),
            MeasureAction.NormalDistance => runner.RunAsync("se_measure", "normal_distance", c => InspectService.NormalDistance(c, document, first, second, at), cancellationToken),
            MeasureAction.WallThickness => runner.RunAsync("se_measure", "wall_thickness", c => InspectService.WallThickness(c, document, resolution, threshold), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    [McpServerTool(Name = "se_physical", Title = "Physical properties", ReadOnly = true, OpenWorld = false)]
    [Description("Mass properties of a part or assembly. Volume (mm3), area (mm2) and centre of volume; with a density (the 'density' argument or the document material) also mass (kg), centre of gravity (mm), inertia about the global axes through the origin (kg*mm2; products of inertia as +integral of xy dm) and principal moments about the centre of gravity. An assembly uses the material of each part (no 'density', no area); mass and inertia need a density on every part (else 'partsWithoutDensity') and on the weld beads of a weldment (else 'weldBeadsWithoutDensity': se_material apply on the weldment).")]
    public Task<CallToolResult> Physical(
        [Description("Part: density in kg/m3 (e.g. 7850 for steel); default: the document's material density.")] double? density = null,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_physical", "compute", c => InspectService.Physical(c, document, density), cancellationToken);
}
