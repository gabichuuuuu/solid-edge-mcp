// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Export, UI commands and selection.</summary>
[McpServerToolType]
public sealed class AppTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_export", Title = "Export to neutral formats", Destructive = true, OpenWorld = false)]
    [Description("""
        Writes a copy of a document in another format, chosen by the extension of 'path'; the document itself is not renamed.
        Part, sheet metal, assembly: .stp/.step, .igs/.iges, .x_t, .x_b, .stl (in mm, with triangles and box), .jt, .sat, .3mf, .obj, .plmxml, .u3d, .xgl, .pdf (a page with a picture of the view; a 3D PDF is se_publish pdf3d), .model (CATIA V4); part and sheet metal also .catpart (CATIA V5); assembly also .catproduct (CATIA V5, a .CATPart per part beside it, replacing files of the same name). Files a translator writes beside the target (OBJ materials, PLM XML bodies) are listed in alsoWritten. Draft: .pdf (the sheets chosen by the PDF options: the active one by default), .dxf, .dwg, .igs, .tif. PDF results give their pages and page sizes in mm.
        flatPattern (sheet metal): flat pattern as .dxf/.dwg; save the part first (where Solid Edge refuses it, it is written from a drawing of the file). bodies: Save Selected Model. table: a drawing table's shown cells with its header row; an assembly's bill of materials is se_bom 'path'. files: batch export, as Solid Edge Translation Services. Images of the view: se_view capture with 'path'.
        Example: {"files":["D:\\CAD\\parts"],"format":"step","path":"D:\\CAD\\step"}.
        """)]
    public Task<CallToolResult> Export(
        [Description("Absolute output path in an allowed folder; its extension selects the format. With 'files': the output folder.")] string path,
        string? document = null,
        [Description("Replace the file if it exists.")] bool overwrite = false,
        [Description("Sheet metal: export the flat pattern instead of the model (.dxf or .dwg).")] bool flatPattern = false,
        [Description("Part, .x_t or .x_b: one design body handle (se_body list) written alone, or all of them.")] string[]? bodies = null,
        [Description("A drawing table (a parts list, hole or other table handle from se_drawing tables or se_sheet_content list) written to the .csv or .xlsx 'path'.")] string? table = null,
        [Description("Batch: saved Solid Edge files or folders written as 'format' into the folder 'path', each with its own name. A file already open is exported from its document; the others are opened and closed without saving. Each file reports its result or error.")] string[]? files = null,
        [Description("files: the extension of the format, e.g. 'step', 'x_t', 'pdf', 'dxf'.")] string? format = null,
        [Description("files: include the subfolders of the folders given.")] bool subfolders = false,
        CancellationToken cancellationToken = default) =>
        files is { Length: > 0 }
            ? runner.RunAsync("se_export", "batch", c => ExportService.ExportFiles(c, files, path,
                ToolRunner.Require(format, "format", "batch"), subfolders, overwrite), cancellationToken, timeout: TimeSpan.FromMinutes(30))
            : runner.RunAsync("se_export", flatPattern ? "flat_pattern" : table is null ? "export" : "table",
                c => ExportService.Export(c, document, path, overwrite, flatPattern, bodies, table), cancellationToken);

    [McpServerTool(Name = "se_command", Title = "Run a UI command", Destructive = true, OpenWorld = false)]
    [Description("""
        Solid Edge UI commands, as if the person clicked them. find (lists names and ids, without needing Solid Edge) |
        run (commands that need picks or a dialog wait for the person: prefer the specific se_* tools when they exist) |
        check (whether this installation knows the command, its licence includes it and it can run now, without running it).
        Example: {"action":"find","query":"Hole"}.
        """)]
    public Task<CallToolResult> Command(
        CommandAction action,
        [Description("find: text contained in the command name.")] string? query = null,
        [Description("find, check: environment (Part, SheetMetal, Assembly, Detail, Profile...); check: default the active one.")] string? environment = null,
        [Description("run, check: command name such as 'PartViewISOView' or 'Environment.Name', or numeric id.")] string? command = null,
        int offset = 0,
        [Description("find: maximum number of results.")] int limit = 50,
        CancellationToken cancellationToken = default) => action switch
        {
            CommandAction.Find => runner.RunLocalAsync("se_command", "find",
                () => Task.FromResult<object?>(CommandService.Find(ToolRunner.Require(query, "query", "find"), environment, offset, limit))),
            CommandAction.Run => runner.RunAsync("se_command", "run",
                c => CommandService.Run(c, ToolRunner.Require(command, "command", "run")), cancellationToken),
            CommandAction.Check => runner.RunAsync("se_command", "check",
                c => CommandService.Check(c, ToolRunner.Require(command, "command", "check"), environment), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    [McpServerTool(Name = "se_selection", Title = "Selection", Destructive = false, OpenWorld = false)]
    [Description("""
        Active selection in Solid Edge. get (what is selected, e.g. by the person, with handles usable in other tools) |
        set (replaces the selection) | add | clear.
        """)]
    public Task<CallToolResult> Selection(
        SelectionAction action,
        [Description("set, add: handles of faces, edges, features, occurrences...")] string[]? handles = null,
        int offset = 0,
        [Description("get: maximum number of items.")] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_selection";
        string name = action.ToString();
        return action switch
        {
            SelectionAction.Get => runner.RunAsync(tool, name, c => SelectionService.Get(c, offset, limit), cancellationToken),
            SelectionAction.Set => runner.RunAsync(tool, name, c => SelectionService.Set(c, handles, append: false), cancellationToken),
            SelectionAction.Add => runner.RunAsync(tool, name, c => SelectionService.Set(c, handles, append: true), cancellationToken),
            SelectionAction.Clear => runner.RunAsync(tool, name, SelectionService.Clear, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
