// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>Solid Edge and document options, units and interface (windows, environments and ribbon).</summary>
[McpServerToolType]
public sealed class SettingsTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_options", Title = "Solid Edge options and units", Destructive = true, OpenWorld = false)]
    [Description("""
        Solid Edge options (every page of the Options dialog: general, save, file locations, interface, display, colours, sketching, assembly, drawing, PDF, standards, units...) and document units.
        categories (the pages, with their number of options) | list | get | set (returns the previous value) | snapshot (saves every option of the scope to a .json file) | restore (puts back every option that differs, including changes made since; run it as the snapshot was made, with or without a document open) | units (display units of the document: type, unit, precision) | set_units | format (converts between a number in tool units and the text shown, 60 -> "2.36 in").
        Application options belong to the person and persist between sessions: change them only when asked, preferably after a snapshot.
        Units only change what Solid Edge displays: the se_* tools always use mm, degrees and kg (format converts).
        Example: {"action":"set","name":"ColorTheme","value":"dark"}.
        """)]
    public Task<CallToolResult> Options(
        OptionAction action,
        [Description("application (default), document or drawing. document: options that depend on the type (part, sheet metal, assembly, draft, weldment), in SI units (m, rad, kg/m3). drawing: what a draft saves (DVProjectionAngle, drawing view defaults, grid, DVEdgeStyleName[HiddenEdge]...) and its sketching buttons (MaintainRelationships, DisplayAlignmentIndicator, DisplayRelationshipHandles, LocateBackgroundSheetGeometry, MaintainAlignmentSet).")] OptionScope scope = OptionScope.Application,
        [Description("Option name as listed (prefix such as seApplicationGlobal optional).")] string? name = null,
        [Description("set: new value (bool, number, text) of the same type as the current one; colours '#RRGGBB'; coded options such as ColorTheme also take their name (light, medium, dark, framed). Folder and file options must point into the allowed folders or the Solid Edge installation; one without a value (such as Macros) cannot be emptied again. format: a number in tool units gives the text shown; a text such as \"2.5 in\" gives its value.")] JsonElement? value = null,
        [Description("list: text contained in the option name.")] string? filter = null,
        [Description("list, application scope: category key from 'categories', e.g. save, colors, interface, file_locations.")] string? category = null,
        [Description("snapshot (optional, default in the work folder), restore: absolute path of the .json snapshot in an allowed folder.")] string? path = null,
        [Description("restore: only list what would change.")] bool dryRun = false,
        [Description("set_units, format: unit type, e.g. distance, angle, mass, area, volume (format: default distance).")] string? unitType = null,
        [Description("set_units: unit name (millimeter, inch, meter, degree, radian, kilogram...) or its numeric value.")] string? unit = null,
        [Description("set_units: precision index (distance: 0 ones, 1 tenths, 2 hundredths, 3 thousandths...).")] int? precision = null,
        string? document = null,
        int offset = 0,
        [Description("list: maximum number of options.")] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_options";
        string actionName = Snake(action);
        return action switch
        {
            OptionAction.List => runner.RunAsync(tool, actionName, c => OptionService.List(c, scope, document, filter, category, offset, limit), cancellationToken),
            OptionAction.Categories => runner.RunAsync(tool, actionName, OptionService.Categories, cancellationToken),
            OptionAction.Snapshot => runner.RunAsync(tool, actionName, c => OptionService.Snapshot(c, scope, document, path), cancellationToken),
            OptionAction.Restore => runner.RunAsync(tool, actionName, c => OptionService.Restore(c, document,
                ToolRunner.Require(path, "path", "restore"), dryRun), cancellationToken),
            OptionAction.Get => runner.RunAsync(tool, actionName, c => OptionService.Get(c, scope, document,
                ToolRunner.Require(name, "name", "get")), cancellationToken),
            OptionAction.Set => runner.RunAsync(tool, actionName, c => OptionService.Set(c, scope, document,
                ToolRunner.Require(name, "name", "set"), ToolRunner.RequireValue(value, "value", "set")), cancellationToken),
            OptionAction.Units => runner.RunAsync(tool, actionName, c => OptionService.Units(c, document), cancellationToken),
            OptionAction.SetUnits => runner.RunAsync(tool, actionName, c => OptionService.SetUnits(c, document,
                ToolRunner.Require(unitType, "unitType", "set_units"), unit, precision), cancellationToken),
            OptionAction.Format => runner.RunAsync(tool, actionName, c => OptionService.FormatUnits(c, document, unitType ?? "distance",
                ToolRunner.RequireValue(value, "value", "format")), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_ui", Title = "Solid Edge windows, environments and ribbon", Destructive = false, OpenWorld = false)]
    [Description("""
        The Solid Edge user interface. status (main window, active environment and document, automation flags) |
        windows (document windows and tabs: handle, caption, environment, document, active, state) | activate | arrange | state (normal, minimized, maximized) |
        environments (e.g. Part, SheetMetal, Assembly, Detail, Profile) |
        ribbon (tabs with their groups; with 'tab', its groups and controls with their command ids, runnable with se_command run) |
        tab (activates a ribbon tab of the active environment) |
        find (the tabs, groups and menus that have a button, with its command id for se_command run) |
        display (status bar, edge bar, full screen, start-up screen, recent files, colour theme and scheme, language, main window geometry, ribbon theme) |
        set_display (returns the previous value). Display settings belong to the person and persist: change them only when asked.
        Example: {"action":"find","query":"Hole"}.
        """)]
    public Task<CallToolResult> Ui(
        UiAction action,
        [Description("activate, state: window index (1-based), window handle or document handle; state: default the main window.")] string? window = null,
        [Description("arrange: window layout.")] ArrangeStyle? style = null,
        [Description("state: the window state to set.")] WindowStateKind? state = null,
        [Description("ribbon, find: environment name (see 'environments'); default: the active one.")] string? environment = null,
        [Description("ribbon, tab: tab name or 0-based index.")] string? tab = null,
        [Description("find: text of a button as this Solid Edge shows it, in any language or theme (any part of it, any case).")] string? query = null,
        [Description("find: maximum number of buttons.")] int limit = 50,
        [Description("set_display: status_bar, edge_bar, full_screen, startup_screen, recent_files (true/false), recent_files_count, theme (light, medium, dark, framed) or left, top, width, height (pixels, window in the normal state).")] string? name = null,
        [Description("set_display: new value (true/false, a number, or a theme name).")] JsonElement? value = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_ui";
        string actionName = Snake(action);
        return action switch
        {
            UiAction.Status => runner.RunAsync(tool, actionName, UiService.Status, cancellationToken),
            UiAction.Windows => runner.RunAsync(tool, actionName, UiService.Windows, cancellationToken),
            UiAction.Activate => runner.RunAsync(tool, actionName, c => UiService.Activate(c, ToolRunner.Require(window, "window", "activate")), cancellationToken),
            UiAction.Arrange => runner.RunAsync(tool, actionName, c => UiService.Arrange(c,
                style ?? throw ToolException.InvalidArgument("Action 'arrange' requires 'style'.")), cancellationToken),
            UiAction.State => runner.RunAsync(tool, actionName, c => UiService.SetState(c, window,
                state ?? throw ToolException.InvalidArgument("Action 'state' requires 'state'.")), cancellationToken),
            UiAction.Environments => runner.RunAsync(tool, actionName, UiService.Environments, cancellationToken),
            UiAction.Ribbon => runner.RunAsync(tool, actionName, c => UiService.Ribbon(c, environment, tab), cancellationToken),
            UiAction.Tab => runner.RunAsync(tool, actionName, c => UiService.ActivateTab(c, ToolRunner.Require(tab, "tab", "tab")), cancellationToken),
            UiAction.Find => runner.RunAsync(tool, actionName, c => UiService.FindControl(c, environment, ToolRunner.Require(query, "query", "find"), limit), cancellationToken),
            UiAction.Display => runner.RunAsync(tool, actionName, UiService.Display, cancellationToken),
            UiAction.SetDisplay => runner.RunAsync(tool, actionName, c => UiService.SetDisplay(c, ToolRunner.Require(name, "name", "set_display"),
                ToolRunner.RequireValue(value, "value", "set_display")), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
