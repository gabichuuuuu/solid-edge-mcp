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

/// <summary>Tables of their own, pictures, smart frames, symbols and connectors on drawing sheets.</summary>
[McpServerToolType]
public sealed class SheetContentTools(ToolRunner runner, PathGuard guard)
{
    [McpServerTool(Name = "se_sheet_content", Title = "Tables, images, frames, symbols and connectors on drawing sheets", Destructive = true, OpenWorld = false)]
    [Description("""
        Tables of your own (a revision list), pictures, smart frames, symbols (saved drawings) and connectors on drawing sheets. Positions in mm from the lower-left corner of the sheet.
        list (tables of the drawing with cells; images, frames, symbols and connectors of the sheet) | table | cell (also in a parts list from se_drawing, where it is written as an override; restore drops it) | rows (added at the end) | hide_rows | delete_rows (in a parts list only rows added by 'rows') | column (parts list: the property text of a column, e.g. %{File Name|G}) | image | frame (an empty smart frame) | symbol | watermark (faded text behind the drawing) | line_up (align texts) | connector | delete.
        Everything written is read back; a table, image or frame that does not come out as asked is removed, cells and rows that do not stay are put back. Columns count those shown. Parts lists and bend tables: se_drawing.
        Example: {"action":"table","columns":["REV","DESCRIPTION"],"rows":["A|First issue"],"position":[20,280]}.
        """)]
    public Task<CallToolResult> Content(
        SheetContentAction action,
        [Description("table: header text of each column.")] string[]? columns = null,
        [Description("table, rows: rows of cells split by '|', one cell per column, e.g. 'A|First issue|2026-10-12'.")] string[]? rows = null,
        [Description("table: width of each column in mm.")] double[]? widths = null,
        [Description("table, watermark: upper-left corner [x, y] in mm (a table defaults to 20 mm inside the sheet); image, frame, symbol: lower-left corner.")] double[]? position = null,
        [Description("cell, rows, hide_rows, delete_rows, column: table handle from 'list' or 'table', or a parts list handle from se_drawing.")] string? table = null,
        [Description("cell: row number from 1.")] int? row = null,
        [Description("cell, column: column number from 1 (columns shown).")] int? column = null,
        [Description("cell: several cells [{row, column, text}] written together and read back; restore = true on a parts list cell drops its override.")] CellWrite[]? cells = null,
        [Description("hide_rows, delete_rows: row numbers from 1.")] int[]? numbers = null,
        [Description("hide_rows: true hides the rows, false shows them.")] bool hidden = true,
        [Description("column: the property text of the column, e.g. %{File Name (no extension)|G}.")] string? propertyText = null,
        [Description("cell, rows, hide_rows, delete_rows, column: summary (the table handle and counts) or full (the whole table).")] DisplayDetail? detail = null,
        [Description("cell, watermark: the text.")] string? text = null,
        [Description("image: absolute path of the picture (.png, .jpg, .bmp, .gif, .tif, .emf or .wmf); symbol: of a saved .dft (allowed folders).")] string? path = null,
        [Description("image: width in mm (the height follows, proportions kept); frame: width in mm.")] double? width = null,
        [Description("image: height in mm (when no width is given); frame: height in mm.")] double? height = null,
        [Description("image, symbol: link the file instead of embedding it.")] bool link = false,
        [Description("delete: table (also a parts list or hole table of se_drawing), image, frame, symbol or connector handle; line_up: the text the others line up with (a text handle, se_annotation list).")] string? item = null,
        [Description("line_up: handles of the texts to move; connector: the two 2D elements (se_sketch on the sheet) the start and the end are tied to; the connector follows them.")] string[]? targets = null,
        [Description("line_up: left, right or center (x) and bottom, top or middle (y) of 'item' that the targets take.")] TextAlignment align = TextAlignment.Left,
        [Description("symbol: copy the 2D elements of the drawing onto the sheet instead of placing it as a symbol.")] bool geometry = false,
        [Description("frame: smart frame style name that keeps its size (se_styles type frame); default: the default style.")] string? style = null,
        [Description("connector: start and end [x1, y1, x2, y2] in mm on the sheet; with targets, each point picks the nearest key point of its element to tie to.")] double[]? points = null,
        [Description("connector: its shape.")] ConnectorType type = ConnectorType.Line,
        [Description("Sheet handle or name (default: the active sheet).")] string? sheet = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_sheet_content";
        string act = Snake(action);
        return action switch
        {
            SheetContentAction.List => runner.RunAsync(tool, act, c => DrawingService.Contents(c, document, sheet), cancellationToken),
            SheetContentAction.Table => runner.RunAsync(tool, act, c => DrawingService.AddTable(c, document, sheet, columns, rows, widths, position), cancellationToken),
            SheetContentAction.Cell => runner.RunAsync(tool, act, c => DrawingService.SetCell(c, table, row, column, text, cells, detail ?? DisplayDetail.Summary), cancellationToken),
            SheetContentAction.Rows => runner.RunAsync(tool, act, c => DrawingService.AddRows(c, table, rows, detail ?? DisplayDetail.Summary), cancellationToken),
            SheetContentAction.HideRows => runner.RunAsync(tool, act, c => DrawingService.HideRows(c, table, numbers, hidden, detail ?? DisplayDetail.Summary), cancellationToken),
            SheetContentAction.DeleteRows => runner.RunAsync(tool, act, c => DrawingService.DeleteRows(c, table, numbers, detail ?? DisplayDetail.Summary), cancellationToken),
            SheetContentAction.Column => runner.RunAsync(tool, act, c => DrawingService.SetColumnProperty(c, table, column, propertyText, detail ?? DisplayDetail.Summary), cancellationToken),
            SheetContentAction.Image => runner.RunAsync(tool, act, c => DrawingService.AddImage(c, document, sheet, path, position, width, height, link), cancellationToken,
                precheck: path is null ? null : () => guard.Check(path)),
            SheetContentAction.Frame => runner.RunAsync(tool, act, c => DrawingService.AddFrame(c, document, sheet, style, position, width, height), cancellationToken),
            SheetContentAction.Symbol => runner.RunAsync(tool, act, c => DrawingService.AddSymbol(c, document, sheet, path, position, link, geometry), cancellationToken,
                precheck: path is null ? null : () => guard.Check(path)),
            SheetContentAction.Watermark => runner.RunAsync(tool, act, c => DrawingService.AddWatermark(c, document, sheet, text, position), cancellationToken),
            SheetContentAction.LineUp => runner.RunAsync(tool, act, c => DrawingService.LineUpText(c, item, targets, align), cancellationToken),
            SheetContentAction.Connector => runner.RunAsync(tool, act, c => DrawingService.AddConnector(c, document, sheet, type, points, targets), cancellationToken),
            SheetContentAction.Delete => runner.RunAsync(tool, act, c => DrawingService.DeleteContent(c, item), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
