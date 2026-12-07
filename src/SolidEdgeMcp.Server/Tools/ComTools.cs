// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Com;

namespace SolidEdgeMcp.Server.Tools;

/// <summary>
/// Generic layer: any object, property or method of the Solid Edge API. API units
/// (metres and radians). File paths go through the allowed folders.
/// </summary>
[McpServerToolType]
public sealed class ComTools(ToolRunner runner)
{
    private const string TargetDescription = "A handle (e.g. 'feature:7'), 'app' (Application) or 'active_document'.";

    [McpServerTool(Name = "se_com_describe", Title = "Describe API object", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the properties and methods (with parameter types) of a Solid Edge API object, or of an interface by full name (e.g. 'SolidEdgePart.Model'). Use it before se_com_get/set/invoke. P = property ({rw} read/write, {r} read-only), M = method. API units: metres and radians; collections start at 1.")]
    public Task<CallToolResult> Describe(
        [Description(TargetDescription + " Omit when 'type' is given.")] string? target = null,
        [Description("Interface full name instead of an object, e.g. 'SolidEdgePart.ExtrudedProtrusions'.")] string? type = null,
        [Description("Only members whose name contains this text.")] string? filter = null,
        int offset = 0,
        int limit = 200,
        CancellationToken cancellationToken = default)
    {
        if (target is null && type is not null)
        {
            return runner.RunLocalAsync("se_com_describe", "describe", () => Task.FromResult<object?>(
                GenericCom.Describe(null, null, type, filter, offset, Math.Min(limit, 2000))));
        }

        return runner.RunAsync("se_com_describe", "describe", c => GenericCom.Describe(c, target, type, filter, offset, limit), cancellationToken);
    }

    [McpServerTool(Name = "se_com_get", Title = "Read API property", ReadOnly = true, OpenWorld = false)]
    [Description("Reads a property (or calls a parameterless getter) of a Solid Edge API object. Objects come back as handles. Example: {\"target\":\"active_document\",\"member\":\"Models\"}.")]
    public Task<CallToolResult> Get(
        [Description(TargetDescription)] string target,
        [Description("Property name.")] string member,
        [Description("Index arguments for indexed properties, as a JSON array.")] JsonElement? index = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_com_get", member, c => new { value = GenericCom.Get(c, target, member, index) }, cancellationToken);

    [McpServerTool(Name = "se_com_set", Title = "Write API property", Destructive = true, OpenWorld = false)]
    [Description("Sets a property of a Solid Edge API object and returns the new value. API units (metres, radians). Pass objects as {\"handle\":\"...\"}.")]
    public Task<CallToolResult> Set(
        [Description(TargetDescription)] string target,
        [Description("Property name.")] string member,
        [Description("New value (JSON).")] JsonElement value,
        [Description("Index arguments for indexed properties, as a JSON array.")] JsonElement? index = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_com_set", member, c => new { value = GenericCom.Set(c, target, member, value, index) }, cancellationToken);

    [McpServerTool(Name = "se_com_invoke", Title = "Call API method", Destructive = true, OpenWorld = false)]
    [Description("""
        Calls any method of a Solid Edge API object with positional arguments (JSON array). API units: metres and radians; collections start at 1.
        Objects: {"handle":"..."} (also "app" or "active_document"; {"handle":null} = Nothing, a null object). Typed values when needed: {"type":"double[]","value":[0,0,0]} (also int, short, bool, string, int[], object[]). Omit or null trailing optional arguments.
        Returns the result and any ref/out arguments. File paths must be inside the allowed folders.
        Example: {"target":"refplanes:4","method":"Item","arguments":[1]}.
        """)]
    public Task<CallToolResult> Invoke(
        [Description(TargetDescription)] string target,
        [Description("Method name.")] string method,
        [Description("Positional arguments as a JSON array.")] JsonElement? arguments = null,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_com_invoke", method, c => GenericCom.Invoke(c, target, method, arguments), cancellationToken);

    [McpServerTool(Name = "se_com_batch", Title = "Run API steps", Destructive = true, OpenWorld = false)]
    [Description("""
        Runs get, set, invoke and items steps in order in one call, so a chain such as Models, Item(1), Body, Volume takes one turn. Each step has the fields and checks of se_com_get, se_com_set, se_com_invoke and se_com_items (member | method, arguments, value, index, offset, limit); API units; up to 50 steps.
        A step uses an earlier result as 'target' or as {"handle":"$..."} inside arguments, value or index: "$id" or "$0" (0-based) is that step's object result; "$id.path" follows its fields (get, set: value; invoke: result, outputs; items: items.0.value.handle).
        Example: [{"op":"get","target":"active_document","member":"Models"},{"op":"get","target":"$0","member":"Item","index":[1]}].
        Result: {ok, completed, results:[{step, id?, value | result, outputs | count, items}], failed?:{step, code, message}, notRun?}. The first failing step ends the batch and 'ok' is false; the earlier results stay. With stopOnError false, a failing step shows as {step, error}, the rest run, and a step using it fails too.
        """)]
    public Task<CallToolResult> Batch(
        [Description("Steps, run in order.")] ComBatchStep[] steps,
        [Description("Stop at the first failing step; false runs the rest.")] bool stopOnError = true,
        CancellationToken cancellationToken = default)
    {
        ComBatchStep[]? valid = null;
        TimeSpan limit = ComBatch.Timeout(runner.Session.OperationTimeout, steps?.Length ?? 0);
        return runner.RunAsync("se_com_batch", ComBatch.LogAction(steps), c =>
            {
                Dictionary<string, object?> outcome = ComBatch.Run(c, valid!, stopOnError, limit, ToolRunner.ResultJson, cancellationToken,
                    () => runner.Session.CurrentCallAbandoned);
                if (ComBatch.DescribeFailure(outcome) is { } failure)
                {
                    runner.Warn("se_com_batch", failure);
                }

                return outcome;
            },
            cancellationToken, timeout: limit, precheck: () => valid = ComBatch.Validate(steps));
    }

    [McpServerTool(Name = "se_com_items", Title = "List API collection", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the items of a Solid Edge collection (Count/Item, 1-based) with their names and handles. Optionally first reads a property that returns the collection, e.g. {\"target\":\"active_document\",\"member\":\"RefPlanes\"}.")]
    public Task<CallToolResult> Items(
        [Description(TargetDescription)] string target,
        [Description("Optional property of the target that returns the collection.")] string? member = null,
        int offset = 0,
        int limit = 100,
        CancellationToken cancellationToken = default) =>
        runner.RunAsync("se_com_items", member ?? "items", c => GenericCom.Items(c, target, member, offset, limit), cancellationToken);

    [McpServerTool(Name = "se_com_constants", Title = "API constants", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Searches the Solid Edge API enumerations by enum name or value name, e.g. 'FeaturePropertyConstants' or 'igRight'. Does not need Solid Edge.")]
    public Task<CallToolResult> Constants(
        [Description("Text contained in the enum or value name.")] string query,
        int offset = 0,
        [Description("Maximum number of values.")] int limit = 100) =>
        runner.RunLocalAsync("se_com_constants", "search", () => Task.FromResult<object?>(GenericCom.Constants(query, offset, limit)));
}
