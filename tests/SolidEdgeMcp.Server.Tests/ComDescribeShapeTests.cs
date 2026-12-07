// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Text.Json;
using SolidEdgeMcp.SolidEdge.Com;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>The compact shape of se_com_describe: access as {rw} or {r}, and nothing but type, total, offset and members.</summary>
public sealed class ComDescribeShapeTests
{
    private static JsonElement Describe(string? filter = null) =>
        JsonSerializer.SerializeToElement(GenericCom.Describe(null, null, "SolidEdgePart.Model", filter, 0, 2000));

    private static string[] Members(string filter) => Describe(filter).GetProperty("members").EnumerateArray().Select(e => e.GetString()!).ToArray();

    [Fact]
    public void Members_are_listed_with_a_short_access_marker_and_no_units_text()
    {
        JsonElement result = Describe();
        Assert.Equal(["type", "total", "offset", "members"], result.EnumerateObject().Select(p => p.Name));

        string[] members = result.GetProperty("members").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Contains(members, m => m.StartsWith("P ") && (m.EndsWith(" {rw}") || m.EndsWith(" {r}")));
        Assert.DoesNotContain(members, m => m.Contains("get/set") || m.Contains("{get") || m.Contains("units"));
        Assert.All(members.Where(m => m.StartsWith("M ")), m => Assert.DoesNotContain("{", m));
    }

    [Fact]
    public void A_read_only_property_is_marked_r_and_a_writable_one_rw()
    {
        Assert.Contains(Members("Name"), m => m.StartsWith("P ") && m.Contains(" Name ") && m.EndsWith(" {rw}", StringComparison.Ordinal));
        Assert.Contains(Members("DisplayName"), m => m.StartsWith("P ") && m.Contains(" DisplayName ") && m.EndsWith(" {r}", StringComparison.Ordinal));
    }
}
