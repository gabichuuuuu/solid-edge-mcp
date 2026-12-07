// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using SolidEdgeMcp.SolidEdge.Com;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>The comparisons behind the write skip: text differing only in case is a change to write, though a read-back may ignore case.</summary>
public sealed class ComPropertiesComparisonTests
{
    [Fact]
    public void Equal_treats_a_change_of_case_as_a_change()
    {
        Assert.False(ComProperties.Equal("Front", "front"));
        Assert.True(ComProperties.Equal("Front", "Front"));
    }

    [Fact]
    public void Same_ignores_the_case_of_text()
    {
        Assert.True(ComProperties.Same("Front", "front"));
    }

    [Fact]
    public void Equal_compares_numbers_and_enumerations_as_Same_does()
    {
        Assert.True(ComProperties.Equal(2.0, 2.0 + 1e-12));
        Assert.False(ComProperties.Equal(2.0, 2.1));
        Assert.True(ComProperties.Equal(null, null));
        Assert.False(ComProperties.Equal("a", null));
        Assert.True(ComProperties.Equal(true, true));
        Assert.False(ComProperties.Equal(true, false));
    }
}
