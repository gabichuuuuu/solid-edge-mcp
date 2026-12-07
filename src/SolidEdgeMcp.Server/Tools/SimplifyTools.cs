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

/// <summary>The simplified model of a part (Simplify tab) or of an assembly.</summary>
[McpServerToolType]
public sealed class SimplifyTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_simplify", Title = "Simplified model", Destructive = true, OpenWorld = false)]
    [Description("""
        The simplified model of a part or sheet metal part: a lighter copy of the design body, without small holes, rounds or chosen faces, that assemblies can show instead (se_options assembly simplification). The design body never changes. Lengths in mm.
        status (whether there is one, which model is active (design | simplified), the simplified body (handle, volume, faces) and its features) | create (from the design body, and activates it; once per document: Solid Edge cannot remove it afterwards) |
        delete_holes (every hole up to 'diameter') | delete_rounds | delete_faces (removed and healed) | delete_region (the region inside a closed loop of 'edges') | activate (what Solid Edge shows and edits) | delete (one simplification feature) | save_as (the simplified body as Parasolid).
        Faces and edges are those of the simplified body (se_geometry with source = the body from status).
        An assembly: status (what it leaves out, mode) | create (leaves out occurrences and/or the components smaller than 'ratio') |
        visible_faces (Simplify > Visible Faces: only what is seen from outside) | update (made again from the components as they are) | delete | save_as (a .par of what is left).
        Example: {"action":"delete_holes","diameter":12}.
        """)]
    public Task<CallToolResult> Simplify(
        SimplifyAction action,
        [Description("delete_holes: largest hole diameter to delete (mm).")] double? diameter = null,
        [Description("delete_rounds, delete_faces: face handles of the simplified body; delete_region: [one face inside the region].")] string[]? faces = null,
        [Description("delete_region: the closed loop of edges around the region (simplified body).")] string[]? edges = null,
        [Description("activate: the model to show and edit.")] SimplifyModel? model = null,
        [Description("delete: handle of a simplification feature (from status).")] string? feature = null,
        [Description("Assembly create, visible_faces: occurrence handles to leave out.")] string[]? occurrences = null,
        [Description("Assembly create, visible_faces: leave out the components smaller than this share of the assembly size (0-1).")] double? ratio = null,
        [Description("save_as: absolute path to write (allowed folders): a .par for an assembly, .x_t or .x_b for a part.")] string? path = null,
        [Description("Assembly visible_faces: copy whole bodies instead of the visible faces.")] bool bodies = false,
        string? document = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_simplify", Snake(action), c => SimplifyService.Run(c, document, action, diameter, faces,
            model, feature, edges, occurrences, ratio, path, bodies), cancellationToken);
}
