// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Text.Json;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>What a value becomes when it is written to a text property, and when a read-back counts as the value written.</summary>
public sealed class PropertyValueTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Theory]
    [InlineData("108", "108")]
    [InlineData("1.50", "1.50")]
    [InlineData("-3", "-3")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("\"A-108\"", "A-108")]
    [InlineData("\"\"", "")]
    public void A_text_property_takes_the_value_as_text(string json, string expected)
    {
        Assert.Equal(expected, PropertyService.TextOf(Json(json)));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("{}")]
    public void Other_json_values_are_refused(string json)
    {
        Assert.Throws<ToolException>(() => PropertyService.TextOf(Json(json)));
    }

    [Fact]
    public void A_text_that_reads_back_empty_is_a_mismatch()
    {
        Assert.False(PropertyService.ReadBackMatches("108", ""));
        Assert.False(PropertyService.ReadBackMatches("108", null));
        Assert.True(PropertyService.ReadBackMatches("", null));
        Assert.True(PropertyService.ReadBackMatches("", ""));
        Assert.True(PropertyService.ReadBackMatches("108", "108"));
        Assert.False(PropertyService.ReadBackMatches("a", "A"));
    }

    [Fact]
    public void Numbers_match_by_value_and_not_by_type()
    {
        Assert.True(PropertyService.ReadBackMatches(7, 7));
        Assert.True(PropertyService.ReadBackMatches(7.5, 7.5));
        Assert.True(PropertyService.ReadBackMatches(7, 7.0));
        Assert.False(PropertyService.ReadBackMatches(7.5, 7));
        Assert.False(PropertyService.ReadBackMatches(7, ""));
        Assert.False(PropertyService.ReadBackMatches(7, null));
    }

    [Fact]
    public void Booleans_and_dates_match_their_own_kind()
    {
        Assert.True(PropertyService.ReadBackMatches(true, true));
        Assert.False(PropertyService.ReadBackMatches(true, "true"));
        var date = new DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Unspecified);
        Assert.True(PropertyService.ReadBackMatches(date, date.AddMilliseconds(400)));
        Assert.False(PropertyService.ReadBackMatches(date, date.AddMinutes(1)));
        Assert.False(PropertyService.ReadBackMatches(date, null));
    }

    [Fact]
    public void A_text_that_reads_as_a_number_or_boolean_is_converted_for_a_numeric_property()
    {
        Assert.Equal(8, PropertyService.ForNumber(Json("\"8\""), 4, "Pieces"));
        Assert.Equal(7.5, PropertyService.ForNumber(Json("\" 7.5 \""), 2.0, "Mass"));
        Assert.Equal(true, PropertyService.ForNumber(Json("\"true\""), false, "Checked"));
        Assert.Equal(9, PropertyService.ForNumber(Json("9"), 4, "Pieces"));
    }

    [Theory]
    [InlineData("\"many\"", 4)]
    [InlineData("\"7.5\"", 4)]
    [InlineData("\"yes\"", false)]
    [InlineData("\"\"", 2.5)]
    public void Any_other_text_is_refused_for_a_numeric_property(string json, object current)
    {
        Assert.Throws<ToolException>(() => PropertyService.ForNumber(Json(json), current, "Pieces"));
    }

    [Fact]
    public void A_property_with_no_numeric_value_takes_the_value_as_given()
    {
        Assert.Equal("many", PropertyService.ForNumber(Json("\"many\""), null, "Note"));
        Assert.Equal("many", PropertyService.ForNumber(Json("\"many\""), "text", "Note"));
    }
}
