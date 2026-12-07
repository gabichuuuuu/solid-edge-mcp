// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>One criterion of a component query.</summary>
public sealed record ComponentCriterionArgument(
    [property: JsonRequired, Description("name is the occurrence name (e.g. 'bolt.par:2'); the others are properties of the component file. status: value available, in_work, in_review, released, baselined or obsolete, with condition is or is_not.")]
    ComponentProperty Property,
    [property: JsonRequired, Description("Text to compare.")] string Value,
    [property: Description("contains ignores case.")] ComponentCondition Condition = ComponentCondition.Contains,
    [property: Description("custom: the custom property name, e.g. 'Supplier'.")] string? Custom = null);

/// <summary>Component groups, queries and zones of an assembly (the PathFinder groups and Select Tools).</summary>
[McpServerToolType]
public sealed class ComponentTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_component_group", Title = "Component groups", Destructive = true, OpenWorld = false)]
    [Description("""
        Component groups of an assembly (the groups of PathFinder), saved with the assembly.
        list (groups with their components, nested groups and packed state) | create (name optional, default 'Assembly Group_N') | add | remove (an emptied group stays until ungrouped) | rename |
        show | hide (a group's components) | ungroup (removes the group and keeps the components) |
        pack (groups every ungrouped occurrence of the same file as '<file> (xN)') | unpack (a group made by pack) |
        delete (withComponents=true: Solid Edge deletes the group AND its components; ungroup keeps them).
        A component belongs to one group: components already in a group are refused (remove them or ungroup first).
        Example: {"action":"create","occurrences":["occurrence:2","occurrence:3"],"name":"Fasteners"}.
        """)]
    public Task<CallToolResult> ComponentGroup(
        ComponentGroupAction action,
        [Description("Group name or handle from list (add, remove, rename, show, hide, ungroup, unpack, delete).")] string? group = null,
        [Description("create, add, remove: top-level occurrence handles (se_assembly list).")] string[]? occurrences = null,
        [Description("pack: an occurrence of the file whose occurrences are packed.")] string? occurrence = null,
        [Description("create: name of the new group (optional); rename: the new name.")] string? name = null,
        [Description("delete: true to confirm that the components are deleted with the group.")] bool withComponents = false,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_component_group";
        string act = Snake(action);
        return action switch
        {
            ComponentGroupAction.List => runner.RunAsync(tool, act, c => ComponentGroupService.List(c, document), cancellationToken),
            ComponentGroupAction.Create => runner.RunAsync(tool, act, c => ComponentGroupService.Create(c, document, occurrences, name), cancellationToken),
            ComponentGroupAction.Add => runner.RunAsync(tool, act, c => ComponentGroupService.Add(c, document, group, occurrences), cancellationToken),
            ComponentGroupAction.Remove => runner.RunAsync(tool, act, c => ComponentGroupService.Remove(c, document, group, occurrences), cancellationToken),
            ComponentGroupAction.Rename => runner.RunAsync(tool, act, c => ComponentGroupService.Rename(c, document, group, name), cancellationToken),
            ComponentGroupAction.Show => runner.RunAsync(tool, act, c => ComponentGroupService.SetVisible(c, document, group, true), cancellationToken),
            ComponentGroupAction.Hide => runner.RunAsync(tool, act, c => ComponentGroupService.SetVisible(c, document, group, false), cancellationToken),
            ComponentGroupAction.Ungroup => runner.RunAsync(tool, act, c => ComponentGroupService.Ungroup(c, document, group), cancellationToken),
            ComponentGroupAction.Pack => runner.RunAsync(tool, act, c => ComponentGroupService.Pack(c, occurrence), cancellationToken),
            ComponentGroupAction.Unpack => runner.RunAsync(tool, act, c => ComponentGroupService.Unpack(c, document, group), cancellationToken),
            ComponentGroupAction.Delete => runner.RunAsync(tool, act, c => ComponentGroupService.Delete(c, document, group, withComponents), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }

    [McpServerTool(Name = "se_component_query", Title = "Component queries and zones", Destructive = true, OpenWorld = false)]
    [Description("""
        Finds the components of an assembly as the Select Tools of PathFinder do; saved queries and zones are kept in the assembly.
        find (criteria, all of which must hold) | zone (the components inside a box in mm) | run (a saved query or zone) | list (saved queries and zones) | rename | delete.
        find and zone with 'name' save the query or zone in the assembly (kept when it is saved); without it nothing is kept.
        The matches are left selected (se_selection get) and listed: top-level components with their occurrence handle, parts inside subassemblies with their path ('frame.asm:1/bolt.par:2') and the top-level occurrence that holds them.
        File properties are those of each component's file (se_properties, se_material).
        Example: {"action":"find","criteria":[{"property":"material","condition":"is","value":"Steel"}],"display":"show_only"}.
        """)]
    public Task<CallToolResult> ComponentQuery(
        ComponentQueryAction action,
        [Description("find: the criteria (objects with property, condition, value and custom).")] ComponentCriterionArgument[]? criteria = null,
        [Description("find: components searched: all | shown | hidden | selected (the current selection).")] ComponentScope scope = ComponentScope.All,
        [Description("find: also search the parts inside subassemblies.")] bool subassemblies = true,
        [Description("zone: two opposite corners [x1,y1,z1, x2,y2,z2] in mm, assembly coordinates.")] double[]? box = null,
        [Description("zone: also the components partly inside the box, not only those fully inside.")] bool overlap = false,
        [Description("find/zone: save under this name; run, rename, delete: the saved query or zone.")] string? name = null,
        [Description("rename: the new name.")] string? newName = null,
        [Description("select | show_only (the matches, a matched subassembly whole; hides every other component, also inside subassemblies) | hide | show. Lists the components whose visibility changed and undoes them if Solid Edge refuses one.")] ComponentDisplay display = ComponentDisplay.Select,
        [Description("Maximum number of matches listed.")] int limit = 100,
        string? document = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_component_query";
        string act = Snake(action);
        return action switch
        {
            ComponentQueryAction.Find => runner.RunAsync(tool, act, c => ComponentQueryService.Find(c, document,
                criteria?.Select(k => new ComponentCriterion(k.Property, k.Condition, k.Value, k.Custom)).ToArray(),
                scope, subassemblies, name, display, limit), cancellationToken),
            ComponentQueryAction.Zone => runner.RunAsync(tool, act, c => ComponentQueryService.Zone(c, document, box, overlap, name, display, limit), cancellationToken),
            ComponentQueryAction.Run => runner.RunAsync(tool, act, c => ComponentQueryService.Run(c, document, name, display, limit), cancellationToken),
            ComponentQueryAction.List => runner.RunAsync(tool, act, c => ComponentQueryService.List(c, document), cancellationToken),
            ComponentQueryAction.Rename => runner.RunAsync(tool, act, c => ComponentQueryService.Rename(c, document, name, newName), cancellationToken),
            ComponentQueryAction.Delete => runner.RunAsync(tool, act, c => ComponentQueryService.Delete(c, document, name), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
