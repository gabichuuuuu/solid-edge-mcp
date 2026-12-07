// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Styles of a document: the Styles dialog of drafts and the view and face styles of 3D documents.</summary>
[McpServerToolType]
public sealed class StyleTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_styles", Title = "Document styles", Destructive = true, OpenWorld = false)]
    [Description("""
        Styles of a document, as in its Styles dialog. types (the style types the document has, how many and the active one) |
        list | get (every property and its value) | set (returns the previous value) | activate (the style new elements take; for view, the style of the window) | add | remove (not the active one) | import (from another open document) |
        lights (the 8 lights of a view style: colour, intensity and direction [theta, phi] in degrees) | set_light.
        Types: drafts have dimension, text, character, line, fill, hatch, dash, drawing_view, table and frame; parts, sheet metal and assemblies have view and face.
        Values are in API units: lengths in metres (a 3.5 mm text height is 0.0035), angles in radians; colours '#RRGGBB'; enumerations by name or its end (e.g. 'gradient').
        Styles are saved with the document and every element that uses one changes with it: change the person's styles only when asked.
        Example: {"action":"set","type":"dimension","name":"ISO","property":"Height","value":0.005}.
        """)]
    public Task<CallToolResult> Styles(
        StyleAction action,
        [Description("Style type; not needed for types, lights and set_light.")] StyleType? type = null,
        [Description("Style name as listed. lights, set_light: a view style.")] string? name = null,
        [Description("set: property name as given by get.")] string? property = null,
        [Description("set: new value (number in API units, text, true/false, '#RRGGBB', enumeration name).")] JsonElement? value = null,
        [Description("add: style to copy; default the active one.")] string? basedOn = null,
        [Description("import: handle of the open document to copy the styles from.")] string? from = null,
        [Description("import: overwrite the styles that have the same name.")] bool replace = false,
        [Description("list: text contained in the name.")] string? filter = null,
        [Description("set_light: light number 1-8.")] int? light = null,
        [Description("set_light: colour '#RRGGBB'.")] string? color = null,
        [Description("set_light: grey light 0-1 (instead of color).")] double? intensity = null,
        [Description("set_light: [theta, phi] in degrees.")] double[]? direction = null,
        string? document = null,
        int offset = 0,
        [Description("list: maximum number of styles.")] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_styles";
        string actionName = Snake(action);
        StyleType Type() => ToolRunner.RequireValue(type, "type", actionName);
        string Name() => ToolRunner.Require(name, "name", actionName);
        return action switch
        {
            StyleAction.Types => runner.RunAsync(tool, actionName, c => StyleService.Types(c, document), cancellationToken),
            StyleAction.List => runner.RunAsync(tool, actionName, c => StyleService.List(c, document, Type(), filter, offset, limit), cancellationToken),
            StyleAction.Get => runner.RunAsync(tool, actionName, c => StyleService.Get(c, document, Type(), Name()), cancellationToken),
            StyleAction.Set => runner.RunAsync(tool, actionName, c => StyleService.Set(c, document, Type(), Name(),
                ToolRunner.Require(property, "property", actionName), ToolRunner.RequireValue(value, "value", actionName)), cancellationToken),
            StyleAction.Activate => runner.RunAsync(tool, actionName, c => StyleService.Activate(c, document, Type(), Name()), cancellationToken),
            StyleAction.Add => runner.RunAsync(tool, actionName, c => StyleService.Add(c, document, Type(), Name(), basedOn), cancellationToken),
            StyleAction.Remove => runner.RunAsync(tool, actionName, c => StyleService.Remove(c, document, Type(), Name()), cancellationToken),
            StyleAction.Import => runner.RunAsync(tool, actionName, c => StyleService.Import(c, document, Type(),
                ToolRunner.Require(from, "from", actionName), replace), cancellationToken),
            StyleAction.Lights => runner.RunAsync(tool, actionName, c => StyleService.Lights(c, document, Name()), cancellationToken),
            StyleAction.SetLight => runner.RunAsync(tool, actionName, c => StyleService.SetLight(c, document, Name(),
                ToolRunner.RequireValue(light, "light", actionName), color, intensity, direction), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
