// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Runtime.InteropServices;
using SolidEdgeDraft;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Com;
using SolidEdgeMcp.SolidEdge.Session;

namespace SolidEdgeMcp.SolidEdge.Services;

/// <summary>
/// Cells, rows and columns of a table of its own and of a parts list. Verified in Solid Edge 2026 (A139): a parts list has
/// the Table members (Cell, Rows, Columns, Update). Its cell takes a text that Update throws away, unless the text is
/// written first and AllowCellOverrides is set after it (set first, the text is ignored; set to false, the text stays but
/// is no longer an override, and the next Update shows the model value again). HideRow persists through Update in both
/// kinds and the row keeps counting. Rows.Add works in both (a blank row, also before a row with after = false). Delete
/// removes a row of a table of its own and a row added to a parts list; a row that comes from the model (its ModelNode
/// answers) is rebuilt by the next Update. A TableRow is addressed by position, so it is always taken again with Item.
/// PropertyText of a parts list column takes effect at Update. SortAscending = false was not kept, SortPrecedence showed no
/// effect on a list already in order and ListType was not tested (the probe assembly has no subassemblies), so none of
/// them is offered.
/// </summary>
public static partial class DrawingService
{
    private readonly record struct TableTarget(object Table, string Handle, bool IsPartsList);

    private sealed record CellPlan(int Row, int Column, int Real, string? Text);

    private readonly record struct CellState(string Value, bool Allowed);

    /// <summary>Writes cells (several in one call, one Update) and reads each back after the Update.</summary>
    public static object SetCell(SeContext context, string? tableHandle, int? row, int? column, string? text, CellWrite[]? cells, DisplayDetail detail)
    {
        TableTarget target = ResolveTarget(context, tableHandle);
        CellWrite[] writes;
        if (cells is not null)
        {
            if (row is not null || column is not null || text is not null)
            {
                throw ToolException.InvalidArgument("Give 'cells' or 'row', 'column' and 'text', not both.");
            }

            writes = cells;
        }
        else
        {
            int r = row ?? throw ToolException.InvalidArgument("Action 'cell' requires 'row' (from 1), or 'cells'.");
            int c = column ?? throw ToolException.InvalidArgument("Action 'cell' requires 'column' (from 1), or 'cells'.");
            writes = [new CellWrite(r, c, text)];
        }

        CellPlan[] plan = PlanCells(target, writes);
        object[] done = WriteCells(target, plan);
        return new { table = TableResult(context, target, detail), cells = done };
    }

    /// <summary>Adds rows ('a|b|c') at the end of a table or parts list; if a cell does not stay, the rows are removed again.</summary>
    public static object AddRows(SeContext context, string? tableHandle, string[]? rows, DisplayDetail detail)
    {
        TableTarget target = ResolveTarget(context, tableHandle);
        if (rows is not { Length: > 0 } || rows.Any(r => r is null))
        {
            throw ToolException.InvalidArgument("Action 'rows' requires 'rows': the new rows, cells split by '|'.");
        }

        int shown = ShownColumns(target).Length;
        TableRows tableRows = RowsOf(target);
        int first = tableRows.Count;
        string[][] cells = [.. rows.Select(r => r.Split('|'))];
        if (cells.FirstOrDefault(r => r.Length > shown) is { } wide)
        {
            throw ToolException.InvalidArgument($"A row has {wide.Length} cells and the table {shown} columns.");
        }

        int added = 0;
        try
        {
            for (int r = 0; r < cells.Length; r++)
            {
                tableRows.Add(Math.Max(first + r, 1), true);
                added++;
            }

            // A row added to a parts list has no model value: an empty cell needs no override.
            int[] real = ShownColumns(target);
            CellPlan[] plan = [.. cells.SelectMany((row, r) => row
                .Select((text, c) => new CellPlan(first + r + 1, c + 1, real[c], text))
                .Where(p => !target.IsPartsList || p.Text!.Length > 0))];
            WriteCells(target, plan);
            if (tableRows.Count != first + cells.Length)
            {
                throw new ToolException("table_failed", $"The table has {tableRows.Count} rows instead of {first + cells.Length}.");
            }

            return new { table = TableResult(context, target, detail), added = new { first = first + 1, count = cells.Length } };
        }
        catch (Exception ex) when (IsTableFailure(ex))
        {
            for (int n = first + added; n > first; n--)
            {
                TryTable(() => tableRows.Item(n).Delete());
            }

            TryTable(() => Update(target));
            throw;
        }
    }

    /// <summary>Hides or shows rows (they keep their numbers and stay in the table); each is read back after the update.</summary>
    public static object HideRows(SeContext context, string? tableHandle, int[]? numbers, bool hidden, DisplayDetail detail)
    {
        TableTarget target = ResolveTarget(context, tableHandle);
        int[] rows = RowNumbers(target, numbers, "hide_rows");
        TableRows tableRows = RowsOf(target);
        bool[] before = [.. rows.Select(n => tableRows.Item(n).HideRow)];
        int touched = 0;
        try
        {
            foreach (int n in rows)
            {
                touched++;
                tableRows.Item(n).HideRow = hidden;
            }

            Update(target);
            foreach (int n in rows)
            {
                if (tableRows.Item(n).HideRow != hidden)
                {
                    throw new ToolException("table_failed", $"Solid Edge did not {(hidden ? "hide" : "show")} row {n}.");
                }
            }
        }
        catch (Exception ex) when (IsTableFailure(ex))
        {
            for (int i = 0; i < touched; i++)
            {
                int n = rows[i], k = i;
                TryTable(() => tableRows.Item(n).HideRow = before[k]);
            }

            TryTable(() => Update(target));
            throw;
        }

        return new { table = TableResult(context, target, detail), rows = rows.Select(n => new { row = n, hidden }).ToArray() };
    }

    /// <summary>
    /// Deletes rows of a table of its own or rows added to a parts list. A parts list row that comes from the model would be
    /// rebuilt by the next update, so it is refused up front (hide it instead). The rows are put back if the count is wrong.
    /// </summary>
    public static object DeleteRows(SeContext context, string? tableHandle, int[]? numbers, DisplayDetail detail)
    {
        TableTarget target = ResolveTarget(context, tableHandle);
        int[] rows = [.. RowNumbers(target, numbers, "delete_rows").OrderDescending()];
        TableRows tableRows = RowsOf(target);
        int count = tableRows.Count;
        int? model = target.IsPartsList ? rows.Cast<int?>().FirstOrDefault(n => Late.TryGet(tableRows.Item(n!.Value), "ModelNode") is not null) : null;
        if (model is not null)
        {
            throw ToolException.InvalidArgument($"Row {model} of the parts list comes from the model: Solid Edge rebuilds it at the next update.",
                "Hide it with action 'hide_rows'; only rows added with action 'rows' can be deleted.");
        }

        int columns = Late.Count(Late.Get(target.Table, "Columns")!);
        string[][] saved = [.. rows.Select(n => Enumerable.Range(1, columns).Select(c => CellOf(target.Table, n, c).value ?? "").ToArray())];
        int deleted = 0;
        try
        {
            foreach (int n in rows)
            {
                tableRows.Item(n).Delete();
                deleted++;
            }

            Update(target);
            if (tableRows.Count != count - rows.Length)
            {
                throw new ToolException("table_failed", $"The table has {tableRows.Count} rows instead of {count - rows.Length}.");
            }
        }
        catch (Exception ex) when (IsTableFailure(ex))
        {
            // The deleted rows are the first 'deleted' of the descending list: put them back from the top.
            for (int i = deleted - 1; i >= 0; i--)
            {
                int n = rows[i], k = i;
                TryTable(() =>
                {
                    if (n <= tableRows.Count)
                    {
                        tableRows.Add(n, false);
                    }
                    else
                    {
                        tableRows.Add(Math.Max(tableRows.Count, 1), true);
                    }

                    for (int c = 1; c <= columns; c++)
                    {
                        if (saved[k][c - 1].Length > 0)
                        {
                            Apply(target.IsPartsList, CellOf(target.Table, n, c), saved[k][c - 1]);
                        }
                    }
                });
            }

            TryTable(() => Update(target));
            throw;
        }

        return new { table = TableResult(context, target, detail), deleted = rows.Order().ToArray() };
    }

    /// <summary>
    /// The property text of a parts list column (e.g. %{File Name|G}), which decides what its cells show; read back, and
    /// put back to the previous text if Solid Edge does not keep it.
    /// </summary>
    public static object SetColumnProperty(SeContext context, string? tableHandle, int? column, string? propertyText, DisplayDetail detail)
    {
        TableTarget target = ResolveTarget(context, tableHandle);
        if (!target.IsPartsList)
        {
            throw ToolException.InvalidArgument("Action 'column' works on a parts list: the columns of a table of your own have no property.");
        }

        int number = column ?? throw ToolException.InvalidArgument("Action 'column' requires 'column' (from 1 among the columns shown).");
        if (string.IsNullOrWhiteSpace(propertyText))
        {
            throw ToolException.InvalidArgument("Action 'column' requires 'propertyText': the property of the column, e.g. %{File Name (no extension)|G}.",
                "Read the current texts with se_com_get PropertyText on a column of the parts list.");
        }

        int[] shown = ShownColumns(target);
        if (number < 1 || number > shown.Length)
        {
            throw ToolException.InvalidArgument($"The parts list shows {shown.Length} columns: there is no column {number}.");
        }

        var columns = (TableColumns)Late.Get(target.Table, "Columns")!;
        TableColumn tableColumn = columns.Item(shown[number - 1]);
        string previous = tableColumn.PropertyText ?? "";
        try
        {
            tableColumn.PropertyText = propertyText;
            Update(target);
            if (tableColumn.PropertyText != propertyText)
            {
                throw new ToolException("table_failed", $"Solid Edge kept '{tableColumn.PropertyText}' instead of '{propertyText}'.");
            }
        }
        catch (Exception ex) when (IsTableFailure(ex))
        {
            TryTable(() => tableColumn.PropertyText = previous);
            TryTable(() => Update(target));
            throw;
        }

        return new { table = TableResult(context, target, detail), column = new { number, header = tableColumn.Header, propertyText = tableColumn.PropertyText, previous } };
    }

    private static CellPlan[] PlanCells(TableTarget target, CellWrite[] writes)
    {
        if (writes.Length == 0)
        {
            throw ToolException.InvalidArgument("'cells' is empty: give at least one {row, column, text}.");
        }

        int rowCount = RowsOf(target).Count;
        int[] shown = ShownColumns(target);
        var plan = new List<CellPlan>();
        for (int i = 0; i < writes.Length; i++)
        {
            CellWrite w = writes[i] ?? throw ToolException.InvalidArgument($"'cells[{i}]' is null.");
            if (w.Row < 1 || w.Row > rowCount || w.Column < 1 || w.Column > shown.Length)
            {
                throw ToolException.InvalidArgument($"The table has {rowCount} rows and {shown.Length} columns: there is no cell ({w.Row}, {w.Column}).", "Add rows with action 'rows'.");
            }

            if (w.Restore && (!target.IsPartsList || w.Text is not null))
            {
                throw ToolException.InvalidArgument($"'cells[{i}]': 'restore' is for a cell of a parts list and takes no text.");
            }

            if (plan.Any(p => p.Row == w.Row && p.Column == w.Column))
            {
                throw ToolException.InvalidArgument($"The cell ({w.Row}, {w.Column}) is given twice.");
            }

            plan.Add(new CellPlan(w.Row, w.Column, shown[w.Column - 1], w.Restore ? null : w.Text ?? ""));
        }

        return [.. plan];
    }

    private static object[] WriteCells(TableTarget target, CellPlan[] plan)
    {
        CellState[] before = [.. plan.Select(p =>
        {
            TableCell cell = CellOf(target.Table, p.Row, p.Real);
            return new CellState(cell.value ?? "", target.IsPartsList && cell.AllowCellOverrides);
        })];
        int touched = 0;
        try
        {
            foreach (CellPlan p in plan)
            {
                touched++;
                Apply(target.IsPartsList, CellOf(target.Table, p.Row, p.Real), p.Text);
            }

            Update(target);
            foreach (CellPlan p in plan)
            {
                TableCell cell = CellOf(target.Table, p.Row, p.Real);
                if (p.Text is null)
                {
                    if (cell.IsOverridden)
                    {
                        throw new ToolException("table_failed", $"Solid Edge kept the override in row {p.Row}, column {p.Column}.");
                    }
                }
                else if ((cell.value ?? "") != p.Text)
                {
                    throw new ToolException("table_failed", $"Solid Edge kept '{cell.value ?? ""}' in row {p.Row}, column {p.Column} instead of '{p.Text}'.");
                }
            }
        }
        catch (Exception ex) when (IsTableFailure(ex))
        {
            for (int i = 0; i < touched; i++)
            {
                int k = i;
                TryTable(() => Reset(target.IsPartsList, CellOf(target.Table, plan[k].Row, plan[k].Real), before[k]));
            }

            TryTable(() => Update(target));
            throw;
        }

        return [.. plan.Select(p =>
        {
            string value = CellOf(target.Table, p.Row, p.Real).value ?? "";
            return target.IsPartsList
                ? (object)new { row = p.Row, column = p.Column, text = value, overridden = p.Text is not null }
                : new { row = p.Row, column = p.Column, text = value };
        })];
    }

    /// <summary>
    /// A cell of a table of its own takes the text. A parts list cell keeps it through Update only as an override: allowance
    /// off, text, allowance on (the text is ignored when the allowance is already on); with <paramref name="text"/> null the
    /// override is dropped and the model value comes back at the update.
    /// </summary>
    private static void Apply(bool partsList, TableCell cell, string? text)
    {
        if (!partsList)
        {
            cell.value = text ?? "";
            return;
        }

        cell.AllowCellOverrides = false;
        if (text is not null)
        {
            cell.value = text;
            cell.AllowCellOverrides = true;
        }
    }

    private static void Reset(bool partsList, TableCell cell, CellState before)
    {
        if (!partsList)
        {
            cell.value = before.Value;
            return;
        }

        cell.AllowCellOverrides = false;
        if (before.Allowed)
        {
            cell.value = before.Value;
            cell.AllowCellOverrides = true;
        }
    }

    private static TableTarget ResolveTarget(SeContext context, string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle))
        {
            throw ToolException.InvalidArgument("'table' is required: a table handle from action 'list' or 'table', or a parts list handle from se_drawing.");
        }

        object item = context.Handles.Resolve(handle, "table");
        return item switch
        {
            SolidEdgeDraft.PartsList => new TableTarget(item, handle, true),
            Table => new TableTarget(item, handle, false),
            _ => throw new ToolException("handle_wrong_type", $"'{handle}' is not a table of your own or a parts list.",
                "Use a handle from se_sheet_content list or table, or from se_drawing parts_list or tables."),
        };
    }

    private static TableRows RowsOf(TableTarget target) => (TableRows)Late.Get(target.Table, "Rows")!;

    private static void Update(TableTarget target) => Late.Call(target.Table, "Update");

    /// <summary>The positions of the columns that are shown: a column number of the tool counts only those, as the rows of se_drawing tables do.</summary>
    private static int[] ShownColumns(TableTarget target)
    {
        var columns = (TableColumns)Late.Get(target.Table, "Columns")!;
        return [.. Enumerable.Range(1, columns.Count).Where(c => columns.Item(c).Show)];
    }

    private static int[] RowNumbers(TableTarget target, int[]? numbers, string action)
    {
        if (numbers is not { Length: > 0 })
        {
            throw ToolException.InvalidArgument($"Action '{action}' requires 'numbers': the row numbers from 1.");
        }

        int count = RowsOf(target).Count;
        int? bad = numbers.Cast<int?>().FirstOrDefault(n => n < 1 || n > count);
        if (bad is not null)
        {
            throw ToolException.InvalidArgument($"The table has {count} rows: there is no row {bad}.");
        }

        return numbers.Distinct().Count() == numbers.Length ? numbers : throw ToolException.InvalidArgument("A row number is given twice.");
    }

    private static object TableResult(SeContext context, TableTarget target, DisplayDetail detail)
    {
        if (detail == DisplayDetail.Full)
        {
            var draft = (DraftDocument)context.DocumentOf(target.Handle);
            return target.IsPartsList ? DescribePartsList(context, draft, (SolidEdgeDraft.PartsList)target.Table) : DescribeTable(context, draft, (Table)target.Table);
        }

        return new { handle = target.Handle, rowCount = RowsOf(target).Count, columnCount = ShownColumns(target).Length };
    }

    private static bool IsTableFailure(Exception ex) =>
        ex is ToolException || (ComErrors.Unwrap(ex) is COMException or ArgumentException && !ComErrors.IsGone(ex));

    /// <summary>Cleanup after a failure: the error reported is the original one.</summary>
    private static void TryTable(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex))
        {
            // Left as it is; the caller reports the first error.
        }
    }
}
