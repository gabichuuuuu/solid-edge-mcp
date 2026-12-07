// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Sketches and reference planes (ordered modelling). Coordinates in mm.</summary>
[McpServerToolType]
public sealed class SketchTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_sketch", Title = "Sketch (profile)", Destructive = true, OpenWorld = false)]
    [Description("""
        2D sketches (profiles) for features, in mm, in the sketch's own x/y. On drawings pass a sheet (se_drawing sheets) or drawing handle as 'sketch' (x/y from its lower-left corner); create, axis, close, project, delete and blocks are model-only.
        create (plane) returns the handle and the frame (origin, xAxis, yAxis, normal). On a face the origin is not the model's: model point P -> x = (P - origin)·xAxis, y = (P - origin)·yAxis. In an assembly, an assembly plane gives a sketch for se_assembly_feature and layout = true an assembly layout.
        Draw: line | rectangle | polyline | polygon | circle | arc | ellipse | spline | conic | point.
        fillet, chamfer (two elements at a corner; both trim) | project (se_geometry edges, linked) | axis (element = line: se_revolve axis, set before close; a profile side becomes a copy) | close (validates closed loops, or one open chain with open=true; then fully defines the sketch in place from relations, sizes, angles and position taken from 'elements', model edges, base planes or the enclosing contour; required before a feature) | info (frame, fullyDefined, counts, elements with handle and geometry) | delete | tear_off (closed part sketch: a linked copy with the same x/y on 'plane').
        Blocks: blocks | create_block (elements; an occurrence replaces them) | place_block | delete_block.
        Example: create {"plane":"1"}, rectangle {"sketch":"sketch:5","points":[0,0,100,50]}, close, then se_extrude.
        """)]
    public Task<CallToolResult> Sketch(
        SketchAction action,
        [Description("All actions except create: sketch handle, or a drawing sheet / drawing document handle for the drawing actions and info.")] string? sketch = null,
        [Description("create, tear_off: 'xy', 'yz', 'xz' (the base plane with that orientation in any template), '1'-'3' (the template's base planes), or a refplane / planar face handle.")] string? plane = null,
        [Description("line, rectangle (opposite corners), polyline, spline (at least 3), conic, point: flat list of coordinates in mm [x1,y1,x2,y2,...]; conic: [start, end, control], control = where the end tangents meet. fillet, chamfer: optional point [x,y] inside the corner (default for two lines: their common corner).")] double[]? points = null,
        [Description("circle, arc, ellipse, polygon: centre [x,y] in mm; create_block: block origin; place_block: where the block origin goes.")] double[]? center = null,
        [Description("circle, fillet: radius; ellipse: semi-major axis; polygon: centre to each vertex; in mm.")] double? radius = null,
        [Description("polygon: number of sides (3-100).")] int? sides = null,
        [Description("arc: start point [x,y] in mm.")] double[]? start = null,
        [Description("arc: end point [x,y] in mm; the arc runs counter-clockwise from start.")] double[]? end = null,
        [Description("ellipse: semi-minor axis in mm (radius is the semi-major axis).")] double? minorRadius = null,
        [Description("ellipse: angle of the major axis from the sketch x axis; polygon: angle of the first vertex; place_block: rotation; in degrees (default 0).")] double? angle = null,
        [Description("conic: shape between 0 and 1 (0.5 parabola, less an ellipse, more a hyperbola; default 0.5).")] double? rho = null,
        [Description("axis: handle of a line of the sketch.")] string? element = null,
        [Description("fillet, chamfer: the two sketch elements (chamfer: two lines unless 'points' gives the corner); project: model edge handles; close: lines to place the sketch from first (model edges brought in with project, construction lines); create_block: the elements to put in the block.")] string[]? elements = null,
        [Description("chamfer: one setback in mm from the corner (equal) or two (along the first and the second line).")] double[]? setbacks = null,
        [Description("polyline, spline: close the shape (polyline default true, spline false).")] bool? closed = null,
        [Description("close: validate one open chain instead of closed loops.")] bool open = false,
        [Description("create in an assembly: make a 2D layout of the assembly instead of a sketch for assembly features.")] bool layout = false,
        [Description("create_block, place_block, delete_block: block name.")] string? name = null,
        [Description("place_block: scale factor (default 1).")] double? scale = null,
        [Description("create: document to sketch in; default: the active one.")] string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_sketch";
        string op = action.ToString();
        if (action == SketchAction.Create)
        {
            string target = ToolRunner.Require(plane, "plane", "create");
            return runner.RunAsync(tool, op, c => SketchService.Create(c, document, target, layout), cancellationToken);
        }

        string handle = ToolRunner.Require(sketch, "sketch", Snake(action));
        return action switch
        {
            SketchAction.Line => runner.RunAsync(tool, op, c => SketchService.Line(c, handle, points), cancellationToken),
            SketchAction.Rectangle => runner.RunAsync(tool, op, c => SketchService.Rectangle(c, handle, points), cancellationToken),
            SketchAction.Polyline => runner.RunAsync(tool, op, c => SketchService.Polyline(c, handle, points, closed ?? true), cancellationToken),
            SketchAction.Polygon => runner.RunAsync(tool, op, c => SketchService.Polygon(c, handle, center, radius, sides, angle), cancellationToken),
            SketchAction.Circle => runner.RunAsync(tool, op, c => SketchService.Circle(c, handle, center, radius), cancellationToken),
            SketchAction.Arc => runner.RunAsync(tool, op, c => SketchService.Arc(c, handle, center, start, end), cancellationToken),
            SketchAction.Ellipse => runner.RunAsync(tool, op, c => SketchService.Ellipse(c, handle, center, radius, minorRadius, angle), cancellationToken),
            SketchAction.Spline => runner.RunAsync(tool, op, c => SketchService.Spline(c, handle, points, closed ?? false), cancellationToken),
            SketchAction.Conic => runner.RunAsync(tool, op, c => SketchService.Conic(c, handle, points, rho), cancellationToken),
            SketchAction.Point => runner.RunAsync(tool, op, c => SketchService.Point(c, handle, points), cancellationToken),
            SketchAction.Fillet => runner.RunAsync(tool, op, c => SketchService.Fillet(c, handle, elements, radius, points), cancellationToken),
            SketchAction.Chamfer => runner.RunAsync(tool, op, c => SketchService.Chamfer(c, handle, elements, setbacks, points), cancellationToken),
            SketchAction.Project => runner.RunAsync(tool, op, c => SketchService.Project(c, handle, elements), cancellationToken),
            SketchAction.Axis => runner.RunAsync(tool, op, c => SketchService.Axis(c, handle, ToolRunner.Require(element, "element", "axis")), cancellationToken),
            SketchAction.Close => runner.RunAsync(tool, op, c => SketchService.Close(c, handle, open, elements), cancellationToken),
            SketchAction.Info => runner.RunAsync(tool, op, c => SketchService.Info(c, handle), cancellationToken),
            SketchAction.Delete => runner.RunAsync(tool, op, c => SketchService.Delete(c, handle), cancellationToken),
            SketchAction.TearOff => runner.RunAsync(tool, op, c => SketchService.TearOff(c, handle, plane), cancellationToken),
            SketchAction.Blocks => runner.RunAsync(tool, op, c => SketchService.Blocks(c, handle), cancellationToken),
            SketchAction.CreateBlock => runner.RunAsync(tool, op, c => SketchService.CreateBlock(c, handle, name, elements, center), cancellationToken),
            SketchAction.PlaceBlock => runner.RunAsync(tool, op, c => SketchService.PlaceBlock(c, handle, name, center, scale, angle), cancellationToken),
            SketchAction.DeleteBlock => runner.RunAsync(tool, op, c => SketchService.DeleteBlock(c, handle, name), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_sketch_constraint", Title = "Sketch relations and dimensions", Destructive = true, OpenWorld = false)]
    [Description("""
        Geometric relations and driving dimensions of a sketch (before 'close') or of the 2D geometry of a drawing sheet; Solid Edge moves the geometry to satisfy them. elements: handles returned by se_sketch.
        relation | dimension (returns the variable name, to change the size later or drive it by a formula with se_variables set, e.g. formula 'Dext') | list (relations with type, elements, keypoint and point; dimensions with their variables) | delete | autoscale (as Auto-Scale Sketch: scales the whole sketch so that a driving length dimension takes the value, while it is the sketch's only driving dimension).
        Example: {"action":"dimension","sketch":"sketch:5","dimension":"length","elements":["line2d:7"],"value":80}.
        """)]
    public Task<CallToolResult> SketchConstraint(
        SketchConstraintAction action,
        [Description("relation, dimension, list: sketch or drawing sheet handle.")] string? sketch = null,
        [Description("relation: horizontal, vertical, fix (one element) | parallel, perpendicular, equal, tangent, concentric, colinear (two elements) | connect (two elements + keypoints [i1,i2]) | symmetric (the symmetry line, then two elements).")] SketchRelation? relation = null,
        [Description("dimension: length (line) | radius | diameter (circle or arc) | distance (true distance between two elements: parallel lines, point or centre to line, or points; circles and arcs by their centre, or by keypoints [i1,i2]) | angle (two lines: the angle inside the corner they form, 0-180; the variable stores Solid Edge's counter-clockwise angle from the first line's direction to the second's, returned as variableValue).")] SketchDimension? dimension = null,
        [Description("relation, dimension: handles of the sketch elements, in the order the type needs.")] string[]? elements = null,
        [Description("connect, distance: keypoint index per element (optional for distance). Lines: 0 start, 1 end, 2 middle; circles: 0 centre; arcs: 0 centre, 1 start, 2 end.")] int[]? keypoints = null,
        [Description("dimension: size in mm (angle: degrees); omitted locks the current size. autoscale: the new size in mm.")] double? value = null,
        [Description("delete: relation or dimension handle; autoscale: a driving length dimension handle.")] string? constraint = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_sketch_constraint";
        string name = Snake(action);
        if (action == SketchConstraintAction.Delete)
        {
            string target = ToolRunner.Require(constraint, "constraint", "delete");
            return runner.RunAsync(tool, name, c => SketchService.DeleteConstraint(c, target), cancellationToken);
        }

        if (action == SketchConstraintAction.Autoscale)
        {
            string target = ToolRunner.Require(constraint, "constraint", "autoscale");
            return runner.RunAsync(tool, name, c => SketchService.AutoScale(c, target, value), cancellationToken);
        }

        string handle = ToolRunner.Require(sketch, "sketch", name);
        return action switch
        {
            SketchConstraintAction.Relation => runner.RunAsync(tool, name, c => SketchService.Relate(c, handle,
                (relation ?? throw ToolException.InvalidArgument("Action 'relation' requires 'relation' (the relation type).")), elements, keypoints), cancellationToken),
            SketchConstraintAction.Dimension => runner.RunAsync(tool, name, c => SketchService.Dimension(c, handle,
                (dimension ?? throw ToolException.InvalidArgument("Action 'dimension' requires 'dimension' (the dimension type).")), elements, keypoints, value), cancellationToken),
            SketchConstraintAction.List => runner.RunAsync(tool, name, c => SketchService.Constraints(c, handle), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_ref_plane", Title = "Reference planes and coordinate systems", Destructive = true, OpenWorld = false)]
    [Description("""
        Reference planes and coordinate systems of a part, sheet metal or assembly; mm and degrees. New planes return a handle usable as 'plane' in se_sketch create. Planes are global, as the Planes commands make them.
        list | coordinate_systems (with their axes) | offset | angle (angle 90 = Perpendicular, 0 = Coincident by Axis) | three_points | mid (midway between two parallel planes or faces) | normal_to_edge | tangent (to a cylindrical, conical or other curved face) | coordinate_system | show, hide | rename | delete (a plane or coordinate system nothing is built on; not the base ones).
        In an assembly: offset and angle from assembly planes or planar faces of occurrences, normal_to_edge on an occurrence edge (se_geometry with 'source' = the occurrence), coordinate_system by origin and angles; no three_points, mid or tangent.
        Example: {"action":"normal_to_edge","edge":"edge:12","at":"start","distance":30}.
        """)]
    public Task<CallToolResult> RefPlane(
        RefPlaneAction action,
        [Description("offset, angle, mid, tangent: parent plane (index '1'-'3', 'xy'/'yz'/'xz', or plane / planar face handle; tangent: the parallel plane, or a plane through the cylinder axis; with points it is optional and sets the x axis). show, hide: also 'all' (every reference plane). show, hide, rename, delete: the plane or coordinate system.")] string? plane = null,
        [Description("offset: distance in mm, negative for the other side. normal_to_edge: distance in mm along the edge from 'at'.")] double? distance = null,
        [Description("angle: the hinge, a plane (index or handle) whose intersection with 'plane' is the hinge, or a straight edge handle.")] string? pivot = null,
        [Description("angle: angle in degrees; tangent with a cylinder and a plane through its axis: angle in degrees about the axis from 'plane', positive towards the plane's normal.")] double? angle = null,
        [Description("offset, angle, tangent: create the plane on the other side of the parent's normal (tangent: the other side of the face; with points or angle the normal points out of the face, flip = into it).")] bool flip = false,
        [Description("three_points: [x1,y1,z1, x2,y2,z2, x3,y3,z3] in mm, vertices or midpoints of straight edges; tangent: the point [x,y,z] on the face, an edge end on it (tangent there).")] double[]? points = null,
        [Description("mid: the second plane (index or refplane / planar face handle).")] string? plane2 = null,
        [Description("normal_to_edge: edge handle (se_geometry edges).")] string? edge = null,
        [Description("normal_to_edge, and angle about an edge (its x axis runs along the edge from this end): the end of the edge (default start).")] EdgeEnd at = EdgeEnd.Start,
        [Description("normal_to_edge: fraction 0-1 of the edge length from 'at' (instead of distance), e.g. 0.5 = the middle.")] double? ratio = null,
        [Description("tangent: cylindrical or conical face handle (with points: any curved face).")] string? face = null,
        [Description("coordinate_system: origin [x,y,z] in mm.")] double[]? origin = null,
        [Description("coordinate_system: rotations [ax,ay,az] in degrees about X, then Y, then Z.")] double[]? angles = null,
        [Description("coordinate_system: two straight edge handles, the X axis then the Y axis (instead of angles); the axes run along them pointing away from the origin, an end of either edge.")] string[]? edges = null,
        [Description("rename: the new name.")] string? name = null,
        [Description("Document handle; default: the active document (normal_to_edge, tangent, coordinate_system by edges, and show, hide, rename, delete with a handle use that handle's document). list: also an occurrence handle (its part's planes in assembly coordinates, for se_relations).")] string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_ref_plane";
        string actionName = Snake(action);
        return action switch
        {
            RefPlaneAction.List => runner.RunAsync(tool, actionName, c => RefPlaneService.List(c, document), cancellationToken),
            RefPlaneAction.Offset => runner.RunAsync(tool, actionName, c => RefPlaneService.Offset(c, document,
                ToolRunner.Require(plane, "plane", "offset"), distance, flip), cancellationToken),
            RefPlaneAction.Angle => runner.RunAsync(tool, actionName, c => RefPlaneService.Angle(c, document,
                ToolRunner.Require(plane, "plane", "angle"), ToolRunner.Require(pivot, "pivot", "angle"), angle, flip, at), cancellationToken),
            RefPlaneAction.ThreePoints => runner.RunAsync(tool, actionName, c => RefPlaneService.ThreePoints(c, document, points), cancellationToken),
            RefPlaneAction.Mid => runner.RunAsync(tool, actionName, c => RefPlaneService.Mid(c, document,
                ToolRunner.Require(plane, "plane", "mid"), ToolRunner.Require(plane2, "plane2", "mid")), cancellationToken),
            RefPlaneAction.NormalToEdge => runner.RunAsync(tool, actionName, c => RefPlaneService.NormalToEdge(c, document,
                ToolRunner.Require(edge, "edge", "normal_to_edge"), at, distance, ratio), cancellationToken),
            RefPlaneAction.Tangent => runner.RunAsync(tool, actionName, c => RefPlaneService.Tangent(c, document,
                plane, ToolRunner.Require(face, "face", "tangent"), flip, points, angle), cancellationToken),
            RefPlaneAction.CoordinateSystem => runner.RunAsync(tool, actionName, c => RefPlaneService.AddCoordinateSystem(c, document, origin, angles, edges), cancellationToken),
            RefPlaneAction.CoordinateSystems => runner.RunAsync(tool, actionName, c => RefPlaneService.ListCoordinateSystems(c, document), cancellationToken),
            RefPlaneAction.Show or RefPlaneAction.Hide => runner.RunAsync(tool, actionName, c => RefPlaneService.SetVisible(c, document,
                ToolRunner.Require(plane, "plane", actionName), action == RefPlaneAction.Show), cancellationToken),
            RefPlaneAction.Rename => runner.RunAsync(tool, actionName, c => RefPlaneService.Rename(c, document,
                ToolRunner.Require(plane, "plane", "rename"), name), cancellationToken),
            RefPlaneAction.Delete => runner.RunAsync(tool, actionName, c => RefPlaneService.Delete(c, document,
                ToolRunner.Require(plane, "plane", "delete")), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
