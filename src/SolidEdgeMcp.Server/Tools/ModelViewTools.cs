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

/// <summary>PMI model views of parts, sheet metal and assemblies.</summary>
[McpServerToolType]
public sealed class ModelViewTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_model_view", Title = "PMI model views", Destructive = true, OpenWorld = false)]
    [Description("""
        PMI model views of a part, sheet metal or assembly: a named orientation with a render mode and the section views, PMI dimensions and annotations it shows. Drawings place them (se_drawing base_view modelView) and se_publish pdf3d modelViews puts them all in a 3D PDF.
        list (name, render, pdf, section captions, dimension and annotation counts) | add (orientation, or omit it for the window's current orientation, which needs 'name'; replace) | set (name, render, pdf) | include, exclude (items; the counts are read back) | apply (the window shows the view) | update (the view takes the window's current orientation, Update Model View) | delete.
        Example: {"action":"include","view":"Cut","items":["sectionview:7"]}.
        """)]
    public Task<CallToolResult> ModelView(
        ModelViewAction action,
        [Description("set, include, exclude, apply, update, delete: model view handle or name.")] string? view = null,
        [Description("add: standard orientation; omitted = the current orientation of the window (needs 'name').")] ModelViewOrientation? orientation = null,
        [Description("add, set: how the view is drawn (default shaded_with_visible_edges).")] ModelViewRender? render = null,
        [Description("add, set: name of the view.")] string? name = null,
        [Description("add: replace the view that has this orientation already.")] bool replace = false,
        [Description("set: the view's 3D PDF flag (as in Solid Edge; se_publish takes every model view whatever the flag).")] bool? pdf = null,
        [Description("include, exclude: section view handles (se_section_view) or PMI dimension and annotation handles (se_pmi).")] string[]? items = null,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_model_view";
        string act = Snake(action);
        return action switch
        {
            ModelViewAction.List => runner.RunAsync(tool, act, c => ModelViewService.List(c, document), cancellationToken),
            ModelViewAction.Add => runner.RunAsync(tool, act, c => ModelViewService.Add(c, document, orientation, name, render, replace), cancellationToken),
            ModelViewAction.Set => runner.RunAsync(tool, act, c => ModelViewService.Set(c, document, view, name, render, pdf), cancellationToken),
            ModelViewAction.Include => runner.RunAsync(tool, act, c => ModelViewService.Items(c, document, view, items, true), cancellationToken),
            ModelViewAction.Exclude => runner.RunAsync(tool, act, c => ModelViewService.Items(c, document, view, items, false), cancellationToken),
            ModelViewAction.Apply => runner.RunAsync(tool, act, c => ModelViewService.Apply(c, document, view), cancellationToken),
            ModelViewAction.Update => runner.RunAsync(tool, act, c => ModelViewService.Update(c, document, view), cancellationToken),
            ModelViewAction.Delete => runner.RunAsync(tool, act, c => ModelViewService.Delete(c, document, view), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
