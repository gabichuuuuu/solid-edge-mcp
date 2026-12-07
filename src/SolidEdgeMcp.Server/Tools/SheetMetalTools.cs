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

/// <summary>Sheet metal: tabs, flanges, hems, corners, flat pattern and sketch-based operations (mm and degrees).</summary>
[McpServerToolType]
public sealed class SheetMetalTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_sheetmetal", Title = "Sheet metal", Destructive = false, OpenWorld = false)]
    [Description("""
        Sheet metal (.psm), mm and degrees.
        Settings: settings | set_settings | gauge (material library).
        Base: tab (closed sketch with ONE outline: a base tab, or a tab on a sheet face's plane; newBody for another body) | contour_flange (open sketch; finish it with se_sketch close open=true: a tab plus a flange per further segment).
        Edges and faces: flange (one per straight edge of a sheet face, rising away from the material) | hem (one per edge, usually a flange's free edge) | break_corner (corner edges through the thickness) | gusset (a bend face) | louver (a flat sheet face) | tab_slot (edges of one sheet body on faces of another: tabs and slots).
        Bends: bend_angle | bend_radius | unbend (flat; delete the feature to bend again) | flatten (flat pattern and its cut size x, y; DXF: se_export flatPattern) | bend_table (bends in sequence with feature, radius, angle, direction; sequence [from, to] moves one).
        Other: convert (thin part from se_part_feature copy_part to sheet metal; set thickness = wall first) | transform (flat thin part to synchronous sheet metal) | match_face (a flange face onto a plane).
        tab, edge features and louvers are made in synchronous (then ordered again); flanges and hems need edges of synchronous features. Sketch-based features: se_sheetmetal_form.
        Example: {"action":"flange","edges":["edge:12"],"length":20}.
        """)]
    public Task<CallToolResult> SheetMetal(
        SheetMetalAction action,
        [Description("tab: closed sketch handle; contour_flange: open sketch handle.")] string? sketch = null,
        [Description("flange, hem, break_corner: edge handles from se_geometry 'edges' (break_corner: corner edges along the sheet normal); convert: corner edges to rip; tab_slot: straight edges of the tab body that lie on the slot faces; gusset: the arc edge at the end of the bend the distances start from (default: the end nearest the origin).")] string[]? edges = null,
        [Description("flange, louver: length in mm; hem: length of the folded part in mm; tab_slot: length of each tab along the edge.")] double? length = null,
        [Description("flange: angle between flange and sheet in degrees (90 = perpendicular; smaller folds it back over the sheet); bend_angle: the new angle between the bent part and the fixed face.")] double angle = 90,
        [Description("flange, hem: inside (the flange outer face is flush with the edge) | outside (the inner face is at the edge) | bend_outside (the bend starts at the edge).")] SheetMetalSide side = SheetMetalSide.Inside,
        [Description("flange, hem, contour_flange: bend radius in mm (default: the document bend radius); bend_radius: the new inside radius; louver: die radius (rounded ends); gusset: formed radius (default 0.4 x width).")] double? radius = null,
        [Description("flange: inside (the length is measured from the sheet's inner face) | outside (from its outer face, 1 thickness shorter).")] FlangeDimension dimension = FlangeDimension.Inside,
        [Description("hem: s_flange uses length2 and radius2.")] HemType hemType = HemType.Closed,
        [Description("hem s_flange: length of the second flange in mm (default: length).")] double? length2 = null,
        [Description("hem s_flange: second bend radius in mm (default: radius).")] double? radius2 = null,
        CornerType cornerType = CornerType.Round,
        [Description("break_corner: round radius or chamfer setback (cornerType) in mm.")] double? size = null,
        [Description("contour_flange: extent along the sketch normal in mm; louver: size of the opening across it in mm; gusset: its width across the bend.")] double? width = null,
        [Description("tab: side of the thickness; contour_flange: only normal.")] SheetDirection direction = SheetDirection.Normal,
        [Description("contour_flange: side of the chain where the thickness goes, walking from its first point, seen from the side the sketch normal points to.")] ChainSide materialSide = ChainSide.Right,
        [Description("set_settings: material thickness in mm.")] double? thickness = null,
        [Description("set_settings: default bend radius in mm.")] double? bendRadius = null,
        [Description("set_settings: bend relief width in mm.")] double? reliefWidth = null,
        [Description("set_settings: bend relief depth in mm.")] double? reliefDepth = null,
        [Description("set_settings: neutral factor (0-1, e.g. 0.33).")] double? neutralFactor = null,
        [Description("bend_angle, gusset: one bend face; bend_radius: bend faces (cylindrical faces of the bends, se_geometry faces of type cylinder); convert: the base face; transform: a sheet face; match_face: one face of a flange; louver: one flat sheet face; tab_slot: faces of the other sheet body that get the slots; unbend: faces of the bends to unbend (default: all).")] string[]? faces = null,
        [Description("louver: [x, y, z] in mm on the face, the middle of the louver's opening edge.")] double[]? point = null,
        [Description("louver: [x, y, z] direction the louver runs, in the plane of the face; it opens to the left, seen from the face normal.")] double[]? along = null,
        [Description("louver: how far it rises from the face in mm.")] double? height = null,
        [Description("louver: lanced = open ends, formed = closed, drawn ends.")] LouverEnd louverEnd = LouverEnd.Lanced,
        [Description("bend_angle, unbend: planar face that stays in place.")] string? fixedFace = null,
        [Description("match_face: the plane the face goes to: index or handle from se_ref_plane, or a planar face (a plane is made on it).")] string? plane = null,
        [Description("match_face: mm the face stops short of the plane, on the side it comes from (negative: beyond the plane); tab_slot: mm from each end of the edges to the first and last tab (default 0); gusset: mm from the end of the bend (0 = the middle).")] double distance = 0,
        [Description("tab: true starts another sheet body instead of joining the sheet (e.g. the tab body of tab_slot).")] bool newBody = false,
        GussetShape gussetShape = GussetShape.Round,
        [Description("tab_slot: number of tabs spread evenly along the edges (default 2); ignored with spacing; gusset: number of gussets (spread evenly, or every spacing).")] int? count = null,
        [Description("tab_slot: mm between tabs; given, the edges are filled with as many tabs as fit and count is ignored; gusset: mm between gussets, the first that far from the end.")] double? spacing = null,
        [Description("tab_slot: mm the tabs go into the slot body (default: the sheet thickness); gusset: how far it reaches from the bend.")] double? depth = null,
        [Description("tab_slot: slot clearance around each tab in mm (default 0).")] double gap = 0,
        [Description("gauge: gauge name as in the material library, e.g. '16 gage'.")] string? gauge = null,
        [Description("gauge: material library (se_material libraries); default: the first one that has the gauge.")] string? library = null,
        [Description("gauge: where the libraries are, as in se_material: options (default: the materials folder of the Solid Edge options) | installation (the libraries installed with Solid Edge).")] MaterialFolder? folder = null,
        [Description("bend_table: [from, to] positions (1-based) in the bend sequence: the bend at 'from' moves to 'to'.")] int[]? sequence = null,
        [Description("Default: the document of the sketch, edges or faces given, else the active one; transform always uses the active one, which must be a part (.par).")] string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_sheetmetal";
        string name = Snake(action);
        return action switch
        {
            SheetMetalAction.Settings => runner.RunAsync(tool, name, c => FeatureService.SheetSettings(c, document), cancellationToken),
            SheetMetalAction.SetSettings => runner.RunAsync(tool, name, c => FeatureService.SetSheetSettings(c, document,
                new SheetMetalValues(thickness, bendRadius, reliefWidth, reliefDepth, neutralFactor)), cancellationToken),
            SheetMetalAction.Gauge => runner.RunAsync(tool, name, c => FeatureService.SheetGauge(c, document, gauge, library,
                folder), cancellationToken),
            SheetMetalAction.Tab => runner.RunAsync(tool, name, c => FeatureService.Tab(c, document, RequireSketch(sketch, name), direction, newBody), cancellationToken),
            SheetMetalAction.ContourFlange => runner.RunAsync(tool, name, c => FeatureService.ContourFlange(c, document, RequireSketch(sketch, name),
                width, direction, materialSide, radius), cancellationToken),
            SheetMetalAction.Flange => runner.RunAsync(tool, name, c => FeatureService.Flange(c, document,
                new FlangeSpec(edges, length, angle, side, radius, dimension)), cancellationToken),
            SheetMetalAction.Hem => runner.RunAsync(tool, name, c => FeatureService.Hem(c, document,
                new HemSpec(edges, hemType, length, radius, length2, radius2, side)), cancellationToken),
            SheetMetalAction.BreakCorner => runner.RunAsync(tool, name, c => FeatureService.BreakCorner(c, document, edges, cornerType, size), cancellationToken),
            SheetMetalAction.Flatten => runner.RunAsync(tool, name, c => FeatureService.Flatten(c, document), cancellationToken),
            SheetMetalAction.BendAngle => runner.RunAsync(tool, name, c => FeatureService.BendAngle(c, document, faces, fixedFace, angle), cancellationToken),
            SheetMetalAction.BendRadius => runner.RunAsync(tool, name, c => FeatureService.BendRadius(c, document, faces, radius), cancellationToken),
            SheetMetalAction.Convert => runner.RunAsync(tool, name, c => FeatureService.ConvertToSheet(c, document, faces, edges), cancellationToken),
            SheetMetalAction.Transform => runner.RunAsync(tool, name, c => FeatureService.TransformToSheet(c, document, faces, edges), cancellationToken),
            SheetMetalAction.MatchFace => runner.RunAsync(tool, name, c => FeatureService.MatchFace(c, document, faces, plane, distance), cancellationToken),
            SheetMetalAction.Louver => runner.RunAsync(tool, name, c => FeatureService.Louver(c, document,
                new LouverSpec(faces, point, along, length, width, height, louverEnd, radius)), cancellationToken),
            SheetMetalAction.TabSlot => runner.RunAsync(tool, name, c => FeatureService.TabSlot(c, document,
                new TabSlotSpec(edges, faces, length, count, spacing, distance, gap, depth)), cancellationToken),
            SheetMetalAction.Unbend => runner.RunAsync(tool, name, c => FeatureService.Unbend(c, document, fixedFace, faces), cancellationToken),
            SheetMetalAction.Gusset => runner.RunAsync(tool, name, c => FeatureService.Gusset(c, document,
                new GussetSpec(faces, edges, depth, width, gussetShape, radius, count, spacing, distance)), cancellationToken),
            SheetMetalAction.BendTable => runner.RunAsync(tool, name, c => FeatureService.BendTable(c, document, sequence), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_sheetmetal_form", Title = "Sheet metal forming and cutting", Destructive = false, OpenWorld = false)]
    [Description("""
        Sketch-based sheet metal features (ordered modelling), in mm and degrees. Draw the sketch on the sheet (se_sketch create on a sheet face or a plane of it) and close it.
        dimple | drawn_cutout | normal_cutout (cuts through the thickness) | etch (lines marked on the face; also in a part) | jog | bend | bead.
        Example: {"action":"normal_cutout","sketch":"sketch:30"}.
        """)]
    public Task<CallToolResult> SheetMetalForm(
        SheetFormAction action,
        [Description("dimple, drawn_cutout, normal_cutout: closed sketch handle. jog, bend: one line across the sheet. bead: open path. etch: lines marked on the face.")] string sketch,
        [Description("dimple, drawn_cutout, normal_cutout with extent finite: depth in mm.")] double? depth = null,
        [Description("jog, bead: height in mm.")] double? height = null,
        [Description("bead: width in mm.")] double? width = null,
        [Description("bend: angle between the bent part and the sheet in degrees (0 < angle < 180; 90 = perpendicular, 60 folds it back over the sheet).")] double? angle = null,
        [Description("auto: normal_cutout cuts into the material when the sketch lies on a sheet face, otherwise tries the sketch normal and then the other side; the other actions use normal | normal: towards the sketch normal returned by se_sketch create (dimple, drawn_cutout, jog, bend, bead: the side the form rises to) | reverse.")] FormDirection direction = FormDirection.Auto,
        [Description("jog, bend: the part of the sheet that moves, right or left of the line walking from its first to its second point, seen from the side the sketch normal points to (right = line direction x normal).")] MovingSide movingSide = MovingSide.Right,
        [Description("bend: position of the bend relative to the line; inside = the outer face of the bent part on the line.")] BendPosition position = BendPosition.Inside,
        [Description("jog: material side.")] SheetMetalSide side = SheetMetalSide.Inside,
        [Description("bead: cross-section.")] BeadType beadType = BeadType.U,
        [Description("normal_cutout: cut method.")] CutoutMethod method = CutoutMethod.Thickness,
        [Description("bead: lanced = open ends, punched = cut ends (punchWidth), formed = closed, drawn ends.")] BeadEnd beadEnd = BeadEnd.Lanced,
        [Description("bead with beadEnd punched: width of the punched end in mm (default: the bead width).")] double? punchWidth = null,
        [Description("normal_cutout: through_next = to the first wall it meets; finite = depth from the sketch plane; from_to = up to 'to'.")] CutoutExtent extent = CutoutExtent.ThroughAll,
        [Description("normal_cutout from_to: the plane the cut ends at, as an index or handle from se_ref_plane, or a planar face.")] string? to = null,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_sheetmetal_form", Snake(action), c => FeatureService.SheetForm(c, document, new SheetFormSpec(sketch, action,
            depth, height, width, angle, direction, movingSide, position, side, beadType, method, beadEnd, punchWidth, extent, to)),
            cancellationToken);

    private static string RequireSketch(string? sketch, string action) => string.IsNullOrWhiteSpace(sketch)
        ? throw ToolException.InvalidArgument($"Action '{action}' requires 'sketch'.", "Create and close one with se_sketch.")
        : sketch;
}
