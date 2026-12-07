// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>The view and property arguments of se_drawing_view display and set_display, checked before Solid Edge is used.</summary>
public sealed class DrawingViewDisplayArgumentTests
{
    [Fact]
    public void A_single_view_is_kept_as_given()
    {
        Assert.Equal(["drawing_view:2"], DrawingService.ViewHandles("drawing_view:2", null));
        Assert.Equal(["drawing_view:2"], DrawingService.ViewHandles("drawing_view:2", []));
    }

    [Fact]
    public void Views_are_trimmed_and_listed_once()
    {
        Assert.Equal(["drawing_view:2", "drawing_view:3"], DrawingService.ViewHandles(null, [" drawing_view:2", "drawing_view:3", "drawing_view:2"]));
    }

    [Fact]
    public void View_and_views_together_are_refused()
    {
        ToolException error = Assert.Throws<ToolException>(() => DrawingService.ViewHandles("drawing_view:2", ["drawing_view:3"]));

        Assert.Equal("invalid_argument", error.Code);
    }

    [Fact]
    public void An_empty_entry_in_views_is_refused()
    {
        ToolException error = Assert.Throws<ToolException>(() => DrawingService.ViewHandles(null, ["drawing_view:2", " "]));

        Assert.Equal("invalid_argument", error.Code);
    }

    [Fact]
    public void Property_names_match_in_any_case_and_keep_the_name_of_the_property()
    {
        System.Reflection.PropertyInfo[]? picked = DrawingService.SelectViewProperties(["scalefactor", "StyleName", "SCALEFACTOR"]);

        Assert.NotNull(picked);
        Assert.Equal(["ScaleFactor", "StyleName"], picked.Select(p => p.Name));
    }

    [Fact]
    public void No_names_means_every_property()
    {
        Assert.Null(DrawingService.SelectViewProperties(null));
        Assert.Null(DrawingService.SelectViewProperties([]));
    }

    [Fact]
    public void An_unknown_name_is_invalid_and_lists_close_names()
    {
        ToolException error = Assert.Throws<ToolException>(() => DrawingService.SelectViewProperties(["ScaleFactor", "ScaleFactr"]));

        Assert.Equal("invalid_argument", error.Code);
        Assert.Contains("'ScaleFactr'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'ScaleFactor'", error.Message, StringComparison.Ordinal);
    }
}
