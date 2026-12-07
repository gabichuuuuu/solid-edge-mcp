// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Runtime.InteropServices;
using System.Text.Json;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Com;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>se_com_batch without COM: step validation, references, path resolution and the run loop with a fake step runner.</summary>
public sealed class ComBatchTests
{
    private static ComBatchStep[] Steps(string json) => JsonSerializer.Deserialize<ComBatchStep[]>(json, Program.ToolJson)!;

    private static ToolException Invalid(string json)
    {
        ToolException error = Assert.Throws<ToolException>(() => ComBatch.Validate(Steps(json)));
        Assert.Equal("invalid_argument", error.Code);
        return error;
    }

    private const string Chain = """
        [{"op":"get","target":"active_document","member":"Models","id":"m"},
         {"op":"invoke","target":"$m","method":"Item","arguments":[1]},
         {"op":"get","target":"$1.result.handle","member":"Body"},
         {"op":"set","target":"$2","member":"Name","value":{"handle":"$0.value.handle"}}]
        """;

    [Fact]
    public void A_chain_of_the_four_operations_is_valid()
    {
        ComBatchStep[] steps = ComBatch.Validate(Steps(Chain));

        Assert.Equal(4, steps.Length);
        Assert.Equal(ComBatchOp.Invoke, steps[1].Op);
    }

    [Fact]
    public void Absent_and_null_fields_are_read_as_not_given()
    {
        ComBatchStep step = Assert.Single(Steps("""[{"op":"get","target":"app","member":"Version","arguments":null,"index":null}]"""));

        Assert.Null(step.Arguments);
        Assert.Null(step.Index);
        Assert.Single(ComBatch.Validate([step]));
    }

    [Theory]
    [InlineData("[]", "needs at least one step")]
    [InlineData("""[null]""", "steps[0] is null")]
    [InlineData("""[{"op":"get","target":" ","member":"A"}]""", "steps[0] needs a 'target'")]
    [InlineData("""[{"op":"get","target":"app"}]""", "steps[0] (get) needs 'member'")]
    [InlineData("""[{"op":"set","target":"app","member":"Visible"}]""", "steps[0] (set) needs a 'value'")]
    [InlineData("""[{"op":"set","target":"app","member":"Visible","value":null}]""", "steps[0] (set) needs a 'value'")]
    [InlineData("""[{"op":"invoke","target":"app"}]""", "steps[0] (invoke) needs 'method'")]
    [InlineData("""[{"op":"get","target":"app","member":"A"},{"op":"get","target":"app","member":"A","value":1}]""", "steps[1] (get) does not take 'value'")]
    [InlineData("""[{"op":"get","target":"app","member":"A","method":"B"}]""", "steps[0] (get) does not take 'method'")]
    [InlineData("""[{"op":"set","target":"app","member":"A","value":1,"limit":5}]""", "steps[0] (set) does not take 'limit'")]
    [InlineData("""[{"op":"invoke","target":"app","method":"A","member":"B"}]""", "steps[0] (invoke) does not take 'member'")]
    [InlineData("""[{"op":"invoke","target":"app","method":"A","index":[1]}]""", "steps[0] (invoke) does not take 'index'")]
    [InlineData("""[{"op":"items","target":"app","method":"A"}]""", "steps[0] (items) does not take 'method'")]
    [InlineData("""[{"op":"items","target":"app","value":1}]""", "steps[0] (items) does not take 'value'")]
    public void A_malformed_step_names_itself(string json, string expected)
    {
        Assert.Contains(expected, Invalid(json).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1", "is not valid")]
    [InlineData("a.b", "is not valid")]
    [InlineData("a-b", "is not valid")]
    [InlineData("", "is not valid")]
    public void An_id_is_a_name_and_never_a_number(string id, string expected)
    {
        string json = $$"""[{"op":"get","target":"app","member":"A","id":"{{id}}"}]""";

        Assert.Contains(expected, Invalid(json).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_repeated_id_is_refused()
    {
        string message = Invalid("""[{"op":"get","target":"app","member":"A","id":"x"},{"op":"get","target":"app","member":"B","id":"x"}]""").Message;

        Assert.Contains("steps[1].id 'x' is already used", message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_step_limit_is_enforced()
    {
        string step = """{"op":"get","target":"app","member":"Version"}""";
        string over = "[" + string.Join(",", Enumerable.Repeat(step, ComBatch.MaxSteps + 1)) + "]";
        string exact = "[" + string.Join(",", Enumerable.Repeat(step, ComBatch.MaxSteps)) + "]";

        Assert.Contains($"{ComBatch.MaxSteps + 1} steps", Invalid(over).Message, StringComparison.Ordinal);
        Assert.Equal(ComBatch.MaxSteps, ComBatch.Validate(Steps(exact)).Length);
        Assert.Throws<ToolException>(() => ComBatch.Validate(null));
    }

    [Theory]
    [InlineData("""[{"op":"get","target":"$0","member":"A"}]""", "steps[0].target: '$0' names step 0, which is not before this one")]
    [InlineData("""[{"op":"get","target":"app","member":"A"},{"op":"get","target":"$2","member":"B"},{"op":"get","target":"app","member":"C"}]""", "'$2' names step 2, which is not before")]
    [InlineData("""[{"op":"get","target":"$later","member":"A"},{"op":"get","target":"app","member":"B","id":"later"}]""", "'$later' names step 1, which is not before")]
    [InlineData("""[{"op":"get","target":"app","member":"A","id":"a"},{"op":"get","target":"$nope","member":"B"}]""", "'$nope' names no step; the ids are: a")]
    [InlineData("""[{"op":"get","target":"app","member":"A"},{"op":"get","target":"$0.","member":"B"}]""", "'$0.' is not a reference")]
    [InlineData("""[{"op":"get","target":"app","member":"A"},{"op":"get","target":"$","member":"B"}]""", "'$' is not a reference")]
    [InlineData("""[{"op":"get","target":"app","member":"A"},{"op":"invoke","target":"app","method":"B","arguments":[{"handle":"$5.result.handle"}]}]""", "steps[1].arguments: '$5.result.handle' names step 5")]
    [InlineData("""[{"op":"get","target":"app","member":"A"},{"op":"set","target":"app","member":"B","value":{"handle":"$1"}}]""", "steps[1].value: '$1' names step 1")]
    public void A_reference_names_an_earlier_step(string json, string expected)
    {
        Assert.Contains(expected, Invalid(json).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dollar_text_that_is_not_a_handle_is_left_alone()
    {
        const string json = """[{"op":"set","target":"app","member":"Title","value":"$5.00"},{"op":"invoke","target":"app","method":"A","arguments":["$7",{"type":"string","value":"$8"}]}]""";

        Assert.Equal(2, ComBatch.Validate(Steps(json)).Length);
    }

    [Fact]
    public void A_reference_has_a_step_and_a_path()
    {
        string?[] ids = ["m", null, "b"];

        ComBatch.Reference byId = ComBatch.ParseReference("$b.value.handle", 3, ids, "steps[3].target");
        ComBatch.Reference byIndex = ComBatch.ParseReference("$1", 3, ids, "steps[3].target");

        Assert.Equal(2, byId.Step);
        Assert.Equal(["value", "handle"], byId.Path);
        Assert.Equal(1, byIndex.Step);
        Assert.Empty(byIndex.Path);
    }

    [Fact]
    public void A_path_follows_names_and_array_positions()
    {
        using JsonDocument document = JsonDocument.Parse("""{"count":2,"items":[{"index":1,"value":{"handle":"face:3"}},{"index":2,"value":{"handle":"face:4"}}]}""");

        Assert.Equal("face:4", ComBatch.ResolvePath(document.RootElement, ["items", "1", "value", "handle"], out _)!.Value.GetString());
        Assert.Equal("face:3", ComBatch.ResolvePath(document.RootElement, ["Items", "0", "Value", "Handle"], out _)!.Value.GetString());
        Assert.Equal(2, ComBatch.ResolvePath(document.RootElement, ["count"], out _)!.Value.GetInt32());
    }

    [Theory]
    [InlineData("items.2", "items.2")]
    [InlineData("items.first", "items.first")]
    [InlineData("count.value", "count.value")]
    [InlineData("nothing", "nothing")]
    public void A_missing_path_reports_where_it_stops(string path, string failedAt)
    {
        using JsonDocument document = JsonDocument.Parse("""{"count":2,"items":[1,2]}""");

        Assert.Null(ComBatch.ResolvePath(document.RootElement, path.Split('.'), out string? stopped));
        Assert.Equal(failedAt, stopped);
    }

    [Fact]
    public void Handles_inside_arguments_are_replaced_at_any_depth_and_the_rest_is_kept()
    {
        using JsonDocument document = JsonDocument.Parse("""[1.50,{"handle":"$0.value.handle"},[{"handle":"$m"},{"handle":"face:2"}],{"type":"object[]","value":[{"handle":"$1"}]},"$text"]""");

        JsonElement result = ComBatch.Substitute(document.RootElement, text => "x:" + text.Length);

        Assert.Equal("""[1.50,{"handle":"x:15"},[{"handle":"x:2"},{"handle":"face:2"}],{"type":"object[]","value":[{"handle":"x:2"}]},"$text"]""", result.GetRawText());
    }

    [Fact]
    public void Arguments_without_a_reference_come_back_unchanged()
    {
        using JsonDocument document = JsonDocument.Parse("""[1,{"handle":"face:2"}]""");

        JsonElement result = ComBatch.Substitute(document.RootElement, _ => throw new InvalidOperationException());

        Assert.Equal(document.RootElement.GetRawText(), result.GetRawText());
    }

    [Fact]
    public void The_log_names_the_members_and_is_cut()
    {
        Assert.Equal("Models,Item,Body,Volume", ComBatch.LogAction(
            Steps("""[{"op":"get","target":"app","member":"Models"},{"op":"invoke","target":"$0","method":"Item"},{"op":"get","target":"$1","member":"Body"},{"op":"get","target":"$2","member":"Volume"}]""")));
        Assert.Equal("batch", ComBatch.LogAction(null));
        Assert.Equal("items", ComBatch.LogAction(Steps("""[{"op":"items","target":"app"}]""")));
        string many = "[" + string.Join(",", Enumerable.Range(0, 30).Select(i => $$"""{"op":"get","target":"app","member":"Member{{i}}"}""")) + "]";
        string cut = ComBatch.LogAction(Steps(many));
        Assert.Equal(80, cut.Length);
        Assert.EndsWith("...", cut, StringComparison.Ordinal);
    }

    [Fact]
    public void The_time_grows_with_the_steps_up_to_a_cap_and_never_below_the_policy()
    {
        TimeSpan operation = TimeSpan.FromSeconds(120);

        Assert.Equal(operation, ComBatch.Timeout(operation, 1));
        Assert.Equal(operation, ComBatch.Timeout(operation, 24));
        Assert.Equal(TimeSpan.FromSeconds(250), ComBatch.Timeout(operation, 50));
        Assert.Equal(TimeSpan.FromHours(1), ComBatch.Timeout(TimeSpan.FromHours(1), 50));
    }

    /// <summary>Fake runner: get and invoke answer like the single tools, with a handle per step; "Fail" fails.</summary>
    private sealed class Fake
    {
        public List<ComBatchStep> Seen { get; } = [];

        public object? Execute(int index, ComBatchStep step)
        {
            Seen.Add(step);
            string name = step.Member ?? step.Method ?? "";
            if (name == "Fail")
            {
                throw new ToolException("member_not_found", "No such member.", "Describe it.");
            }

            if (name == "Busy")
            {
                throw new ToolException("solid_edge_busy", "Busy.");
            }

            if (name == "Number")
            {
                return new { value = 0.00006 };
            }

            if (name == "Nothing")
            {
                return new { value = (object?)null };
            }

            var handle = new Dictionary<string, object?> { ["handle"] = $"obj:{index + 10}", ["type"] = "SolidEdgePart.Thing" };
            return step.Op == ComBatchOp.Invoke ? new { result = handle } : new { value = handle };
        }
    }

    private static string Text(Dictionary<string, object?> outcome) => JsonSerializer.Serialize(outcome, ToolRunner.ResultJson);

    [Fact]
    public void Each_step_gets_the_handle_of_the_earlier_one()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps(Chain));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Equal("obj:10", fake.Seen[1].Target);
        Assert.Equal("obj:11", fake.Seen[2].Target);
        Assert.Equal("obj:12", fake.Seen[3].Target);
        Assert.Equal("""{"handle":"obj:10"}""", fake.Seen[3].Value!.Value.GetRawText());
        Assert.Equal(true, outcome["ok"]);
        Assert.Equal(4, outcome["completed"]);
        Assert.DoesNotContain("failed", outcome.Keys);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        JsonElement results = text.RootElement.GetProperty("results");
        Assert.Equal(4, results.GetArrayLength());
        Assert.Equal("m", results[0].GetProperty("id").GetString());
        Assert.Equal("obj:10", results[0].GetProperty("value").GetProperty("handle").GetString());
        Assert.Equal("obj:11", results[1].GetProperty("result").GetProperty("handle").GetString());
        Assert.False(results[1].TryGetProperty("id", out _));
    }

    [Fact]
    public void A_failing_step_ends_the_batch_and_keeps_the_earlier_results()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""
            [{"op":"get","target":"app","member":"A"},{"op":"get","target":"$0","member":"Fail","id":"f"},{"op":"get","target":"app","member":"C"},{"op":"get","target":"app","member":"D"}]
            """));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Equal(false, outcome["ok"]);
        Assert.Equal(1, outcome["completed"]);
        Assert.Equal(2, outcome["notRun"]);
        Assert.Equal(2, fake.Seen.Count);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        Assert.Equal(1, text.RootElement.GetProperty("results").GetArrayLength());
        JsonElement failed = text.RootElement.GetProperty("failed");
        Assert.Equal(1, failed.GetProperty("step").GetInt32());
        Assert.Equal("f", failed.GetProperty("id").GetString());
        Assert.Equal("member_not_found", failed.GetProperty("code").GetString());
        Assert.Equal("No such member.", failed.GetProperty("message").GetString());
        Assert.Equal("Describe it.", failed.GetProperty("nextStep").GetString());
    }

    [Fact]
    public void Without_stop_on_error_the_batch_goes_on_and_a_step_that_uses_the_failed_one_fails_too()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""
            [{"op":"get","target":"app","member":"Fail"},{"op":"get","target":"$0","member":"B"},{"op":"get","target":"app","member":"C"},{"op":"get","target":"$2","member":"D"}]
            """));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, false, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Equal(false, outcome["ok"]);
        Assert.Equal(2, outcome["completed"]);
        Assert.DoesNotContain("notRun", outcome.Keys);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        JsonElement results = text.RootElement.GetProperty("results");
        Assert.Equal(4, results.GetArrayLength());
        Assert.Contains("[member_not_found]", results[0].GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Contains("[invalid_argument]", results[1].GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Contains("step 0, which failed", results[1].GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.True(results[3].TryGetProperty("value", out _));
        Assert.Equal(0, text.RootElement.GetProperty("failed").GetProperty("step").GetInt32());
        Assert.Equal(2, fake.Seen.Count(s => s.Member is "C" or "D"));
    }

    [Theory]
    [InlineData("$0.value.nothing", "finds nothing in the result of step 0")]
    [InlineData("$0.value.type", "not a handle")]
    [InlineData("$1.value", "uses step 1")]
    public void A_reference_that_cannot_be_followed_is_an_invalid_argument_of_that_step(string reference, string expected)
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps($$"""
            [{"op":"get","target":"app","member":"A"},{"op":"get","target":"app","member":"Fail"},{"op":"get","target":"{{reference}}","member":"B"}]
            """));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, false, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        string error = text.RootElement.GetProperty("results")[2].GetProperty("error").GetString()!;
        Assert.Contains("[invalid_argument]", error, StringComparison.Ordinal);
        Assert.Contains("steps[2].target", error, StringComparison.Ordinal);
        Assert.Contains(expected, error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bare_reference_needs_a_single_object_result()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"Number"},{"op":"get","target":"$0","member":"B"}]"""));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Equal(false, outcome["ok"]);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        JsonElement failed = text.RootElement.GetProperty("failed");
        Assert.Equal("invalid_argument", failed.GetProperty("code").GetString());
        Assert.Contains("finds nothing in the result of step 0", failed.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_value_leaves_an_empty_result_and_its_path_is_missing()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"Nothing"},{"op":"get","target":"$0.value.handle","member":"B"}]"""));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Equal(1, outcome["completed"]);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        Assert.Equal("""{"step":0}""", text.RootElement.GetProperty("results")[0].GetRawText());
        Assert.Equal(1, text.RootElement.GetProperty("failed").GetProperty("step").GetInt32());
    }

    [Fact]
    public void A_busy_Solid_Edge_ends_the_batch_even_without_stop_on_error()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"Busy"},{"op":"get","target":"app","member":"B"}]"""));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, false, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Equal(1, outcome["notRun"]);
        Assert.Single(fake.Seen);
    }

    [Fact]
    public void A_batch_past_its_time_stops_before_the_next_step()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"A"},{"op":"get","target":"app","member":"B"}]"""));

        Dictionary<string, object?> outcome = ComBatch.Run(steps, false, TimeSpan.Zero, ToolRunner.ResultJson, CancellationToken.None, fake.Execute);

        Assert.Empty(fake.Seen);
        Assert.Equal(2, outcome["notRun"]);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        Assert.Equal("timeout", text.RootElement.GetProperty("failed").GetProperty("code").GetString());
    }

    [Fact]
    public void A_batch_the_caller_gave_up_stops_before_the_next_step()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"A"},{"op":"get","target":"app","member":"B"},{"op":"get","target":"app","member":"C"}]"""));

        // The dispatcher's limit counts from the queueing, so it can run out while the batch's own clock still has time.
        Dictionary<string, object?> outcome = ComBatch.Run(steps, false, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None,
            fake.Execute, () => fake.Seen.Count >= 1);

        Assert.Single(fake.Seen);
        Assert.Equal(1, outcome["completed"]);
        Assert.Equal(2, outcome["notRun"]);
        using JsonDocument text = JsonDocument.Parse(Text(outcome));
        Assert.Equal(1, text.RootElement.GetProperty("failed").GetProperty("step").GetInt32());
        Assert.Equal("timeout", text.RootElement.GetProperty("failed").GetProperty("code").GetString());
    }

    [Fact]
    public void A_failed_batch_is_described_for_the_log_and_a_successful_one_is_not()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"A","id":"a"},{"op":"get","target":"app","member":"B"}]"""));

        Dictionary<string, object?> ok = ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, fake.Execute);
        Assert.Null(ComBatch.DescribeFailure(ok));

        Dictionary<string, object?> failed = ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None,
            (index, _) => index == 0 ? new { value = 1 } : throw new ToolException("member_not_found", "No such member."));
        Assert.Equal("step 1 failed: member_not_found No such member. (1 completed)", ComBatch.DescribeFailure(failed));

        Dictionary<string, object?> timedOut = ComBatch.Run(steps, true, TimeSpan.Zero, ToolRunner.ResultJson, CancellationToken.None, fake.Execute);
        Assert.StartsWith("step 0 (a) failed: timeout ", ComBatch.DescribeFailure(timedOut));
        Assert.EndsWith("(0 completed, 2 not run)", ComBatch.DescribeFailure(timedOut));
    }

    [Fact]
    public void A_cancelled_batch_stops_between_steps()
    {
        var fake = new Fake();
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"A"}]"""));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => ComBatch.Run(steps, true, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, cancelled.Token, fake.Execute));
        Assert.Empty(fake.Seen);
    }

    [Fact]
    public void Anything_but_a_tool_error_ends_the_batch_for_the_session_to_handle()
    {
        ComBatchStep[] steps = ComBatch.Validate(Steps("""[{"op":"get","target":"app","member":"A"}]"""));
        var gone = new COMException("RPC server unavailable", ComErrors.RpcSServerUnavailable);

        Assert.Same(gone, Assert.Throws<COMException>(() =>
            ComBatch.Run(steps, false, TimeSpan.FromMinutes(1), ToolRunner.ResultJson, CancellationToken.None, (_, _) => throw gone)));
    }

    [Fact]
    public void Solid_Edge_gone_and_internal_faults_are_not_step_failures()
    {
        Assert.True(ComBatch.IsFatal(new COMException("gone", ComErrors.RpcSServerUnavailable)));
        Assert.True(ComBatch.IsFatal(new COMException("gone", ComErrors.RpcEServerDied)));
        Assert.True(ComBatch.IsFatal(new COMException("fault", ComErrors.RpcEServerFault)));
        Assert.True(ComBatch.IsFatal(new System.Reflection.TargetInvocationException(new COMException("fault", ComErrors.RpcEServerFault))));
        Assert.True(ComBatch.IsFatal(new OperationCanceledException()));
        Assert.False(ComBatch.IsFatal(new COMException("object removed", ComErrors.CoEObjNotConnected)));
        Assert.False(ComBatch.IsFatal(new COMException("bad argument", ComErrors.EInvalidArg)));
        Assert.False(ComBatch.IsFatal(new ToolException("member_not_found", "No such member.")));
    }
}
