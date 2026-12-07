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

/// <summary>PMI (3D) dimensions of parts and sheet metal: list, place, drive, lock, delete, copy from a feature, and the PMI display.</summary>
[McpServerToolType]
public sealed class PmiTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_pmi", Title = "PMI dimensions (3D driving dimensions)", Destructive = true, OpenWorld = false)]
    [Description("""
        3D (PMI) dimensions of a part or sheet metal document: the ones synchronous features carry (a se_primitive box: height, width, length). mm and degrees. 'dimensions' are indexes, handles or names from list.
        list (index, handle, name, type, value, locked, status, faces) | set (one dimension: the model changes to it) | lock, unlock (a locked dimension drives the model and keeps its value in later synchronous edits) | delete (the model stays as it is) | move (one dimension: its line's stand-off, as in dimension) | display, set_display (returns the previous values) | copy (Copy to PMI: the dimensions of the feature's sketch become PMI dimensions; each call adds them again; returns the new ones) | size | plane (Lock Dimension Plane for new PMI) | axis (a straight edge that orients new PMI dimensions) | dimension (adds a PMI dimension: linear, diameter, radius or angle; checked against the geometry; not drivable).
        set works in synchronous modelling (switched for the call), checks the value the model measures and puts the old one back if it differs (value_rejected). size, plane and axis return the old state.
        PMI annotations: se_pmi_annotation. Dimensions of sketches and ordered features: se_variables.
        Example: {"action":"set","dimensions":["Linear_2"],"value":80}.
        """)]
    public Task<CallToolResult> Pmi(
        PmiAction action,
        [Description("set, move: one dimension; lock, unlock, delete: the dimensions. Index, handle or name from list.")] string[]? dimensions = null,
        [Description("set: the new value in mm (degrees for an angle).")] double? value = null,
        [Description("set: which end of the dimension moves: measure, origin, or symmetric (both, half each).")] PmiDirection direction = PmiDirection.Measure,
        [Description("set: true leaves the dimension locked, false unlocked; default: as it was.")] bool? locked = null,
        [Description("set_display: show the PMI dimensions.")] bool? showDimensions = null,
        [Description("set_display: show the PMI annotations.")] bool? showAnnotations = null,
        [Description("copy: the feature whose sketch dimensions are copied.")] string? feature = null,
        [Description("copy: which of them to copy.")] PmiCopyKind kind = PmiCopyKind.All,
        [Description("size: true = text in screen pixels, false = at model scale.")] bool? pixelMode = null,
        [Description("size: the text height in pixels (pixel mode), 1-200.")] int? pixelSize = null,
        [Description("plane: '1'-'3' or a reference plane handle; omitted = unlock the plane. dimension: the plane it is read in (default: the locked PMI plane).")] string? plane = null,
        [Description("axis: a straight edge handle (se_geometry edges); omitted = clear the axis.")] string? edge = null,
        [Description("dimension: the kind of dimension.")] PmiDimensionType? type = null,
        [Description("dimension: model points [x1, y1, z1, ...] in mm on what it measures. linear: two vertices, or one point on a straight edge (its length); diameter, radius: a point on a circular edge; angle: a point on each of two straight edges.")] double[]? points = null,
        [Description("dimension, move: mm the dimension line stands off what it measures, along its plane's normal (either sign); dimension default 0.")] double? distance = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        var spec = new PmiSpec(action, dimensions, value, direction, locked, showDimensions, showAnnotations, feature, kind, plane, edge, pixelMode, pixelSize,
            points, type, distance);
        return runner.RunAsync("se_pmi", Snake(action), c => PmiService.Run(c, document, spec), cancellationToken);
    }
}
