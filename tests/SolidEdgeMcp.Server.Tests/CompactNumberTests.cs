// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Text.Json;
using ModelContextProtocol.Protocol;
using SolidEdgeMcp.Server.Infrastructure;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>How the numbers of a result are written: no negative zero, no float or modelling noise, nothing JSON cannot hold.</summary>
public sealed class CompactNumberTests
{
    private static string Text(object? result) => Assert.IsType<TextContentBlock>(Assert.Single(ToolRunner.ToResult(result).Content)).Text;

    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(5.0, "5")]
    [InlineData(-2.5, "-2.5")]
    [InlineData(0.1, "0.1")]
    [InlineData(1.0000000000000002, "1")]
    [InlineData(0.30000000000000004, "0.3")]
    [InlineData(123.45600000000002, "123.456")]
    [InlineData(100.00000000000001, "100")]
    [InlineData(123456.123456789, "123456.123457")]
    [InlineData(1e-7, "0.0000001")]
    [InlineData(-1.5e-7, "-0.00000015")]
    [InlineData(1.23456789012345e-6, "0.00000123456789012")]
    [InlineData(1e-5, "0.00001")]
    [InlineData(0.0001234, "0.0001234")]
    [InlineData(999999999999.0, "999999999999")]
    [InlineData(1234567890123.0, "1234567890123")]
    [InlineData(999999999999.9, "1000000000000")]
    [InlineData(-999999999999.9, "-1000000000000")]
    [InlineData(999999999999.4, "999999999999")]
    [InlineData(1e22, "1E+22")]
    [InlineData(1e-15, "1E-15")]
    public void A_double_is_written_with_at_most_12_digits_and_no_exponent_in_the_usual_range(double value, string expected) =>
        Assert.Equal(expected, CompactNumber.Format(value));

    [Fact]
    public void Negative_zero_is_written_as_zero() => Assert.Equal("""{"value":0}""", Text(new { value = -0.0 }));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_value_without_a_JSON_form_is_written_as_null(double value)
    {
        Assert.Equal("""{"a":null,"list":[null,1]}""", Text(new Dictionary<string, object?> { ["a"] = value, ["list"] = new[] { value, 1 } }));
        Assert.Equal("""{"nullable":null}""", Text(new Dictionary<string, object?> { ["nullable"] = (double?)value }));
    }

    [Fact]
    public void A_float_is_written_as_the_text_it_reads_back_as()
    {
        Assert.Equal("""{"a":0.1,"b":[0.3,0,1.5]}""", Text(new { a = 0.1f, b = new[] { 0.3f, -0.0f, 1.5f } }));
        Assert.Equal("""{"a":null}""", Text(new { a = float.NaN }));
    }

    [Fact]
    public void A_value_the_API_layer_shaped_as_a_com_result_goes_through_the_same_rule()
    {
        // The shape of se_com_get / se_com_invoke: a boxed list of values and an outputs dictionary.
        var result = new
        {
            result = new List<object?> { 0.1f, -0.0, 1.0000000000000002, 2.5, 7, "text", null, double.NaN },
            outputs = new Dictionary<string, object?> { ["x"] = 0.30000000000000004, ["y"] = 1e-7 },
        };

        Assert.Equal("""{"result":[0.1,0,1,2.5,7,"text",null,null],"outputs":{"x":0.3,"y":0.0000001}}""", Text(result));
    }

    [Fact]
    public void Numbers_read_back_as_the_same_JSON_numbers()
    {
        using JsonDocument document = JsonDocument.Parse(Text(new { values = new[] { 1e-7, -1234.5, 0.1 + 0.2, 1e300 } }));

        Assert.Equal([1e-7, -1234.5, 0.3, 1e300], document.RootElement.GetProperty("values").EnumerateArray().Select(v => v.GetDouble()));
    }
}
