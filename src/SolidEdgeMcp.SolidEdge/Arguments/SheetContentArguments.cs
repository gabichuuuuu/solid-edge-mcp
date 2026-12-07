// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json.Serialization;

namespace SolidEdgeMcp.SolidEdge.Arguments;

public enum SheetContentAction
{
    List,
    Table,
    Cell,
    Rows,
    HideRows,
    DeleteRows,
    Column,
    Image,
    Frame,
    Symbol,
    Watermark,
    LineUp,
    Connector,
    Delete,
}

public enum ConnectorType
{
    Line,
    Jump,
    Corner,
    Step,
    Gap,
}

public enum TextAlignment
{
    Left,
    Right,
    Center,
    Bottom,
    Top,
    Middle,
}

/// <summary>One cell of <c>se_sheet_content cell</c> with 'cells': where it is and what it takes.</summary>
public sealed record CellWrite(
    [property: JsonRequired, Description("Row number from 1.")] int Row,
    [property: JsonRequired, Description("Column number from 1 among the columns shown.")] int Column,
    [property: Description("New text (default empty).")] string? Text = null,
    [property: Description("Parts list only: drop the override and show the model value again.")] bool Restore = false);
