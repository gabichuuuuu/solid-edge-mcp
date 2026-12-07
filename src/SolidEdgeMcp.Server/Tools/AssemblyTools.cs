// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Assemblies: occurrences, relations, interferences and bill of materials.</summary>
[McpServerToolType]
public sealed class AssemblyTools(ToolRunner runner, PathGuard guard)
{
    [McpServerTool(Name = "se_assembly", Title = "Assembly occurrences", Destructive = true, OpenWorld = false)]
    [Description("""
        Occurrences (parts, subassemblies) of an assembly. mm, degrees, assembly coordinates.
        insert (path of a saved .par/.psm/.asm; create makes a new empty file there from the template; adjustable inserts an adjustable part) |
        move (relative delta, absolute origin and/or angles, a matrix, or placements for several at once, all or none) | rotate (about an axis through two points; a gear drives its gear relations) |
        ground | unground | replace (path; all = every occurrence of the file; source copy or new) | show | hide (all = every occurrence; show with an occurrence and all = Show Only) |
        suppress (unloads it, kept; returns a 'suppressed' handle) | unsuppress | delete (an occurrence or 'suppressed' handle, not its file; allSuppressed = all suppressed) |
        activate (loads it for editing) | inactivate (lighter, still measurable) | adjustable (makes it an adjustable part) |
        save_model (a new .par with a linked copy of the occurrence's part; save the assembly first) |
        bundle (occurrences into a new subassembly saved at path, keeping positions) | transfer (occurrences into 'subassembly') | disperse (a subassembly's components move up a level) |
        copy_assembly (components of another saved .asm copied in and kept in step; plane = mirrored about it) | mirror (occurrence, plane: a new occurrence as its mirror image) |
        list (occurrences; recursive, matrices) | properties (Occurrence Properties and Show/Hide Component) | set_property | reorder (after 'target', or before).
        bundle and transfer give the occurrences new handles. move and rotate: an occurrence held by its relations stays and is reported.
        Faces for relations: se_geometry with source = occurrence.
        Example: {"action":"insert","path":"D:\\CAD\\pin.par","origin":[50,30,0],"ground":false}.
        """)]
    public Task<CallToolResult> Assembly(
        AssemblyAction action,
        [Description("Occurrence handle the action applies to; unsuppress: a 'suppressed' handle; delete: an occurrence or a 'suppressed' handle.")] string? occurrence = null,
        [Description("insert/replace: absolute path of the part or assembly file (allowed folders); bundle: the new subassembly file (.asm, must not exist); copy_assembly: the assembly to copy; save_model: the new .par.")] string? path = null,
        [Description("insert/move: position [x,y,z] in mm.")] double[]? origin = null,
        [Description("insert/move: rotation angles [ax,ay,az] in degrees about the assembly X, Y, Z axes.")] double[]? angles = null,
        [Description("move: relative displacement [dx,dy,dz] in mm.")] double[]? delta = null,
        [Description("move: place by matrix alone (not with delta, origin or angles), 16 numbers by rows: rows 0-2 the X, Y, Z axes of the part in the assembly (unit vectors, 4th value 0), row 3 [x,y,z,1] with the origin in mm. The 'matrix' of list matrices:true.")] double[]? matrix = null,
        [Description("move: several placements instead of occurrence, delta, origin, angles and matrix: objects with occurrence and matrix, or occurrence and origin/angles. All checked before the first is written; if one fails none moves.")] OccurrencePlacement[]? placements = null,
        [Description("rotate: axis through two points [x1,y1,z1, x2,y2,z2] in mm.")] double[]? axis = null,
        [Description("rotate: angle in degrees (right hand about the axis direction).")] double? angle = null,
        [Description("insert: fix the occurrence where it is placed.")] bool ground = true,
        [Description("replace: every occurrence of the same file; activate: every component; disperse: every occurrence of the subassembly; show/hide: every occurrence.")] bool all = false,
        [Description("list: include the parts of subassemblies.")] bool recursive = false,
        [Description("list: add each top-level occurrence's matrix (see 'matrix').")] bool matrices = false,
        [Description("delete: remove every suppressed component of the assembly (no 'occurrence').")] bool allSuppressed = false,
        [Description("bundle, transfer: occurrence handles to move into the subassembly.")] string[]? occurrences = null,
        [Description("transfer: the subassembly occurrence to move them into.")] string? subassembly = null,
        [Description("bundle, insert create, replace new: template of the new file (default: Solid Edge's default template of its kind).")] string? template = null,
        [Description("insert: create an empty file at path from the template (a new part to model).")] bool create = false,
        [Description("insert: place the part as an adjustable part (it needs adjustable variables, se_variables adjustable).")] bool adjustable = false,
        [Description("replace: file (path is an existing file) | copy (path gets a copy of the occurrence's file) | new (path gets an empty part from the template).")] ReplaceSource source = ReplaceSource.File,
        [Description("save_model: replace an existing file.")] bool overwrite = false,
        [Description("copy_assembly, mirror: assembly plane to mirror about ('1'-'3', 'xy'/'yz'/'xz' or a reference plane handle).")] string? plane = null,
        [Description("set_property: property name from 'properties' (name, quantity, include_in_bom, include_in_physical_properties, include_in_interference, reference, display_in_drawings, locatable, show_*...).")] string? name = null,
        [Description("set_property: new value (true/false; quantity a whole number from 1; name text).")] JsonElement? value = null,
        [Description("reorder: the occurrence to place it next to.")] string? target = null,
        [Description("reorder: place it before 'target' (default after).")] bool before = false,
        int offset = 0,
        int limit = 100,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_assembly";
        string actionName = Snake(action);
        Action? precheck = path is null ? null : () => guard.Check(path);
        return action switch
        {
            AssemblyAction.List => runner.RunAsync(tool, actionName, c => AssemblyService.List(c, document, recursive, offset, limit, matrices), cancellationToken),
            AssemblyAction.Insert => runner.RunAsync(tool, actionName, c => create
                ? AssemblyService.InsertNew(c, document, ToolRunner.Require(path, "path", "insert"), template, origin, angles, ground)
                : adjustable
                    ? AssemblyService.InsertAdjustable(c, document, ToolRunner.Require(path, "path", "insert"), origin, angles, ground)
                    : AssemblyService.Insert(c, document, ToolRunner.Require(path, "path", "insert"), origin, angles, ground), cancellationToken, precheck: precheck),
            AssemblyAction.Move => runner.RunAsync(tool, actionName, c => placements is null
                ? AssemblyService.Move(c, occurrence, delta, origin, angles, matrix)
                : AssemblyService.MoveMany(c, placements, occurrence is not null || delta is not null || origin is not null || angles is not null || matrix is not null), cancellationToken),
            AssemblyAction.Rotate => runner.RunAsync(tool, actionName, c => AssemblyService.Rotate(c, occurrence, axis, angle), cancellationToken),
            AssemblyAction.Mirror => runner.RunAsync(tool, actionName, c => AssemblyService.Mirror(c, occurrence, plane), cancellationToken),
            AssemblyAction.Ground => runner.RunAsync(tool, actionName, c => AssemblyService.Ground(c, occurrence, true), cancellationToken),
            AssemblyAction.Unground => runner.RunAsync(tool, actionName, c => AssemblyService.Ground(c, occurrence, false), cancellationToken),
            AssemblyAction.Replace => runner.RunAsync(tool, actionName, c => AssemblyService.ReplaceWith(c, occurrence,
                ToolRunner.Require(path, "path", "replace"), source, all, template), cancellationToken, precheck: precheck),
            AssemblyAction.Adjustable => runner.RunAsync(tool, actionName, c => AssemblyService.MakeAdjustable(c, occurrence), cancellationToken),
            AssemblyAction.Properties => runner.RunAsync(tool, actionName, c => AssemblyService.Properties(c, occurrence), cancellationToken),
            AssemblyAction.SetProperty => runner.RunAsync(tool, actionName, c => AssemblyService.SetProperty(c, occurrence, name, value), cancellationToken),
            AssemblyAction.SaveModel => runner.RunAsync(tool, actionName, c => AssemblyService.SaveModel(c, occurrence,
                ToolRunner.Require(path, "path", "save_model"), overwrite), cancellationToken, precheck: precheck),
            AssemblyAction.Show => runner.RunAsync(tool, actionName, c => all
                ? AssemblyService.SetVisibleAll(c, document, occurrence, true)
                : AssemblyService.SetVisible(c, occurrence, true), cancellationToken),
            AssemblyAction.Hide => runner.RunAsync(tool, actionName, c => all
                ? AssemblyService.SetVisibleAll(c, document, occurrence, false)
                : AssemblyService.SetVisible(c, occurrence, false), cancellationToken),
            AssemblyAction.Reorder => runner.RunAsync(tool, actionName, c => AssemblyService.Reorder(c, occurrence, target, before), cancellationToken),
            AssemblyAction.Suppress => runner.RunAsync(tool, actionName, c => AssemblyService.Suppress(c, occurrence), cancellationToken),
            AssemblyAction.Unsuppress => runner.RunAsync(tool, actionName, c => AssemblyService.Unsuppress(c, occurrence), cancellationToken),
            AssemblyAction.Delete => runner.RunAsync(tool, actionName, c => AssemblyService.Delete(c, occurrence, document, allSuppressed), cancellationToken),
            AssemblyAction.Activate => runner.RunAsync(tool, actionName, c => AssemblyService.Activate(c, document, occurrence, true, all), cancellationToken),
            AssemblyAction.Inactivate => runner.RunAsync(tool, actionName, c => AssemblyService.Activate(c, document, occurrence, false, false), cancellationToken),
            AssemblyAction.Bundle => runner.RunAsync(tool, actionName, c => AssemblyService.Bundle(c, occurrences,
                ToolRunner.Require(path, "path", "bundle"), template), cancellationToken, precheck: precheck),
            AssemblyAction.Transfer => runner.RunAsync(tool, actionName, c => AssemblyService.Transfer(c, occurrences, subassembly), cancellationToken),
            AssemblyAction.CopyAssembly => runner.RunAsync(tool, actionName, c => AssemblyService.CopyAssembly(c, document,
                ToolRunner.Require(path, "path", "copy_assembly"), plane), cancellationToken, precheck: precheck),
            AssemblyAction.Disperse => runner.RunAsync(tool, actionName, c => AssemblyService.Disperse(c, occurrence, all), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_relations", Title = "Assembly relations", Destructive = true, OpenWorld = false)]
    [Description("""
        Assembly relations (mates). list | add | edit (relation: new offset mm or angle degrees, or suppress; the parts follow, gears too) | delete.
        add moves occurrence1 onto occurrence2 (or, without it, an assembly plane 'xy'/'yz'/'xz'), ungrounding it first.
        type: planar (planar faces or reference planes: mate or flush) | axial (cylindrical/conical faces or straight/circular edges) |
        insert (planar mate element1/element2 + axial axis1/axis2, rotation locked: a pin into a hole) | parallel (axes as for axial) |
        tangent (a cylindrical face against a planar or cylindrical face) | angle (planar faces) | center_plane (centres a face, or the mid-plane of two, between two parallel faces or planes) |
        connect (a point of an edge onto a point of another edge, or onto a planar face, plane or straight edge) |
        coordinate_system (a coordinate system of one part onto one of another part or of the assembly) |
        gear (driver and driven gear, or a rack; both free to turn; drive it by editing an angle relation) | rigid_set (occurrences that then move as one).
        Cam and path relations crash Solid Edge 2026 via the API.
        Faces/edges: se_geometry with 'source' = the occurrence (assembly coordinates).
        Example: {"action":"add","type":"gear","element1":"face:31","element2":"face:44","ratio":[40,20]}.
        """)]
    public Task<CallToolResult> Relations(
        RelationAction action,
        RelationType? type = null,
        [Description("add: occurrence to move; optional when element1 is a face/edge handle from se_geometry with source = that occurrence.")] string? occurrence1 = null,
        [Description("add: face, edge or reference plane of occurrence1's part; 'xy'/'yz'/'xz' (or an index) = a base plane of that part. tangent: the cylindrical face; connect: the edge; gear: cylindrical face or circular edge of the driver; coordinate_system: coordinate system name in that part.")] string? element1 = null,
        [Description("add: occurrence it is related to; optional when element2 is a face/edge handle read from it. Omit it to relate to an assembly plane given in element2.")] string? occurrence2 = null,
        [Description("add: face, edge or reference plane of occurrence2's part ('xy'/'yz'/'xz' = its base plane), or without occurrence2 'xy'/'yz'/'xz', '1'-'3' or a handle of an assembly plane. tangent: planar or cylindrical face (the cylinder goes outside it); gear: face or circular edge of the driven gear, or a rack's straight edge; connect: an edge (with point2) or a planar face, plane or straight edge; coordinate_system: coordinate system name in occurrence2's part or the assembly.")] string? element2 = null,
        [Description("insert: cylindrical face or circular edge of occurrence1 (its axis).")] string? axis1 = null,
        [Description("insert: cylindrical face or circular edge of occurrence2.")] string? axis2 = null,
        [Description("planar/insert: distance in mm between the faces, along the outward normal of element2; parallel: distance between the axes (0 = free); tangent: gap in mm. edit: the new offset, as list shows it.")] double? offset = null,
        [Description("planar: true = flush (normals in the same direction); false = mate (faces against each other).")] bool align = false,
        [Description("axial/insert: reverse the axis orientation; gear: the driven part turns the opposite way.")] bool flip = false,
        [Description("angle: degrees between the outward normals of element1 and element2 (0-180); edit: the new angle of an angle relation.")] double? angle = null,
        [Description("rigid_set: occurrence handles (2 or more).")] string[]? occurrences = null,
        [Description("angle: measurement plane, 'xy'/'yz'/'xz' ('1'-'3') or an assembly plane handle, perpendicular to the rotation axis; required when the faces are parallel.")] string? plane = null,
        [Description("center_plane: 1 face or plane of occurrence1 (it is centred) or 2 (the plane midway between them is centred).")] string[]? centered = null,
        [Description("center_plane: the 2 parallel faces or planes (of other occurrences, or assembly planes 'xy'/'yz'/'xz') it is centred between.")] string[]? between = null,
        [Description("connect: point of edge element1 that is connected.")] EdgePoint? point1 = null,
        [Description("connect: point of edge element2 it meets; omit it to put point1 on element2 (a planar face, plane or straight edge).")] EdgePoint? point2 = null,
        [Description("gear: [teeth of element1, teeth of element2]; with ratioBy turns: [turns of element1, turns of element2 or mm a rack moves].")] double[]? ratio = null,
        [Description("gear: what 'ratio' counts (teeth by default; a rack needs turns).")] GearRatio? ratioBy = null,
        [Description("axial/insert: false lets the part turn about the axis (gears need it); default locked, as Solid Edge makes it.")] bool? lockRotation = null,
        [Description("edit, delete: relation handle.")] string? relation = null,
        [Description("edit: true suppresses the relation, false restores it.")] bool? suppress = null,
        [Description("list: only the relations of this occurrence.")] string? occurrence = null,
        [Description("list: number of relations to skip.")] int skip = 0,
        int limit = 100,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_relations";
        string name = Snake(action);
        return action switch
        {
            RelationAction.List => runner.RunAsync(tool, name, c => RelationService.List(c, document, occurrence, skip, limit), cancellationToken),
            RelationAction.Add => runner.RunAsync(tool, name, c => RelationService.Add(c, document,
                new RelationSpec(ToolRunner.RequireValue(type, "type", "add"), occurrence1, element1, occurrence2, element2, axis1, axis2,
                    offset ?? 0, align, flip, angle, occurrences, plane, centered, between, point1, point2,
                    ratio, ratioBy, lockRotation)), cancellationToken),
            RelationAction.Edit => runner.RunAsync(tool, name, c => RelationService.Edit(c, relation, offset, angle, suppress), cancellationToken),
            RelationAction.Delete => runner.RunAsync(tool, name, c => RelationService.Delete(c, relation), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_assembly_pattern", Title = "Component patterns", Destructive = true, OpenWorld = false)]
    [Description("""
        Component patterns that follow a pattern of a part, as the assembly Pattern command does: place the occurrences on the first instance (e.g. a pin in the first hole), then repeat them on every instance of the part pattern. Also duplicate patterns, as the Duplicate command does.
        create (repeat 'occurrences' on the pattern of 'source') | duplicate (copy 'occurrences' onto 'targets' at the same relative position and orientation, e.g. the bolts of one flange onto the other flanges) |
        curve (along a line, arc or spline of a closed assembly layout, se_sketch create layout=true) | delete (the pattern and its copies) | dissolve (the copies become ordinary occurrences) |
        clone (Clone Component: a clone of 'occurrences' goes on each match of 'faces' found in 'targets').
        A part pattern follows the part: editing it updates the copies. Component mirrors cannot be created through the API.
        Example: {"action":"create","occurrences":["occurrence:5"],"source":"occurrence:3","pattern":"Pattern_1"}.
        """)]
    public Task<CallToolResult> ComponentPattern(
        AssemblyPatternAction action,
        [Description("create, duplicate, curve, clone: occurrence handles to repeat.")] string[]? occurrences = null,
        [Description("create: occurrence whose part has the pattern to follow; duplicate: occurrence the repeated ones are placed on.")] string? source = null,
        [Description("duplicate: occurrences to copy them onto (same relative position as on source); clone: occurrences searched for matching faces.")] string[]? targets = null,
        [Description("create: name of the part pattern (se_feature_tree of the part, e.g. 'Pattern_1'); optional when the part has only one.")] string? pattern = null,
        [Description("create: name of the part feature the occurrences sit on (default: the first feature the pattern repeats).")] string? reference = null,
        [Description("create, duplicate, curve: name of the new pattern (default 'Pattern N'); delete/dissolve: the pattern name.")] string? name = null,
        [Description("curve: handle of a line, arc or spline drawn on an assembly layout (se_sketch create layout=true, then close).")] string? curve = null,
        [Description("curve: number of occurrences along the curve, the originals included (at least 2).")] int? count = null,
        [Description("curve: distance in mm between consecutive occurrences along the curve from its start (from its end with reverse); the copies are moved, not turned.")] double? spacing = null,
        [Description("curve: true starts from the end of the curve instead of its start.")] bool reverse = false,
        [Description("clone: faces the cloned occurrences sit on (se_geometry 'faces' with source = their occurrence).")] string[]? faces = null,
        [Description("clone: relations of the clones.")] CloneRelation relations = CloneRelation.Ground,
        [Description("clone: exact match of the faces instead of automatic.")] bool exact = false,
        [Description("clone: put the clones in a component group.")] bool group = false,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_assembly_pattern";
        string act = Snake(action);
        return action switch
        {
            AssemblyPatternAction.List => runner.RunAsync(tool, act, c => AssemblyPatternService.List(c, document), cancellationToken),
            AssemblyPatternAction.Create => runner.RunAsync(tool, act, c => AssemblyPatternService.Create(c, occurrences, source, pattern, reference, name), cancellationToken),
            AssemblyPatternAction.Duplicate => runner.RunAsync(tool, act, c => AssemblyPatternService.Duplicate(c, occurrences, source, targets, name), cancellationToken),
            AssemblyPatternAction.Curve => runner.RunAsync(tool, act, c => AssemblyPatternService.AlongCurve(c, occurrences, curve, count, spacing, reverse, name), cancellationToken),
            AssemblyPatternAction.Delete => runner.RunAsync(tool, act, c => AssemblyPatternService.Delete(c, document, name), cancellationToken),
            AssemblyPatternAction.Dissolve => runner.RunAsync(tool, act, c => AssemblyPatternService.Dissolve(c, document, name), cancellationToken),
            AssemblyPatternAction.Clone => runner.RunAsync(tool, act, c => AssemblyPatternService.Clone(c, occurrences, faces, targets, relations, exact, group), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_assembly_feature", Title = "Assembly features", Destructive = true, OpenWorld = false)]
    [Description("""
        Assembly features: made in the assembly (the part files do not change), from a sketch drawn in it (se_sketch create with plane '1'-'3' of the assembly, draw, close).
        list (status, the faces left on each part, volumes) | cut (extruded cutout) | revolve (revolved cutout; the 'axis' comes from se_sketch 'axis' before 'close') |
        hole (at 'centers' on a plane; counterbore makes the hole plus a cutout "<name> counterbore"; tapped holes: se_hole in the part) | mirror and pattern (of cutouts; pattern also of holes) |
        protrusion | revolved_protrusion (a new assembly body) | fillet_weld and label_weld (weldment only: se_documents new kind 'weldment') | delete (name).
        Weld faces and edges: se_geometry 'faces' / 'edges' with source = the occurrence.
        Checks: faces left on every part, body volume, weld bead.
        Example: {"action":"cut","sketch":"sketch:8","occurrences":["occurrence:2"]}.
        """)]
    public Task<CallToolResult> AssemblyFeature(
        AssemblyFeatureAction action,
        [Description("cut, revolve, protrusion, revolved_protrusion: closed sketch handle made in the assembly.")] string? sketch = null,
        [Description("cut, revolve, hole: occurrence handles of the parts to cut.")] string[]? occurrences = null,
        [Description("cut, hole, protrusion: depth in mm from the sketch plane (cut: default through all; hole: with extent finite).")] double? depth = null,
        [Description("cut, revolve: auto tries the plane normal, then against it; protrusion, revolved_protrusion: auto = normal; all: normal | reverse | symmetric.")] PartFeatureSide side = PartFeatureSide.Auto,
        [Description("revolve, revolved_protrusion: axis handle from se_sketch 'axis'.")] string? axis = null,
        [Description("revolve, revolved_protrusion: angle in degrees (default 360); pattern: rotation of the rows in degrees (default 0).")] double? angle = null,
        [Description("hole, mirror, pattern: assembly plane '1'-'3' or an assembly reference plane handle.")] string? plane = null,
        [Description("mirror: names of the cutouts to mirror; pattern: names of the cutouts or holes to repeat (action 'list').")] string[]? features = null,
        [Description("pattern: [columns] or [columns, rows], the original included.")] int[]? count = null,
        [Description("pattern: [between columns, between rows] in mm along the sketch axes of the plane.")] double[]? spacing = null,
        [Description("fillet_weld: base face handles (se_geometry 'faces' with source = the occurrence).")] string[]? faces = null,
        [Description("fillet_weld: target face handles, meeting the base faces along an edge.")] string[]? targetFaces = null,
        [Description("fillet_weld: leg in mm on the base faces.")] double? leg = null,
        [Description("fillet_weld: leg in mm on the target faces (default leg).")] double? leg2 = null,
        [Description("label_weld: edge handles (se_geometry 'edges' of an occurrence face).")] string[]? edges = null,
        [Description("hole: centers [x1,y1,z1,...] in mm in the assembly, projected onto the plane.")] double[]? centers = null,
        [Description("hole: diameter in mm.")] double? diameter = null,
        HoleType type = HoleType.Simple,
        [Description("hole countersink: diameter in mm.")] double? countersinkDiameter = null,
        [Description("hole countersink: angle in degrees (default 90).")] double countersinkAngle = 90,
        [Description("hole counterbore: diameter in mm, larger than the hole.")] double? counterboreDiameter = null,
        [Description("hole counterbore: depth in mm from the plane.")] double? counterboreDepth = null,
        [Description("hole: finite needs depth.")] SimpleExtent extent = SimpleExtent.ThroughAll,
        HoleDirection direction = HoleDirection.Auto,
        [Description("Name of the new feature; delete: the feature name.")] string? name = null,
        [Description("cut, revolve, hole: default the assembly of the occurrences; protrusion, revolved_protrusion: that of the sketch. list, mirror, pattern, fillet_weld, label_weld, delete: the active assembly (the handles given do not choose it).")] string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_assembly_feature";
        string act = Snake(action);
        return action switch
        {
            AssemblyFeatureAction.List => runner.RunAsync(tool, act, c => AssemblyFeatureService.List(c, document), cancellationToken),
            AssemblyFeatureAction.Cut => runner.RunAsync(tool, act, c => AssemblyFeatureService.Cut(c, sketch, occurrences, depth, side, name), cancellationToken),
            AssemblyFeatureAction.Revolve => runner.RunAsync(tool, act, c => AssemblyFeatureService.Revolve(c, sketch, axis, occurrences, angle, side, name), cancellationToken),
            AssemblyFeatureAction.Hole => runner.RunAsync(tool, act, c => AssemblyFeatureService.Hole(c, document, occurrences,
                new HoleSpec(plane ?? "", centers, diameter, type, counterboreDiameter, counterboreDepth, countersinkDiameter, countersinkAngle,
                    null, extent, depth, direction), name), cancellationToken),
            AssemblyFeatureAction.Mirror => runner.RunAsync(tool, act, c => AssemblyFeatureService.Mirror(c, document, features, plane, name), cancellationToken),
            AssemblyFeatureAction.Pattern => runner.RunAsync(tool, act, c => AssemblyFeatureService.Pattern(c, document, features, plane, count, spacing, angle, name), cancellationToken),
            AssemblyFeatureAction.Protrusion => runner.RunAsync(tool, act, c => AssemblyFeatureService.Protrusion(c, document, sketch, depth, side, name), cancellationToken),
            AssemblyFeatureAction.RevolvedProtrusion => runner.RunAsync(tool, act, c => AssemblyFeatureService.RevolvedProtrusion(c, document, sketch, axis, angle, side, name), cancellationToken),
            AssemblyFeatureAction.FilletWeld => runner.RunAsync(tool, act, c => AssemblyFeatureService.FilletWeld(c, document, faces, targetFaces, leg, leg2, name), cancellationToken),
            AssemblyFeatureAction.LabelWeld => runner.RunAsync(tool, act, c => AssemblyFeatureService.LabelWeld(c, document, edges, name), cancellationToken),
            AssemblyFeatureAction.Delete => runner.RunAsync(tool, act, c => AssemblyFeatureService.Delete(c, document, name), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_assembly_family", Title = "Alternate positions and families of assemblies", Destructive = true, OpenWorld = false)]
    [Description("""
        Alternate positions and families of assemblies: one assembly file with named members. In alternate positions every member has the same components in its own positions (move them with se_assembly or se_relations while the member is active); in a family each member can leave components out. Drawings show a member with se_drawing base_view 'member', and the other positions as phantoms with se_drawing_view 'alternate'.
        list (kind none | alternate_positions | family, the active member, the members) | activate (member) | create (turns the saved assembly into one with two members) | add (a new member made from the active one, then active) |
        rename (a new member must be saved first) | delete (not the active one; two members stay) | save_member (a member as a plain .asm) | exclude (family: leaves occurrences out of a member).
        Alternate components (Define Alternate Components, in any assembly): alternates (the files an occurrence may be swapped for) | add_alternate | remove_alternate.
        Example: {"action":"create","kind":"alternate_positions","members":["Closed","Open"]}.
        """)]
    public Task<CallToolResult> AssemblyFamily(
        AssemblyFamilyAction action,
        [Description("create: alternate_positions or family.")] AssemblyFamilyKind kind = AssemblyFamilyKind.AlternatePositions,
        [Description("create: the names of the two first members.")] string[]? members = null,
        [Description("add: the new member's name.")] string? name = null,
        [Description("activate, rename, delete, save_member, exclude: member name.")] string? member = null,
        [Description("rename: the new name.")] string? newName = null,
        [Description("save_member: absolute path of the .asm file to write (allowed folders); add_alternate: a file of the same kind as the occurrence's; remove_alternate: one alternate (omit for all).")] string? path = null,
        [Description("exclude: occurrence handles to leave out of the member.")] string[]? occurrences = null,
        [Description("alternates, add_alternate, remove_alternate: occurrence handle.")] string? occurrence = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_assembly_family";
        string act = Snake(action);
        return action switch
        {
            AssemblyFamilyAction.List => runner.RunAsync(tool, act, c => AssemblyFamilyService.List(c, document), cancellationToken),
            AssemblyFamilyAction.Create => runner.RunAsync(tool, act, c => AssemblyFamilyService.Create(c, document, kind, members), cancellationToken),
            AssemblyFamilyAction.Add => runner.RunAsync(tool, act, c => AssemblyFamilyService.Add(c, document, name), cancellationToken),
            AssemblyFamilyAction.Activate => runner.RunAsync(tool, act, c => AssemblyFamilyService.Activate(c, document, member), cancellationToken),
            AssemblyFamilyAction.Rename => runner.RunAsync(tool, act, c => AssemblyFamilyService.Rename(c, document, member, newName), cancellationToken),
            AssemblyFamilyAction.Delete => runner.RunAsync(tool, act, c => AssemblyFamilyService.Delete(c, document, member), cancellationToken),
            AssemblyFamilyAction.SaveMember => runner.RunAsync(tool, act, c => AssemblyFamilyService.SaveMember(c, document, member, path), cancellationToken,
                precheck: path is null ? null : () => guard.Check(path)),
            AssemblyFamilyAction.Exclude => runner.RunAsync(tool, act, c => AssemblyFamilyService.Exclude(c, document, member, occurrences), cancellationToken),
            AssemblyFamilyAction.Alternates => runner.RunAsync(tool, act, c => AssemblyService.Alternates(c, occurrence), cancellationToken),
            AssemblyFamilyAction.AddAlternate => runner.RunAsync(tool, act, c => AssemblyService.AddAlternate(c, occurrence, path), cancellationToken,
                precheck: path is null ? null : () => guard.Check(path)),
            AssemblyFamilyAction.RemoveAlternate => runner.RunAsync(tool, act, c => AssemblyService.RemoveAlternate(c, occurrence, path), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_assembly_config", Title = "Assembly display configurations and exploded views", Destructive = true, OpenWorld = false)]
    [Description("""
        Display configurations of an assembly: named states of which components are shown (hide them with se_assembly hide first).
        list (configurations, the active one and the hidden components) | save (the current display) | apply | delete.
        The assembly must have been saved (se_documents save_as): Solid Edge keeps the configurations in a .cfg file next to it.
        Exploded views: explode (automatic, along the relations) | exploded (exploded placement of each component next to its assembly placement). The assembly placements do not change; there is no call to collapse
        the explode: close the assembly without saving, or use the Explode environment. Saving the exploded assembly keeps the explode as the explode configuration
        'explode,Solid Edge' (se_drawing base_view takes it for an exploded view); a display configuration does not keep it.
        performance: Large Assembly Performance mode of the assembly, read, or set with 'enabled'.
        Example: {"action":"save","name":"Without covers"}; {"action":"explode","spread":50}.
        """)]
    public Task<CallToolResult> AssemblyConfig(
        AssemblyConfigAction action,
        [Description("save, apply, delete: configuration name.")] string? name = null,
        [Description("explode: distance between components in mm (default: Solid Edge's minimum clearance).")] double? spread = null,
        [Description("explode: explode by part or by subassembly.")] ExplodeLevel by = ExplodeLevel.Part,
        [Description("explode: turns the assembly window first (e.g. iso); the explode configuration keeps it for drawing views.")] ViewOrientation? orientation = null,
        [Description("performance: turn the performance mode on or off (omit to read it).")] bool? enabled = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_assembly_config";
        string act = Snake(action);
        return action switch
        {
            AssemblyConfigAction.List => runner.RunAsync(tool, act, c => AssemblyConfigService.List(c, document), cancellationToken),
            AssemblyConfigAction.Save => runner.RunAsync(tool, act, c => AssemblyConfigService.Save(c, document, name), cancellationToken),
            AssemblyConfigAction.Apply => runner.RunAsync(tool, act, c => AssemblyConfigService.Apply(c, document, name), cancellationToken),
            AssemblyConfigAction.Delete => runner.RunAsync(tool, act, c => AssemblyConfigService.Delete(c, document, name), cancellationToken),
            AssemblyConfigAction.Explode => runner.RunAsync(tool, act, c => AssemblyExplodeService.Explode(c, document, spread, by, orientation), cancellationToken),
            AssemblyConfigAction.Exploded => runner.RunAsync(tool, act, c => AssemblyExplodeService.Exploded(c, document), cancellationToken),
            AssemblyConfigAction.Performance => runner.RunAsync(tool, act, c => AssemblyService.Performance(c, document, enabled), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_interference", Title = "Interference check", ReadOnly = true, OpenWorld = false)]
    [Description("""
        Checks interference (overlapping material) between occurrences. With no occurrences, all top-level occurrences included in interference analysis (se_assembly properties).
        Result status: none | confirmed | probable | confirmed_and_probable | incomplete, with the interfering pairs. Nothing is added to the assembly.
        """)]
    public Task<CallToolResult> Interference(
        [Description("Occurrence handles to check (default: all top-level occurrences).")] string[]? occurrences = null,
        [Description("Occurrence handles to check 'occurrences' against (default: 'occurrences' among themselves).")] string[]? against = null,
        [Description("auto: 'against', or 'occurrences' among themselves | others: 'occurrences' against every other occurrence | visible: against the visible ones.")] InterferenceCompare compare = InterferenceCompare.Auto,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_interference", "check", c => AssemblyService.Interference(c, document, occurrences, against, compare), cancellationToken);

    [McpServerTool(Name = "se_bom", Title = "Bill of materials and assembly reports", Destructive = true, OpenWorld = false)]
    [Description("""
        Bill of materials and reports of an assembly (the Reports and Assembly Statistics dialogs): parts list, summary of atomic parts, indented bill of materials, exploded bill of materials, statistics.
        Occurrences excluded from the BOM in Solid Edge are left out of the bills; statistics counts every occurrence. A parts list of a drawing: se_export with 'table'.
        """)]
    public Task<CallToolResult> Bom(
        [Description("top: parts list, top-level items grouped by file, a subassembly is one line | flat: summary of atomic parts, only parts, quantities multiplied through subassemblies | indented: each level under its subassembly, each part once per subassembly, item numbers 1, 1.1... | exploded: every occurrence on its own line, with its name | statistics: parts and subassemblies in total and unique, levels of nesting, unique files with their number of occurrences.")] BomStructure structure = BomStructure.Top,
        string? document = null,
        [Description("Absolute path of a .csv or .xlsx file to also write the report to (allowed folders): every line with a header row; the result gives 'savedTo'.")] string? path = null,
        [Description("Replace the file if it exists.")] bool overwrite = false,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_bom", Snake(structure), c => structure is BomStructure.Top or BomStructure.Flat
            ? AssemblyService.Bom(c, document, structure, path, overwrite)
            : AssemblyService.Report(c, document, structure, path, overwrite), cancellationToken);
}
