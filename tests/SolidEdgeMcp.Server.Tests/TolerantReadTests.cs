// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Runtime.InteropServices;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Com;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>Lists that skip what Solid Edge refuses to read and count it, and the per-dimension values of se_dimension place.</summary>
public sealed class TolerantReadTests
{
    private static Dictionary<string, int> Tally() => new(StringComparer.Ordinal);

    [Fact]
    public void An_item_that_throws_an_argument_error_is_skipped_and_counted()
    {
        Dictionary<string, int> unreadable = Tally();

        List<string> items = Tolerant.Items("weld", () => 4, i => i == 2 ? throw new ArgumentException("E_INVALIDARG") : $"w{i}",
            Tolerant.IsSkippable, unreadable);

        Assert.Equal(["w1", "w3", "w4"], items);
        Assert.Equal(1, unreadable["weld"]);
    }

    [Fact]
    public void A_collection_whose_count_fails_counts_once_and_gives_no_items()
    {
        Dictionary<string, int> unreadable = Tally();

        List<string> items = Tolerant.Items<string>("balloon", () => throw new COMException("failed", unchecked((int)0x80004005)),
            i => $"b{i}", Tolerant.IsSkippable, unreadable);

        Assert.Empty(items);
        Assert.Equal(1, unreadable["balloon"]);
    }

    [Fact]
    public void Other_failures_are_not_swallowed()
    {
        Dictionary<string, int> unreadable = Tally();

        Assert.Throws<InvalidOperationException>(() => Tolerant.Items("text", () => 2,
            i => i == 1 ? throw new InvalidOperationException("bug") : "t", Tolerant.IsSkippable, unreadable));
        Assert.Throws<ToolException>(() => Tolerant.TryRead<string>("text", () => throw ToolException.InvalidArgument("x"), Tolerant.IsSkippable, unreadable, out _));
        Assert.Empty(unreadable);
    }

    [Fact]
    public void Solid_Edge_being_gone_is_not_skipped()
    {
        Dictionary<string, int> unreadable = Tally();
        var gone = new COMException("The RPC server is unavailable", unchecked((int)0x800706BA));

        Assert.Throws<COMException>(() => Tolerant.TryRead<string>("leader", () => throw gone, Tolerant.IsSkippable, unreadable, out _));
        Assert.Empty(unreadable);
    }

    [Fact]
    public void Kinds_are_counted_apart()
    {
        Dictionary<string, int> unreadable = Tally();

        Tolerant.TryRead<string>("weld", () => throw new ArgumentException("a"), Tolerant.IsSkippable, unreadable, out _);
        Tolerant.TryRead<string>("weld", () => throw new ArgumentException("b"), Tolerant.IsSkippable, unreadable, out _);
        Tolerant.TryRead<string>("balloon", () => throw new ArgumentException("c"), Tolerant.IsSkippable, unreadable, out _);

        Assert.Equal(2, unreadable["weld"]);
        Assert.Equal(1, unreadable["balloon"]);
    }

    [Fact]
    public void One_value_is_repeated_for_every_dimension_and_a_full_list_is_kept()
    {
        Assert.Equal<double[]>([5, 5, 5], DimensionService.PerDimension([5], 3, 1, "trackDistances")!);
        Assert.Equal<double[]>([1, 2, 1, 2], DimensionService.PerDimension([1, 2], 2, 2, "textOffsets")!);
        Assert.Equal<double[]>([1, 2, 3], DimensionService.PerDimension([1, 2, 3], 3, 1, "trackDistances")!);
        Assert.Null(DimensionService.PerDimension(null, 3, 1, "trackDistances"));
    }

    [Fact]
    public void A_wrong_count_or_a_non_finite_number_is_refused()
    {
        Assert.Throws<ToolException>(() => DimensionService.PerDimension([1, 2], 3, 1, "trackDistances"));
        Assert.Throws<ToolException>(() => DimensionService.PerDimension([1, 2, 3], 2, 2, "textOffsets"));
        Assert.Throws<ToolException>(() => DimensionService.PerDimension([double.NaN], 2, 1, "trackDistances"));
    }

    [Fact]
    public void One_handle_or_a_list_is_taken_and_both_together_are_refused()
    {
        Assert.Equal<string[]>(["dimension:3"], DimensionService.Handles("dimension:3", null)!);
        Assert.Equal<string[]>(["dimension:3", "dimension:4"], DimensionService.Handles(null, ["dimension:3", "dimension:4"])!);
        Assert.Null(DimensionService.Handles(null, null));
        Assert.Throws<ToolException>(() => DimensionService.Handles("dimension:3", ["dimension:4"]));
    }
}
