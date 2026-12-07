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

/// <summary>Tolerance and texts of a dimension of a drawing, a sketch or the PMI.</summary>
[McpServerToolType]
public sealed class DimensionTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_dimension", Title = "Dimension tolerance, text, placement, tracker and arrangement", Destructive = true, OpenWorld = false)]
    [Description("""
        Tolerance, texts and placement of dimensions: drawing dimensions (se_drawing dimension, dimensions), sketch or PMI dimensions by handle. mm or degrees.
        get (value, tolerance kind, upper, lower, hole, shaft, prefix, suffix, override; drawing dimensions also style, trackDistance and textOffset in mm) |
        tolerance (kind; read back, and put back as it was if Solid Edge does not keep it) |
        text (prefix, suffix, override = the text shown instead of the value; an empty text clears it) |
        tracker (drawing, no dimension: the dimensions whose value changed or that came loose when the views were updated: dimension, reason, previous, current, sheet) |
        alignment_set (drawing: whether dimensions placed in line keep their alignment set) |
        arrange (spaces dimensions out from the outline they measure; result: each dimension's value and centre before and after) |
        place (drawing: trackDistances and/or textOffsets; read back, all put back on a failure; result: each one's trackDistance, textOffset and centre) |
        delete (removes drawing dimensions, several at once; the sheet's count is read before and after, and the handles are retired).
        Dimensions with a fit fill the tolerance table of a view (se_drawing tolerance_table).
        Example: {"action":"tolerance","dimension":"dimension:13","tolerance":"fit","hole":"H7"}.
        """)]
    public Task<CallToolResult> Dimension(
        DimensionAction action,
        [Description("get, tolerance, text: the dimension handle (place, delete: one handle instead of dimensions).")] string? dimension = null,
        [Description("tolerance: the kind. plus_minus and limits use upper and lower; fit, fit_plus_minus and fit_limits use hole and/or shaft.")] DimensionTolerance? tolerance = null,
        [Description("plus_minus, limits: upper deviation as text in the dimension's units, e.g. \"0.1\".")] string? upper = null,
        [Description("plus_minus, limits: lower deviation as text, e.g. \"-0.2\".")] string? lower = null,
        [Description("fit*: ISO hole class, capital letters, e.g. H7.")] string? hole = null,
        [Description("fit*: ISO shaft class, small letters, e.g. g6.")] string? shaft = null,
        [Description("text: prefix before the value (e.g. 4x), empty to clear.")] string? prefix = null,
        [Description("text: suffix after the value, empty to clear.")] string? suffix = null,
        [Description("text: text shown instead of the value, empty to clear.")] string? @override = null,
        [Description("tracker, alignment_set, arrange: the drawing document (default: the active one).")] string? document = null,
        [Description("tracker: empty the list after reading it.")] bool clear = false,
        [Description("alignment_set: true keeps the alignment sets, false lets dimensions move on their own; omit to read.")] bool? maintain = null,
        [Description("place, delete: drawing dimension handles (se_drawing dimensions). arrange: all on one sheet, or se_pmi list handles of one model; default every dimension of the active sheet.")] string[]? dimensions = null,
        [Description("arrange: spacing as a multiple of the stack pitch of the dimension style (default 1).")] double? pitch = null,
        [Description("arrange: keep the arranged dimensions tied together.")] bool associative = true,
        [Description("place: mm, the dimension line's distance from what it measures (the sign follows the measured edge); one value for all or one per dimension.")] double[]? trackDistances = null,
        [Description("place: text offsets in mm from the default text position, as x, y pairs, one pair for all or one per dimension.")] double[]? textOffsets = null,
        CancellationToken cancellationToken = default)
    {
        string act = Snake(action);
        if (action == DimensionAction.Tracker)
        {
            return runner.RunAsync("se_dimension", act, c => DimensionService.Tracker(c, document, clear), cancellationToken);
        }

        if (action == DimensionAction.Arrange)
        {
            return runner.RunAsync("se_dimension", act, c => DimensionService.Arrange(c, document, dimensions, pitch, associative), cancellationToken);
        }

        if (action == DimensionAction.AlignmentSet)
        {
            return runner.RunAsync("se_dimension", act, c => DimensionService.AlignmentSet(c, document, maintain), cancellationToken);
        }

        if (action is DimensionAction.Place or DimensionAction.Delete)
        {
            return action == DimensionAction.Delete
                ? runner.RunAsync("se_dimension", act, c => DimensionService.Delete(c, DimensionService.Handles(dimension, dimensions)), cancellationToken)
                : runner.RunAsync("se_dimension", act, c => DimensionService.Place(c, DimensionService.Handles(dimension, dimensions), trackDistances, textOffsets), cancellationToken);
        }

        var spec = new DimensionSpec(action, dimension, tolerance, upper, lower, hole, shaft, prefix, suffix, @override);
        return runner.RunAsync("se_dimension", act, c => DimensionService.Run(c, spec), cancellationToken);
    }
}
