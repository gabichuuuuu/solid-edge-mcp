// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tests;

public sealed class PlacementMatrixTests
{
    private static readonly double[] TurnedAboutZ = [0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0, 200, 50, 0, 1];

    [Fact]
    public void The_translation_is_taken_in_mm_and_given_to_the_api_in_metres()
    {
        double[] api = Placement.FromMillimetres(TurnedAboutZ);

        Assert.Equal([0.2, 0.05, 0], api[12..15], (a, b) => Math.Abs(a - b) < 1e-12);
        Assert.Equal(1, api[15]);
        Assert.Equal([0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0], api[..12]);
    }

    [Fact]
    public void A_matrix_shown_by_the_tools_goes_back_unchanged()
    {
        double[] shown = Placement.ToMillimetres(Placement.FromMillimetres(TurnedAboutZ));

        Assert.Equal(TurnedAboutZ, shown);
    }

    [Fact]
    public void Shown_values_have_no_negative_zero_and_are_rounded()
    {
        double[] metres = [1, -0.0, 1e-13, 0, 0, 1, 0, 0, 0, 0, 1, 0, -1e-13, 0.0001234567891234, 0, 1];

        double[] shown = Placement.ToMillimetres(metres);

        Assert.All(shown, v => Assert.False(double.IsNegative(v) && v == 0));
        Assert.Equal(0, shown[2]);
        Assert.Equal(0, shown[12]);
        Assert.Equal(0.123457, shown[13]);
    }

    [Fact]
    public void A_rotation_typed_with_six_decimals_is_made_exactly_orthonormal()
    {
        double[] api = Placement.FromMillimetres([0.707107, 0.707107, 0, 0, -0.707107, 0.707107, 0, 0, 0, 0, 1, 0, 100, 0, 0, 1]);

        double[][] rows = [api[0..3], api[4..7], api[8..11]];
        foreach (double[] row in rows)
        {
            Assert.Equal(1, Math.Sqrt(row.Sum(v => v * v)), 12);
        }

        Assert.Equal(0, (rows[0][0] * rows[1][0]) + (rows[0][1] * rows[1][1]) + (rows[0][2] * rows[1][2]), 12);
        Assert.Equal(Math.Sqrt(0.5), api[0], 12);
    }

    [Theory]
    [InlineData("1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0")]
    [InlineData("1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1,0")]
    [InlineData("2,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1")]
    [InlineData("1,0.5,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1")]
    [InlineData("-1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1")]
    [InlineData("1,0,0,0.5, 0,1,0,0, 0,0,1,0, 0,0,0,1")]
    [InlineData("1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,2")]
    public void A_matrix_that_is_not_a_placement_is_refused(string values)
    {
        double[] matrix = [.. values.Split(',').Select(v => double.Parse(v.Trim(), System.Globalization.CultureInfo.InvariantCulture))];

        ToolException error = Assert.Throws<ToolException>(() => Placement.FromMillimetres(matrix));

        Assert.Equal("invalid_argument", error.Code);
    }

    [Fact]
    public void Missing_or_non_finite_values_are_refused_with_the_argument_name()
    {
        double[] withNaN = [.. TurnedAboutZ];
        withNaN[12] = double.NaN;

        Assert.Equal("invalid_argument", Assert.Throws<ToolException>(() => Placement.FromMillimetres(null)).Code);
        ToolException error = Assert.Throws<ToolException>(() => Placement.FromMillimetres(withNaN, "placements[2].matrix"));
        Assert.Contains("'placements[2].matrix'", error.Message, StringComparison.Ordinal);
    }
}
