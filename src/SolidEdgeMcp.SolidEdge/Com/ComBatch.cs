// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Session;

namespace SolidEdgeMcp.SolidEdge.Com;

/// <summary>
/// <c>se_com_batch</c>: several generic steps (get, set, invoke, items) in one call and one trip to the STA thread. A step
/// names an earlier result with <c>$id</c> / <c>$index</c> / <c>$id.path</c>, so a chain such as Models, Item(1), Body, Volume
/// needs one model turn. Validation, references and the run loop work on JSON and a step runner: no COM until
/// <see cref="Run(SeContext, IReadOnlyList{ComBatchStep}, bool, TimeSpan, CancellationToken)"/>.
/// </summary>
public static partial class ComBatch
{
    public const int MaxSteps = 50;

    private const int MaxLoggedAction = 80;

    /// <summary>A parsed <c>$id.path</c>: the step it names and the fields to follow in that step's result.</summary>
    public readonly record struct Reference(int Step, string[] Path);

    /// <summary>The members of the steps joined (<c>Models,Item,Body,Volume</c>), for the log; tolerates invalid steps.</summary>
    public static string LogAction(IReadOnlyList<ComBatchStep?>? steps)
    {
        if (steps is null || steps.Count == 0)
        {
            return "batch";
        }

        string text = string.Join(',', steps.Select(s => s is null ? "?" : s.Member ?? s.Method ?? s.Op.ToString().ToLowerInvariant()));
        return text.Length <= MaxLoggedAction ? text : text[..(MaxLoggedAction - 3)] + "...";
    }

    /// <summary>Time for the whole batch: the policy's operation time, or more for a long batch (5 s a step, up to 10 minutes).</summary>
    public static TimeSpan Timeout(TimeSpan operation, int steps)
    {
        TimeSpan cap = operation > TimeSpan.FromMinutes(10) ? operation : TimeSpan.FromMinutes(10);
        TimeSpan scaled = TimeSpan.FromSeconds(5.0 * steps);
        return scaled > operation ? (scaled < cap ? scaled : cap) : operation;
    }

    /// <summary>
    /// Checks every step before the first runs: the shape of each one, the ids and the references (only to earlier steps).
    /// Errors name <c>steps[i]</c>.
    /// </summary>
    public static ComBatchStep[] Validate(IReadOnlyList<ComBatchStep?>? steps)
    {
        if (steps is null || steps.Count == 0)
        {
            throw ToolException.InvalidArgument("'steps' needs at least one step.",
                "Pass objects such as {\"op\":\"get\",\"target\":\"active_document\",\"member\":\"Models\",\"id\":\"m\"}.");
        }

        if (steps.Count > MaxSteps)
        {
            throw ToolException.InvalidArgument($"'steps' has {steps.Count} steps; a batch runs at most {MaxSteps}.",
                "Split it into several se_com_batch calls.");
        }

        var valid = new ComBatchStep[steps.Count];
        var ids = new string?[steps.Count];
        for (int i = 0; i < steps.Count; i++)
        {
            ComBatchStep step = steps[i] ?? throw ToolException.InvalidArgument($"steps[{i}] is null.");
            CheckShape(step, $"steps[{i}]");
            if (step.Id is not null)
            {
                if (!IdPattern().IsMatch(step.Id))
                {
                    throw ToolException.InvalidArgument($"steps[{i}].id '{step.Id}' is not valid.",
                        "Use letters, digits and underscores, starting with a letter or underscore (a number is a step index).");
                }

                if (Array.IndexOf(ids, step.Id) >= 0)
                {
                    throw ToolException.InvalidArgument($"steps[{i}].id '{step.Id}' is already used by an earlier step.");
                }

                ids[i] = step.Id;
            }

            valid[i] = step;
        }

        for (int i = 0; i < valid.Length; i++)
        {
            ComBatchStep step = valid[i];
            int current = i;
            if (IsReference(step.Target))
            {
                ParseReference(step.Target, current, ids, $"steps[{i}].target");
            }

            foreach ((string field, JsonElement json) in Documents(step))
            {
                Substitute(json, text =>
                {
                    ParseReference(text, current, ids, $"steps[{current}].{field}");
                    return text;
                });
            }
        }

        return valid;
    }

    private static void CheckShape(ComBatchStep step, string where)
    {
        if (string.IsNullOrWhiteSpace(step.Target))
        {
            throw ToolException.InvalidArgument($"{where} needs a 'target': a handle, 'app', 'active_document' or a '$' reference.");
        }

        string op = step.Op.ToString().ToLowerInvariant();
        bool member = !string.IsNullOrWhiteSpace(step.Member);
        bool method = !string.IsNullOrWhiteSpace(step.Method);
        bool arguments = Present(step.Arguments);
        bool value = Present(step.Value);
        bool index = Present(step.Index);
        bool offset = step.Offset is not null;
        bool limit = step.Limit is not null;
        switch (step.Op)
        {
            case ComBatchOp.Get:
            case ComBatchOp.Set:
                if (!member)
                {
                    throw ToolException.InvalidArgument($"{where} ({op}) needs 'member'.", "Name the property to read or write.");
                }

                if (step.Op == ComBatchOp.Get && value)
                {
                    throw Foreign(where, op, "value", "set");
                }

                if (step.Op == ComBatchOp.Set && !value)
                {
                    throw ToolException.InvalidArgument($"{where} (set) needs a 'value' that is not null.", "To set Nothing, pass {\"handle\":null}.");
                }

                if (method || arguments || offset || limit)
                {
                    throw Foreign(where, op, method ? "method" : arguments ? "arguments" : offset ? "offset" : "limit",
                        method || arguments ? "invoke" : "items");
                }

                break;
            case ComBatchOp.Invoke:
                if (!method)
                {
                    throw ToolException.InvalidArgument($"{where} (invoke) needs 'method'.", "Name the method to call.");
                }

                if (member || value || index || offset || limit)
                {
                    throw Foreign(where, op, member ? "member" : value ? "value" : index ? "index" : offset ? "offset" : "limit",
                        member ? "get, set and items" : value ? "set" : index ? "get and set" : "items");
                }

                break;
            default:
                if (method || arguments || value || index)
                {
                    throw Foreign(where, op, method ? "method" : arguments ? "arguments" : value ? "value" : "index",
                        method || arguments ? "invoke" : value ? "set" : "get and set");
                }

                break;
        }
    }

    /// <summary>An absent field: not given, or null (the generic layer reads both as no arguments).</summary>
    private static bool Present(JsonElement? field) => field is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) };

    private static ToolException Foreign(string where, string op, string field, string applies) =>
        ToolException.InvalidArgument($"{where} ({op}) does not take '{field}'; it belongs to {applies}.");

    private static IEnumerable<(string Field, JsonElement Json)> Documents(ComBatchStep step)
    {
        foreach ((string field, JsonElement? json) in new[] { ("arguments", step.Arguments), ("value", step.Value), ("index", step.Index) })
        {
            if (json is { } present)
            {
                yield return (field, present);
            }
        }
    }

    private static bool IsReference(string text) => text.StartsWith('$');

    /// <summary>
    /// Parses <c>$id</c>, <c>$index</c> (0-based) or either followed by <c>.path</c> and checks that it names an earlier step.
    /// </summary>
    public static Reference ParseReference(string text, int current, IReadOnlyList<string?> ids, string where)
    {
        string body = text.Length > 0 && text[0] == '$' ? text[1..] : text;
        int dot = body.IndexOf('.', StringComparison.Ordinal);
        string head = dot < 0 ? body : body[..dot];
        string[] path = dot < 0 ? [] : body[(dot + 1)..].Split('.');
        if (head.Length == 0 || path.Any(segment => segment.Length == 0))
        {
            throw ToolException.InvalidArgument($"{where}: '{text}' is not a reference.",
                "Write '$id', '$index' or '$id.path', e.g. '$0.value.handle'.");
        }

        int step;
        if (head.All(char.IsAsciiDigit))
        {
            if (!int.TryParse(head, NumberStyles.None, CultureInfo.InvariantCulture, out step))
            {
                throw ToolException.InvalidArgument($"{where}: '{text}' names a step that does not exist.");
            }
        }
        else
        {
            step = -1;
            for (int i = 0; i < ids.Count && step < 0; i++)
            {
                if (ids[i] == head)
                {
                    step = i;
                }
            }

            if (step < 0)
            {
                string known = string.Join(", ", ids.Where(id => id is not null));
                throw ToolException.InvalidArgument($"{where}: '{text}' names no step; the ids are: {(known.Length == 0 ? "none" : known)}.",
                    "Give the earlier step an 'id'.");
            }
        }

        if (step >= current)
        {
            throw ToolException.InvalidArgument(
                $"{where}: '{text}' names step {step}, which is not before this one.",
                "A step can only use the result of an earlier step.");
        }

        return new Reference(step, path);
    }

    /// <summary>
    /// Follows <paramref name="path"/> in a step result: property names (case-insensitive) and 0-based array positions.
    /// Null with the part that failed.
    /// </summary>
    public static JsonElement? ResolvePath(JsonElement root, IReadOnlyList<string> path, out string? failedAt)
    {
        JsonElement current = root;
        for (int i = 0; i < path.Count; i++)
        {
            string segment = path[i];
            if (current.ValueKind == JsonValueKind.Object)
            {
                JsonElement? found = null;
                foreach (JsonProperty property in current.EnumerateObject())
                {
                    if (string.Equals(property.Name, segment, StringComparison.OrdinalIgnoreCase))
                    {
                        found = property.Value;
                        break;
                    }
                }

                if (found is null)
                {
                    failedAt = string.Join('.', path.Take(i + 1));
                    return null;
                }

                current = found.Value;
            }
            else if (current.ValueKind == JsonValueKind.Array
                && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int position) && position < current.GetArrayLength())
            {
                current = current[position];
            }
            else
            {
                failedAt = string.Join('.', path.Take(i + 1));
                return null;
            }
        }

        failedAt = null;
        return current;
    }

    /// <summary>
    /// Replaces every <c>{"handle":"$..."}</c> object inside <paramref name="element"/> with the handle that
    /// <paramref name="resolve"/> gives for the reference text. Returns the same element when there is none.
    /// </summary>
    public static JsonElement Substitute(JsonElement element, Func<string, string> resolve)
    {
        if (element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            return element;
        }

        JsonNode? root = JsonNode.Parse(element.GetRawText());
        bool changed = false;
        Walk(root);
        return changed ? JsonSerializer.SerializeToElement(root) : element;

        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (JsonNode? child in obj.Select(property => property.Value).ToList())
                    {
                        Walk(child);
                    }

                    if (obj["handle"] is JsonValue value && value.TryGetValue(out string? text) && IsReference(text))
                    {
                        obj["handle"] = resolve(text);
                        changed = true;
                    }

                    break;
                case JsonArray array:
                    foreach (JsonNode? child in array.ToList())
                    {
                        Walk(child);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Runs the validated steps on the STA thread. Each step is one call of the generic layer; Solid Edge going away and
    /// its internal faults are not caught here, so <c>SolidEdgeSession</c> resets the session as for a single call.
    /// </summary>
    public static Dictionary<string, object?> Run(SeContext context, IReadOnlyList<ComBatchStep> steps, bool stopOnError, TimeSpan timeout,
        JsonSerializerOptions json, CancellationToken cancellationToken, Func<bool>? abandoned = null) =>
        Run(steps, stopOnError, timeout, json, cancellationToken, (index, step) => Execute(context, index, step), abandoned);

    /// <summary>
    /// The run loop: resolves the references of each step against the results so far, runs it with <paramref name="execute"/>
    /// (which returns what the single tool would return) and shapes the result. Only <see cref="ToolException"/> is a step
    /// failure; anything else ends the batch. <paramref name="abandoned"/> tells that the caller already gave up (the
    /// dispatcher's time limit counts from the queueing, so it can end before <paramref name="timeout"/> counted from the start).
    /// </summary>
    public static Dictionary<string, object?> Run(IReadOnlyList<ComBatchStep> steps, bool stopOnError, TimeSpan timeout,
        JsonSerializerOptions json, CancellationToken cancellationToken, Func<int, ComBatchStep, object?> execute, Func<bool>? abandoned = null)
    {
        string?[] ids = [.. steps.Select(s => s.Id)];
        var results = new JsonElement?[steps.Count];
        var entries = new List<Dictionary<string, object?>>();
        Dictionary<string, object?>? failed = null;
        int completed = 0;
        int notRun = 0;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < steps.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (clock.Elapsed >= timeout || abandoned?.Invoke() == true)
            {
                // The caller gave up at this point; what is left must not run in Solid Edge unattended.
                failed ??= Failure(i, ids[i], "timeout", $"The batch ran out of its time ({timeout.TotalSeconds:F0} s) or the server stopped waiting for it before this step.", "Check what the earlier steps changed, then run the remaining steps in another call.");
                notRun = steps.Count - i;
                break;
            }

            try
            {
                ComBatchStep step = Resolve(steps[i], i, ids, results);
                JsonElement element = JsonSerializer.SerializeToElement(execute(i, step) ?? new { }, json);
                results[i] = element;
                entries.Add(Entry(i, ids[i], element));
                completed++;
            }
            catch (ToolException ex)
            {
                failed ??= Failure(i, ids[i], ex.Code, ex.Message, ex.NextStep);
                bool stop = stopOnError || ex.Code is "solid_edge_busy" or "dialog_open" or "timeout";
                if (stop)
                {
                    notRun = steps.Count - i - 1;
                    break;
                }

                entries.Add(Entry(i, ids[i], JsonSerializer.SerializeToElement(new { error = ex.ToClientMessage() }, json)));
            }
        }

        var outcome = new Dictionary<string, object?>
        {
            ["ok"] = failed is null,
            ["completed"] = completed,
            ["results"] = entries,
        };
        if (failed is not null)
        {
            outcome["failed"] = failed;
        }

        if (notRun > 0)
        {
            outcome["notRun"] = notRun;
        }

        return outcome;
    }

    /// <summary>The failing step of an outcome as one log line, or <c>null</c> when the batch succeeded.</summary>
    public static string? DescribeFailure(IReadOnlyDictionary<string, object?> outcome)
    {
        if (outcome.GetValueOrDefault("failed") is not Dictionary<string, object?> failed)
        {
            return null;
        }

        string where = failed.GetValueOrDefault("id") is string id ? $"{failed["step"]} ({id})" : $"{failed["step"]}";
        string notRun = outcome.GetValueOrDefault("notRun") is int count ? $", {count} not run" : "";
        return $"step {where} failed: {failed["code"]} {failed["message"]} ({outcome["completed"]} completed{notRun})";
    }

    private static Dictionary<string, object?> Entry(int step, string? id, JsonElement result)
    {
        var entry = new Dictionary<string, object?> { ["step"] = step };
        if (id is not null)
        {
            entry["id"] = id;
        }

        if (result.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in result.EnumerateObject())
            {
                entry[property.Name] = property.Value;
            }
        }

        return entry;
    }

    private static Dictionary<string, object?> Failure(int step, string? id, string code, string message, string? nextStep)
    {
        var failure = new Dictionary<string, object?> { ["step"] = step };
        if (id is not null)
        {
            failure["id"] = id;
        }

        failure["code"] = code;
        failure["message"] = message;
        if (nextStep is not null)
        {
            failure["nextStep"] = nextStep;
        }

        return failure;
    }

    /// <summary>The step with its references replaced by the handles they point at.</summary>
    private static ComBatchStep Resolve(ComBatchStep step, int index, string?[] ids, JsonElement?[] results)
    {
        string target = IsReference(step.Target) ? Handle(step.Target, $"steps[{index}].target") : step.Target;
        return step with
        {
            Target = target,
            Arguments = Replace(step.Arguments, "arguments"),
            Value = Replace(step.Value, "value"),
            Index = Replace(step.Index, "index"),
        };

        JsonElement? Replace(JsonElement? json, string field) =>
            json is { } present ? Substitute(present, text => Handle(text, $"steps[{index}].{field}")) : null;

        string Handle(string text, string where)
        {
            Reference reference = ParseReference(text, index, ids, where);
            JsonElement root = results[reference.Step] ?? throw ToolException.InvalidArgument(
                $"{where}: '{text}' uses step {reference.Step}, which failed or did not run.");
            JsonElement? found = reference.Path.Length == 0 ? OnlyObject(root) : ResolvePath(root, reference.Path, out _);
            if (found is null)
            {
                throw ToolException.InvalidArgument(
                    $"{where}: '{text}' finds nothing in the result of step {reference.Step}, which is {Shorten(root.GetRawText())}.",
                    reference.Path.Length == 0
                        ? "Use '$id.path' with the field that holds the handle, e.g. '$0.items.0.value.handle'."
                        : "Follow the fields of that result: get and set give 'value', invoke gives 'result' and 'outputs', items gives 'items'.");
            }

            string? handle = found.Value.ValueKind == JsonValueKind.String ? found.Value.GetString() : null;
            return handle is not null && HandlePattern().IsMatch(handle)
                ? handle
                : throw ToolException.InvalidArgument($"{where}: '{text}' is {Shorten(found.Value.GetRawText())}, not a handle.",
                    "Point the reference at a 'handle' field, e.g. '$0.value.handle'.");
        }
    }

    /// <summary>The handle of a result that is a single object: the <c>value</c> of get and set, the <c>result</c> of invoke.</summary>
    private static JsonElement? OnlyObject(JsonElement result)
    {
        foreach (string name in new[] { "value", "result" })
        {
            if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("handle", out JsonElement handle))
            {
                return handle;
            }
        }

        return null;
    }

    private static string Shorten(string text) => text.Length <= 160 ? text : text[..160] + "...";

    /// <summary>
    /// Errors that must not become a step failure: the operation was cancelled, Solid Edge is gone, or it raised an internal
    /// fault (it may be unstable; the session reports it and the person decides to restart).
    /// </summary>
    public static bool IsFatal(Exception ex) =>
        ex is OperationCanceledException
        || ComErrors.IsGone(ex)
        || ComErrors.Unwrap(ex) is COMException { HResult: ComErrors.RpcEServerFault };

    private static object? Execute(SeContext context, int index, ComBatchStep step)
    {
        string name = step.Member ?? step.Method ?? "";
        JsonElement? indexArguments = Present(step.Index) ? step.Index : null;
        try
        {
            return step.Op switch
            {
                ComBatchOp.Get => new { value = GenericCom.Get(context, step.Target, name, indexArguments) },
                ComBatchOp.Set => new { value = GenericCom.Set(context, step.Target, name, step.Value!.Value, indexArguments) },
                ComBatchOp.Invoke => GenericCom.Invoke(context, step.Target, name, Present(step.Arguments) ? step.Arguments : null),
                _ => GenericCom.Items(context, step.Target, step.Member, step.Offset ?? 0, step.Limit ?? 100),
            };
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            string operation = $"steps[{index}] se_com_{step.Op.ToString().ToLowerInvariant()} {name}".TrimEnd();
            if (ComErrors.IsObjectRemoved(ex))
            {
                throw ComErrors.ObjectGone(ex, operation);
            }

            if (ComErrors.Translate(ex, operation) is ToolException translated)
            {
                throw translated;
            }

            throw;
        }
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^([a-z0-9_]+:\d+|app|active_document)$", RegexOptions.CultureInvariant)]
    private static partial Regex HandlePattern();
}
