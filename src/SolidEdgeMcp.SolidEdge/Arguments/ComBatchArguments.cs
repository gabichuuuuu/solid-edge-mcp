// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SolidEdgeMcp.SolidEdge.Arguments;

public enum ComBatchOp
{
    Get,
    Set,
    Invoke,
    Items,
}

/// <summary>
/// One step of <c>se_com_batch</c>: the arguments of the <c>se_com_*</c> tool named by <c>op</c>. The JSON fields stay
/// <see cref="JsonElement"/> (absent or null = null) because they go to the generic layer as they came.
/// </summary>
public sealed record ComBatchStep(
    [property: JsonRequired, Description("get | set | invoke | items: the se_com_* tool of that name.")] ComBatchOp Op,
    [property: JsonRequired, Description("Handle, 'app', 'active_document', or a reference to an earlier step: '$id', '$index' or '$id.path'.")] string Target,
    [property: Description("get, set, items: property name.")] string? Member = null,
    [property: Description("invoke: method name.")] string? Method = null,
    [property: Description("invoke: positional arguments (JSON array); {\"handle\":\"$id.result.handle\"} takes an earlier result.")] JsonElement? Arguments = null,
    [property: Description("set: new value (JSON).")] JsonElement? Value = null,
    [property: Description("get, set: index arguments (JSON array).")] JsonElement? Index = null,
    [property: Description("items: first item (default 0).")] int? Offset = null,
    [property: Description("items: maximum number of items (default 100).")] int? Limit = null,
    [property: Description("Name for later references: letters, digits and underscores, not a number.")] string? Id = null);
