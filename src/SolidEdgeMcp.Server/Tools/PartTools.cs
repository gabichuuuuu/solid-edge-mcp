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

/// <summary>Holes, patterns, shell, draft, lofts and other part features (ordered modelling), verified like the other operations.</summary>
[McpServerToolType]
public sealed class PartTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_hole", Title = "Hole", Destructive = false, OpenWorld = false)]
    [Description("""
        Holes at points of a plane in one call, no sketch needed. Creates one Hole feature per centre ('feature' is the first, 'features' lists all when there are several); if one fails, the holes made in the same call are deleted too.
        tapped: cut at the tap drill, with the thread stored as hole data (a cosmetic thread).
        direction auto: on a face, into the material; on a plane, it tries the normal, then the other side.
        Example: {"plane":"face:12","centers":[10,10,20, 90,10,20],"diameter":6.6}.
        """)]
    public Task<CallToolResult> Hole(
        [Description("'xy', 'yz', 'xz' (or '1'-'3' in the template's order), or a refplane or planar face handle (e.g. the face to drill).")] string plane,
        [Description("Hole centres [x1,y1,z1,x2,y2,z2,...] in mm, model coordinates, projected onto the plane.")] double[] centers,
        [Description("Hole diameter in mm. tapped: the tap drill (default: nominal diameter minus pitch).")] double? diameter = null,
        HoleType type = HoleType.Simple,
        [Description("counterbore: diameter in mm.")] double? counterboreDiameter = null,
        [Description("counterbore: depth in mm.")] double? counterboreDepth = null,
        [Description("countersink: diameter in mm.")] double? countersinkDiameter = null,
        [Description("countersink: included angle in degrees.")] double countersinkAngle = 90,
        [Description("tapped: metric thread such as 'M6' or 'M10x1.25'.")] string? thread = null,
        SimpleExtent extent = SimpleExtent.ThroughAll,
        [Description("extent finite: depth in mm.")] double? depth = null,
        HoleDirection direction = HoleDirection.Auto,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_hole", Snake(type), c => FeatureService.Hole(c, document, new HoleSpec(plane, centers, diameter, type,
            counterboreDiameter, counterboreDepth, countersinkDiameter, countersinkAngle, thread, extent, depth, direction)),
            cancellationToken);

    [McpServerTool(Name = "se_pattern", Title = "Pattern / mirror", Destructive = false, OpenWorld = false)]
    [Description("""
        Copies features as a pattern. type: rectangular | circular | mirror | curve (along an open edge, from the original towards its end) | fill (a grid of copies inside a closed sketch) | table (a copy at each offset from the original, along the part's base axes; no Excel needed).
        features: handles from se_feature_tree or from the tool that created them. Construction geometry (se_surface, se_curve, construction bodies from se_body list, or their faces) is copied as new construction bodies with mirror or curve.
        curve with part: copies the whole part, every design body, along the curve.
        """)]
    public Task<CallToolResult> Pattern(
        PatternType type,
        [Description("Feature handles to copy, or construction geometry (surfaces, curves, construction bodies, faces of them: mirror and curve only). Not used with part.")] string[]? features = null,
        [Description("rectangular, circular: layout plane, normally the features' sketch plane; mirror: mirror plane. '1'-'3', refplane or planar face handle.")] string? plane = null,
        [Description("rectangular: occurrences along x, including the original.")] int countX = 1,
        [Description("rectangular: occurrences along y, including the original.")] int countY = 1,
        [Description("rectangular, fill: spacing along x in mm.")] double? spacingX = null,
        [Description("rectangular, fill: spacing along y in mm (fill: default spacingX).")] double? spacingY = null,
        [Description("circular, curve: number of occurrences including the original.")] int count = 0,
        [Description("circular: total angle in degrees (360 = full circle); fill: turn of the grid in degrees (360 = none).")] double angle = 360,
        [Description("circular: axis point [x,y,z] in mm, model coordinates (default origin).")] double[]? center = null,
        [Description("curve: handle of the open edge to follow (se_geometry edges, which shows each edge's start and end, or se_curve).")] string? curve = null,
        [Description("curve: distance between occurrences in mm, measured along the edge.")] double? spacing = null,
        [Description("curve: copy towards the start of the edge instead of its end.")] bool reverse = false,
        [Description("curve: copy the whole part (every design body) instead of features.")] bool part = false,
        [Description("fill: closed sketch handle on the features' plane; copies go on a grid wherever a node falls inside it.")] string? region = null,
        [Description("fill: shift in mm of every other row (staggered grid).")] double? stagger = null,
        [Description("table: offsets of the copies from the original, [dx1,dy1,dz1, dx2,...] in mm.")] double[]? offsets = null,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_pattern", Snake(type), c => FeatureService.Pattern(c, document,
            new PatternSpec(features, type, plane, countX, countY, spacingX, spacingY, count, angle, center, curve, spacing, reverse, part, region, stagger, offsets)), cancellationToken);

    [McpServerTool(Name = "se_shell", Title = "Shell (thin wall)", Destructive = false, OpenWorld = false)]
    [Description("Hollows the part with a common wall thickness. side inside keeps the outer size.")]
    public Task<CallToolResult> Shell(
        [Description("Wall thickness in mm.")] double thickness,
        [Description("Faces removed to open the shell (se_geometry faces); none = a closed hollow body.")] string[]? openFaces = null,
        ShellSide side = ShellSide.Inside,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_shell", Snake(side), c => FeatureService.Shell(c, document, thickness, openFaces, side), cancellationToken);

    [McpServerTool(Name = "se_draft", Title = "Draft", Destructive = false, OpenWorld = false)]
    [Description("Tilts faces about their intersection with a neutral plane, e.g. for moulding. direction normal: the part narrows towards the plane normal (it is pulled out along the normal); reverse: it widens towards it.")]
    public Task<CallToolResult> Draft(
        [Description("Neutral plane: '1'-'3', refplane or planar face handle.")] string plane,
        [Description("Face handles to tilt.")] string[] faces,
        [Description("Draft angle in degrees (0 < angle < 90).")] double angle,
        DraftDirection direction = DraftDirection.Normal,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_draft", "add", c => FeatureService.Draft(c, document, plane, faces, angle, direction), cancellationToken);

    [McpServerTool(Name = "se_loft_sweep", Title = "Loft / sweep / helix", Destructive = false, OpenWorld = false)]
    [Description("""
        Solid through sections drawn with se_sketch (each closed with close), as a protrusion (add; also the first feature of a part) or a cutout (cut). The sketches are kept if it fails.
        loft: blends 'sketches' (two or more, on different planes, in order).
        sweep: moves 'sketches' along 'path'; the section usually lies on a plane across the path start.
        helix: coils one section around 'axis'; give two of pitch, turns and height. It starts at the section and rises towards the end point of the axis line.
        tube: no sketches; a circle of outerDiameter on a plane normal to the start of 'path', swept along it (with wall: a pipe); expectedVolume = section area x path length.
        solid: no sketches; moves a closed construction body 'tool' along 'path' and adds or cuts the volume it sweeps.
        Example: {"action":"helix","sketches":["sketch:2"],"axis":"axis:4","pitch":8,"turns":5}.
        """)]
    public Task<CallToolResult> LoftSweep(
        SweepAction action,
        [Description("loft, sweep, helix: closed section sketch handles, in order.")] string[]? sketches = null,
        FeatureOperation operation = FeatureOperation.Add,
        [Description("sweep, tube, solid: a sketch chain of lines and arcs (closed with close, or open: true for an open chain), a curve from se_curve or a 3D sketch from se_sketch3d; solid: a sketch chain from the tool.")] string? path = null,
        [Description("loft, sweep: start point of each section [x1,y1,x2,y2,...] in mm, in each sketch's own x/y, to control twist (default: the first vertex of each section; a circle starts at +x).")] double[]? origins = null,
        [Description("helix: axis handle from se_sketch axis, on a line of the same sketch, set before close.")] string? axis = null,
        [Description("helix: pitch in mm (rise per turn).")] double? pitch = null,
        [Description("helix: number of turns.")] double? turns = null,
        [Description("helix: height in mm.")] double? height = null,
        HelixHand hand = HelixHand.Right,
        [Description("helix: taper angle in degrees for a conical helix, positive widens towards the end, negative narrows.")] double? taper = null,
        [Description("tube: outer diameter in mm.")] double? outerDiameter = null,
        [Description("add: thin wall of that thickness in mm along the sections instead of a solid (a pipe from a swept circle); tube: the pipe wall (omitted = a solid rod).")] double? wall = null,
        [Description("wall: which side of the section lines the wall grows.")] WallSide wallSide = WallSide.Inside,
        [Description("wall: close both ends with caps of the wall thickness.")] bool endCaps = false,
        [Description("solid: the tool, a closed construction surface or body handle (se_surface with endCaps, se_body list).")] string? tool = null,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_loft_sweep", Snake(action), c => action == SweepAction.Tube
            ? FeatureService.Tube(c, document, path, outerDiameter, wall, operation)
            : action == SweepAction.Solid
            ? FeatureService.SolidSweep(c, document, tool, path, operation)
            : FeatureService.LoftSweep(c, document,
                new SweepSpec(action, operation, sketches, path, origins, axis, pitch, turns, height, hand,
                    wall is { } thickness ? new ThinWallSpec(thickness, wallSide, endCaps) : null, taper)), cancellationToken);

    [McpServerTool(Name = "se_part_feature", Title = "Rib / thicken / mirror body / face edits / split and unite bodies / slot / web network / lip / scale / copy part / welds", Destructive = true, OpenWorld = false)]
    [Description("""
        Other part features (ordered modelling). Lengths in mm.
        Features: rib (sketch: open chain across the part, se_sketch close open:true) | thicken (faces) | slot (sketch: open path of lines and arcs on a plane or face) | web_network (sketch: open lines across a shelled part) | lip (chain of rim edges, e.g. the open face of a shelled part) | mirror_body (a mirrored copy about plane).
        Bodies: split (plane cuts the body, or bodies, into design bodies) | cut_by_plane (removes the side of plane) | unite (bodies into one, default all) | scale_body (about the origin, first body) | copy_part (a saved .par/.psm copied in: base body of an empty part, else united); more in se_body.
        Direct edits (also imported parts): delete_faces (healed) | delete_holes | delete_rounds | delete_region | offset_faces (moves planar faces) | replace_faces | rotate_faces | redefine_faces (adjacent faces into one B-spline) | resize_holes | resize_rounds | radiate (synchronous).
        On curves: normal_protrusion | normal_cutout raise or recess closed curves on faces (se_curve project/wrap) by distance.
        Welds (parts): fillet_weld (a bead body between faces and targetFaces that meet along an edge) | label_weld (marks edges as welded, no bead).
        Example: {"action":"rib","sketch":"sketch:6","thickness":6}.
        """)]
    public Task<CallToolResult> PartFeature(
        PartFeatureAction action,
        [Description("thicken, delete_faces, delete_rounds, offset_faces, replace_faces, redefine_faces (two or more that touch), resize_holes, resize_rounds: face handles; rotate_faces: [one planar face]; radiate: round faces (cylinders, cones, spheres, tori; not planar faces or faces of a hole feature); delete_region: [one face inside the loop]; fillet_weld: the base faces; lip: [the rim face] when it is not the smaller face of the first edge.")] string[]? faces = null,
        [Description("rib, slot, web_network: open sketch handle.")] string? sketch = null,
        [Description("rib, thicken, web_network: thickness in mm.")] double? thickness = null,
        [Description("rib: auto = symmetric | normal | reverse (thickness to one side of the sketch plane); thicken: auto = the side that adds material; normal_protrusion, normal_cutout: auto = inside the curves, reverse = outside; cut_by_plane: the side removed.")] PartFeatureSide side = PartFeatureSide.Auto,
        [Description("mirror_body: mirror plane ('1'-'3', refplane or planar face handle); split: the cutting reference plane; cut_by_plane: the cutting plane; copy_part: optional mirror reference plane.")] string? plane = null,
        [Description("rib, web_network: finite depth in mm (default: up to the part or the next face); slot: depth in mm (default: through the part).")] double? depth = null,
        [Description("offset_faces: distance in mm along the face normals (positive outwards adds material, negative inwards); normal_protrusion, normal_cutout: height or depth in mm; radiate: mm added to the radius of the round faces (negative: smaller).")] double? distance = null,
        [Description("delete_holes: largest hole diameter to delete; resize_holes: new diameter (mm).")] double? diameter = null,
        [Description("resize_rounds: new radius in mm.")] double? radius = null,
        [Description("slot, lip: width in mm.")] double? width = null,
        [Description("lip: height in mm.")] double? height = null,
        [Description("delete_region: the closed loop of edges around the region; rotate_faces: [a straight edge of that face, the pivot]; lip: edge handles of the rim; label_weld: the welded edges; normal_protrusion, normal_cutout: the edges of the curves (se_geometry edges with source = the curve).")] string[]? edges = null,
        [Description("slot: square ends instead of rounded (rounded ends extend the path by half the width).")] bool squareEnds = false,
        [Description("slot: counterbore at the top of the slot, [total width, depth] in mm (wider than the slot).")] double[]? counterbore = null,
        [Description("scale_body, copy_part: one factor or three (x, y, z), e.g. [2] or [1, 1, 0.5].")] double[]? scale = null,
        [Description("copy_part: absolute path of the saved part file to copy (allowed folders).")] string? path = null,
        [Description("replace_faces: what the faces become: a reference plane ('1'-'3' or refplane handle), a construction surface (se_surface handle) or a face of one.")] string? replaceWith = null,
        [Description("split: bodies to cut (default: the first); unite: bodies to join into one (default: all). Body handles from se_geometry summary.")] string[]? bodies = null,
        [Description("fillet_weld: target face handles, meeting the base faces along an edge.")] string[]? targetFaces = null,
        [Description("fillet_weld: leg in mm on the base faces.")] double? leg = null,
        [Description("fillet_weld: leg in mm on the target faces (default leg).")] double? leg2 = null,
        [Description("rotate_faces: angle in degrees about the edge, positive turns the face outwards (adds material).")] double? angle = null,
        [Description("label_weld: weld symbol type (omitted = a label without symbol).")] WeldType? weld = null,
        [Description("label_weld: side of the symbol.")] WeldSide weldSide = WeldSide.Arrow,
        [Description("label_weld: the size or note of the symbol, e.g. 'a5' (needs weld).")] string? note = null,
        [Description("label_weld: weld all around.")] bool allAround = false,
        [Description("label_weld: field weld.")] bool field = false,
        [Description("radiate: also radiate the faces that share an axis with the faces given.")] bool coaxial = false,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_part_feature", Snake(action), c => FeatureService.PartFeature(c, document,
            new PartFeatureSpec(action, faces, sketch, thickness, side, plane, depth, distance, diameter, width, squareEnds, scale, edges, height, path, counterbore, replaceWith, bodies, radius,
                targetFaces, leg, leg2, angle, weld, weldSide, note, allAround, field, coaxial)), cancellationToken);

    [McpServerTool(Name = "se_body", Title = "Bodies: list / subtract / intersect / unite / emboss / construction and design", Destructive = true, OpenWorld = false)]
    [Description("""
        Design and construction bodies of a part (ordered modelling). Body handles come from list; a surface (se_surface) or a face stands for its body.
        list: design bodies (volume, box) and construction bodies (kind solid = closed, surface or curve).
        subtract: 'tools' take material from 'targets': a closed tool removes what it overlaps (a tool design body stays); an open surface removes one side (side).
        intersect: 'targets' keep only what they share with the closed 'tools', which are used up.
        unite: closed construction 'tools' (a surface with endCaps, a closed stitched surface) are added to one target and stay as construction bodies.
        emboss: closed 'tools' pressed into one thin target: thicken (default) wraps each tool in a wall of 'thickness', 'clearance' away; thicken false only cuts the tools' shape out.
        to_construction: design 'bodies' become construction bodies (out of mass properties and drawings) | to_design: closed construction 'bodies' become design bodies, which may overlap the others.
        divide: a saved part without unsaved changes is cut by tools = [one plane or surface] into part files 'paths', each a linked copy of its region; the part is then saved.
        heal: heals, cleans and optimises the design bodies (the Optimize command): face and edge counts by type before and after.
        publish (Multi-Body Publish; saved part): each of 'bodies' (default all) is written as a part next to it, named after the body; 'assembly' = a new .asm of them.
        Split, and unite design bodies: se_part_feature.
        Example: {"action":"emboss","tools":["surface:9"],"thickness":2}.
        """)]
    public Task<CallToolResult> Body(
        BodyAction action,
        [Description("subtract, intersect, unite: design bodies to change (default: the first); emboss: the one thin target (default: the first body).")] string[]? targets = null,
        [Description("subtract, intersect, unite, emboss: body handles (action list), surfaces (se_surface) or faces; divide: [one plane or surface].")] string[]? tools = null,
        [Description("to_construction, publish: design bodies; to_design: closed construction bodies or closed surfaces.")] string[]? bodies = null,
        [Description("subtract with an open surface: the side that loses its material, normal (where the surface's face normal points) or reverse; emboss: reverse = towards the other face of the target.")] BodySide side = BodySide.Auto,
        [Description("emboss: wall thickness in mm.")] double? thickness = null,
        [Description("emboss: gap between each tool and the wall in mm.")] double clearance = 0,
        [Description("emboss: false only cuts the tools' shape out of the target.")] bool thicken = true,
        [Description("divide: one new part file per piece, in an allowed folder (default: next to the part, <part>_1, _2...).")] string[]? paths = null,
        [Description("heal: new text file (allowed folders) for Solid Edge's heal report.")] string? report = null,
        [Description("heal: true = full body optimisation (the simplification plus blend-like B-spline faces turned into rolling-ball blends); false = Simplify body only.")] bool fullBody = false,
        [Description("publish: a new assembly file (.asm) gathering the published bodies.")] string? assembly = null,
        [Description("publish: replace existing body or assembly files.")] bool overwrite = false,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_body", Snake(action), c => FeatureService.BodyOperation(c, document,
            new BodySpec(action, targets, tools, bodies, side, thickness, clearance, thicken, paths, report, assembly, overwrite, fullBody)), cancellationToken);

    [McpServerTool(Name = "se_primitive", Title = "Box / cylinder / sphere", Destructive = false, OpenWorld = false)]
    [Description("""
        Adds or cuts a box, cylinder or sphere placed on a plane, without a sketch (part documents).
        Solid Edge builds primitives only in synchronous modelling: the document switches to it for the call and back to ordered, and the primitive goes into the synchronous part of the feature tree.
        box: size [width, height] along the x and y axes of the plane (the frame returned by se_sketch create on it) and depth; or corners instead of center, size and angle. cylinder: radius and depth. sphere: radius.
        Example: {"shape":"box","center":[50,30,0],"size":[100,60],"depth":20}.
        """)]
    public Task<CallToolResult> Primitive(
        PrimitiveShape shape,
        FeatureOperation operation = FeatureOperation.Add,
        [Description("'xy', 'yz', 'xz' (or '1'-'3' in the template's order), refplane or planar face handle (default: the xy base plane).")] string? plane = null,
        [Description("Centre [x, y, z] in mm, a point on the plane: box, centre of its base rectangle; cylinder, centre of its base circle; sphere, its centre.")] double[]? center = null,
        [Description("box: [width, height] in mm along the plane's x and y axes.")] double[]? size = null,
        [Description("cylinder, sphere: radius in mm.")] double? radius = null,
        [Description("box, cylinder: depth in mm from the plane.")] double? depth = null,
        [Description("box, cylinder: auto goes along the plane normal to add and against it to cut, then the other way if that changes nothing.")] PartFeatureSide side = PartFeatureSide.Auto,
        [Description("box: rotation in degrees about the plane normal, from the plane's x axis towards its y axis.")] double? angle = null,
        [Description("box: 2 opposite corners (sides along the plane's axes) or 3 points (the ends of one edge, then a point on the opposite edge) [x1,y1,z1, ...] in mm on the plane, instead of center, size and angle.")] double[]? corners = null,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_primitive", Snake(shape), c => FeatureService.Primitive(c, document,
            new PrimitiveSpec(shape, operation, plane, center, size, radius, depth, side, angle, corners)), cancellationToken);

    [McpServerTool(Name = "se_curve", Title = "Construction curves", Destructive = true, OpenWorld = false)]
    [Description("""
        Construction curves of a part (they do not change the solid), e.g. as 3D paths. Each curve is checked (points: it ends at the first and last points; contour: it passes through every point; derived: its length equals the edges') and deleted if it fails.
        list (name, type, status, edges, length mm, ends, bounding box) | delete (name).
        points: a smooth curve through 'points', two or more.
        intersection: where 'first' and 'second' meet; each a face, a surface or a feature handle (its faces), or 'body'.
        project: a 'sketch' projected onto 'onto' along the sketch normal (direction normal) or against it (reverse).
        cross: two 'sketches' on planes that are not parallel: where their extrusions meet.
        derived: one curve from a chain of 'edges'.
        contour: a curve on 'faces' through 'points' that lie on them; across faces, a point on the edge where it passes to the next face gives one curve per face, joined into one.
        wrap: a 'sketch' drawn on a plane tangent to cylindrical or conical 'faces', wrapped onto them; its length equals the sketch's.
        isocline: on 'faces', where the face normal makes 'angle' with 'plane'; 0 = the silhouette; direction normal: where the normal tilts towards the side the plane normal points to, reverse: the other side.
        helix: around an axis element (a cylindrical face in 'faces' or a straight edge in 'edges'), starting on 'plane'; two of pitch, turns, height.
        split: the 'curve' is split where 'tools' cross it; its length stays, it gets more edges.
        Example: {"action":"points","points":[0,0,30,50,30,50,100,60,30]}.
        """)]
    public Task<CallToolResult> Curve(
        CurveAction action,
        [Description("points, contour: model points [x1,y1,z1,...] in mm (contour: on the face).")] double[]? points = null,
        [Description("points, contour: return smoothly to the first point.")] bool closed = false,
        [Description("intersection: first set: face, surface or feature handle, or 'body'.")] string? first = null,
        [Description("intersection: second set: face, surface or feature handle, or 'body'.")] string? second = null,
        [Description("project, wrap: sketch handle.")] string? sketch = null,
        [Description("project: face, surface or feature handle, or 'body', to project onto.")] string? onto = null,
        FeatureDirection direction = FeatureDirection.Normal,
        [Description("cross: two sketch handles on planes that are not parallel.")] string[]? sketches = null,
        [Description("derived: edge handles forming a chain (se_geometry edges); helix: [the straight edge of its axis].")] string[]? edges = null,
        [Description("contour: the faces the curve is drawn on; wrap: cylindrical or conical faces; isocline: the faces (se_geometry faces); helix: [the cylindrical face of its axis].")] string[]? faces = null,
        [Description("isocline: '1'-'3', 'xy', 'yz', 'xz' or a reference plane handle; helix: the planar face or plane across the axis where it starts.")] string? plane = null,
        [Description("helix: diameter in mm (default: the cylinder's).")] double? diameter = null,
        [Description("helix: pitch in mm (rise per turn).")] double? pitch = null,
        [Description("helix: number of turns.")] double? turns = null,
        [Description("helix: height in mm.")] double? height = null,
        HelixHand hand = HelixHand.Right,
        [Description("helix: climb away from the axis element instead of into it.")] bool reverse = false,
        [Description("isocline: degrees between the face normal and the plane, from 0 to less than 90.")] double? angle = null,
        [Description("split: the curve handle (action list).")] string? curve = null,
        [Description("split: reference planes ('1'-'3', 'xy', 'yz', 'xz' or handles) or curves that cross the curve.")] string[]? tools = null,
        [Description("delete: curve name (action list).")] string? name = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_curve";
        string act = Snake(action);
        return action switch
        {
            CurveAction.List => runner.RunAsync(tool, act, c => FeatureService.Curves(c, document), cancellationToken),
            CurveAction.Points => runner.RunAsync(tool, act, c => FeatureService.CurveThroughPoints(c, document, points, closed), cancellationToken),
            CurveAction.Intersection => runner.RunAsync(tool, act, c => FeatureService.IntersectionCurve(c, document, first, second), cancellationToken),
            CurveAction.Project => runner.RunAsync(tool, act, c => FeatureService.ProjectedCurve(c, document, sketch, onto, direction), cancellationToken),
            CurveAction.Cross => runner.RunAsync(tool, act, c => FeatureService.CrossCurve(c, document, sketches), cancellationToken),
            CurveAction.Derived => runner.RunAsync(tool, act, c => FeatureService.DerivedCurve(c, document, edges), cancellationToken),
            CurveAction.Contour => runner.RunAsync(tool, act, c => FeatureService.ContourCurve(c, document, faces, points, closed), cancellationToken),
            CurveAction.Wrap => runner.RunAsync(tool, act, c => FeatureService.WrapCurve(c, document, sketch, faces), cancellationToken),
            CurveAction.Isocline => runner.RunAsync(tool, act, c => FeatureService.IsoclineCurve(c, document, faces, plane, angle, direction), cancellationToken),
            CurveAction.Helix => runner.RunAsync(tool, act, c => FeatureService.HelixCurve(c, document, faces, edges, plane, diameter, pitch, turns, height, hand, reverse), cancellationToken),
            CurveAction.Split => runner.RunAsync(tool, act, c => FeatureService.SplitCurve(c, document, curve, tools), cancellationToken),
            CurveAction.Delete => runner.RunAsync(tool, act, c => FeatureService.DeleteCurve(c, document, name), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_surface", Title = "Construction surfaces", Destructive = true, OpenWorld = false)]
    [Description("""
        Construction surfaces of a part (the solid is unchanged). Each surface is checked (status, faces, area) and deleted if Solid Edge does not make it.
        list (name, type, status, faces, area mm², box) | delete (name).
        extrude (sketch, depth; closed sketch, or open one from se_sketch close open: true) | revolve (sketch, axis from se_sketch axis before closing; angle) | offset (one face; distance) | loft (sketches in order; optional origins) | sweep (sketches, path) | stitch (two or more surfaces that meet along edges: one surface, its area checked) | bounded (a closed chain of edges of the body, a surface or a curve: the surface that fills it) | copy (faces of the body or of surfaces, as one surface) | trim (one surface, tools, point) | split (one surface or a face, tools; the area stays) | extend (free edges of one surface, distance, extension) | intersect (surfaces that enclose a volume, e.g. a tube and two caps: one construction body) | bluesurf (edges, one per section; optional guides) | blend (faces, radius, point) | ruled (edges of a planar face, one surface each; faces = that face; distance = width, taper).
        direction (extrude, revolve, ruled): normal | reverse | symmetric; for ruled, normal = out of the material. endCaps closes the ends of closed profiles.
        Example: {"action":"extrude","sketch":"sketch:5","depth":20}.
        """)]
    public Task<CallToolResult> Surface(
        SurfaceAction action,
        [Description("extrude, revolve: sketch handle (closed, or open with se_sketch close open: true).")] string? sketch = null,
        [Description("extrude: depth in mm.")] double? depth = null,
        [Description("revolve: axis handle from se_sketch axis.")] string? axis = null,
        [Description("revolve: angle in degrees.")] double angle = 360,
        FeatureDirection direction = FeatureDirection.Normal,
        [Description("extrude, revolve, loft, sweep, bluesurf: close the ends of closed profiles.")] bool endCaps = false,
        [Description("offset: one face handle; copy: face handles; blend: one face of each of two surfaces; ruled: the planar face the edges bound.")] string[]? faces = null,
        [Description("offset: distance in mm along the face normal (positive out of the material, negative into it); extend: distance in mm; ruled: width in mm.")] double? distance = null,
        [Description("loft, sweep: section sketch handles, in order.")] string[]? sketches = null,
        [Description("sweep: path sketch handle or curve handle (se_curve).")] string? path = null,
        [Description("loft, sweep: point [x, y] (sketch mm) of each section that is joined, [x1,y1,x2,y2,...]; default: the start of each section's first element.")] double[]? origins = null,
        [Description("stitch, intersect: surface handles (action list); trim, split: the one surface, or a face of it.")] string[]? surfaces = null,
        [Description("stitch: gap tolerance in mm (default: Solid Edge's); intersect: tolerance in mm (default 0.01).")] double? tolerance = null,
        [Description("bounded: edge handles of a closed chain; extend: free edges of one surface; bluesurf: one edge per section, in order; ruled: edges of the face (se_geometry edges, source = the face).")] string[]? edges = null,
        [Description("trim: surfaces, faces of surfaces, curves or edges that cross the surface, not planes; split: the same, or reference planes.")] string[]? tools = null,
        [Description("trim: [x, y, z] in mm, a point on the region of the surface to remove; blend: a point in the corner where the blend goes (the surfaces are trimmed to it).")] double[]? point = null,
        [Description("blend: radius in mm.")] double? radius = null,
        [Description("extend: how the free edges continue.")] SurfaceExtension extension = SurfaceExtension.Natural,
        [Description("bluesurf: guide edge handles.")] string[]? guides = null,
        [Description("ruled: degrees from the face normal (0 = square to the face; positive leans away from the face, negative over it).")] double taper = 0,
        [Description("delete: surface name (action list).")] string? name = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_surface";
        string act = Snake(action);
        return action switch
        {
            SurfaceAction.List => runner.RunAsync(tool, act, c => FeatureService.Surfaces(c, document), cancellationToken),
            SurfaceAction.Extrude => runner.RunAsync(tool, act, c => FeatureService.ExtrudeSurface(c, document, sketch, depth, direction, endCaps), cancellationToken),
            SurfaceAction.Revolve => runner.RunAsync(tool, act, c => FeatureService.RevolveSurface(c, document, sketch, axis, angle, direction, endCaps), cancellationToken),
            SurfaceAction.Offset => runner.RunAsync(tool, act, c => FeatureService.OffsetSurface(c, document, faces, distance), cancellationToken),
            SurfaceAction.Loft => runner.RunAsync(tool, act, c => FeatureService.LoftSurface(c, document, sketches, origins, endCaps), cancellationToken),
            SurfaceAction.Sweep => runner.RunAsync(tool, act, c => FeatureService.SweepSurface(c, document, sketches, path, origins, endCaps), cancellationToken),
            SurfaceAction.Stitch => runner.RunAsync(tool, act, c => FeatureService.StitchSurface(c, document, surfaces, tolerance), cancellationToken),
            SurfaceAction.Bounded => runner.RunAsync(tool, act, c => FeatureService.BoundedSurface(c, document, edges), cancellationToken),
            SurfaceAction.Copy => runner.RunAsync(tool, act, c => FeatureService.CopySurface(c, document, faces), cancellationToken),
            SurfaceAction.Trim => runner.RunAsync(tool, act, c => FeatureService.TrimSurface(c, document, surfaces, tools, point), cancellationToken),
            SurfaceAction.Split => runner.RunAsync(tool, act, c => FeatureService.SplitSurface(c, document, surfaces, tools), cancellationToken),
            SurfaceAction.Extend => runner.RunAsync(tool, act, c => FeatureService.ExtendSurface(c, document, edges, distance, extension), cancellationToken),
            SurfaceAction.Intersect => runner.RunAsync(tool, act, c => FeatureService.IntersectSurfaces(c, document, surfaces, tolerance), cancellationToken),
            SurfaceAction.Bluesurf => runner.RunAsync(tool, act, c => FeatureService.BlueSurf(c, document, edges, guides, endCaps), cancellationToken),
            SurfaceAction.Blend => runner.RunAsync(tool, act, c => FeatureService.BlendSurfaces(c, document, faces, radius, point), cancellationToken),
            SurfaceAction.Ruled => runner.RunAsync(tool, act, c => FeatureService.RuledSurface(c, document, edges, faces, distance, taper, direction), cancellationToken),
            SurfaceAction.Delete => runner.RunAsync(tool, act, c => FeatureService.DeleteSurface(c, document, name), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
