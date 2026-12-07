// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;

namespace SolidEdgeMcp.Server.Tests;

/// <summary>The checks se_design_manager makes before it connects to or starts Solid Edge.</summary>
public sealed class DesignManagerPrecheckTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "SolidEdgeMcpTests", Guid.NewGuid().ToString("N"));
    private readonly string _allowed;
    private readonly string _outside;
    private readonly string _top;
    private readonly string _pin;
    private readonly PathGuard _guard;

    public DesignManagerPrecheckTests()
    {
        _allowed = Directory.CreateDirectory(Path.Combine(_base, "allowed")).FullName;
        _outside = Directory.CreateDirectory(Path.Combine(_base, "outside")).FullName;
        _top = Path.Combine(_allowed, "top.asm");
        _pin = Path.Combine(_allowed, "pin.par");
        File.WriteAllText(_top, "x");
        File.WriteAllText(_pin, "x");
        File.WriteAllText(Path.Combine(_outside, "other.par"), "x");
        _guard = new PathGuard([_allowed], Path.Combine(_base, "work"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_base, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static ToolException Refused(Action check) => Assert.Throws<ToolException>(check);

    [Fact]
    public void Valid_calls_pass_without_Solid_Edge()
    {
        DesignManagerService.Precheck(_guard, DesignManagerAction.Links, _top, null, null, null);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, ["pin.par"], ["pin_v2"], null);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Move, _top, [_pin], [Path.Combine(_allowed, "moved")], [_allowed]);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Release, _top, ["pin.par"], null, null);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Status, null, [_pin], null, null);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Relink, _top, ["old.par"], [_pin], null);
        DesignManagerService.Precheck(_guard, DesignManagerAction.BrokenLinks, null, null, null, [_allowed]);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Duplicates, null, null, null, [_allowed]);
    }

    [Fact]
    public void The_precheck_creates_nothing_on_disk()
    {
        string target = Path.Combine(_allowed, "moved", "deeper");
        DesignManagerService.Precheck(_guard, DesignManagerAction.Move, _top, [_pin], [target], null);
        Assert.False(Directory.Exists(Path.Combine(_allowed, "moved")));
    }

    [Fact]
    public void Paths_outside_the_allowed_folders_are_refused_for_every_argument()
    {
        string other = Path.Combine(_outside, "other.par");
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Links, other, null, null, null)).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Status, null, [other], null, null)).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, [other], ["x"], null)).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Move, _top, [_pin], [_outside], null)).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Relink, _top, ["old.par"], [other], null)).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Relink, null, ["old.par"], [_pin], [_outside])).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.BrokenLinks, null, null, null, [_outside])).Code);
        Assert.Equal("path_not_allowed", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, [_pin], ["x"], [_outside])).Code);
    }

    [Fact]
    public void Missing_files_folders_and_arguments_are_refused()
    {
        Assert.Equal("not_found", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Links, Path.Combine(_allowed, "none.asm"), null, null, null)).Code);
        Assert.Equal("not_found", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, ["none.par"], ["x"], null)).Code);
        Assert.Equal("not_found", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.BrokenLinks, null, null, null, [Path.Combine(_allowed, "none")])).Code);
        Assert.Equal("not_found", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Relink, _top, ["old.par"], [Path.Combine(_allowed, "none.par")], null)).Code);
        Assert.Equal("invalid_argument", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Links, null, null, null, null)).Code);
        Assert.Equal("invalid_argument", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, ["pin.par"], null, null)).Code);
        Assert.Equal("invalid_argument", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, [_top], ["x"], null)).Code);
        Assert.Equal("invalid_argument", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Duplicates, null, null, null, null)).Code);
        Assert.Equal("invalid_argument", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Relink, null, ["old.par"], [_pin], null)).Code);
        Assert.Equal("invalid_argument", Refused(() => DesignManagerService.Precheck(_guard, DesignManagerAction.Status, null, null, null, null)).Code);
    }

    [Theory]
    [InlineData(@"C:\CAD\src", @"C:\CAD\src\pin.par", "pin.par")]
    [InlineData(@"C:\CAD\src\", @"C:\cad\SRC\sub\deep\pin.par", "sub/deep/pin.par")]
    [InlineData(@"C:\CAD\src", @"C:\CAD\lib\plate.par", @"C:\CAD\lib\plate.par")]
    [InlineData(@"C:\CAD\src", @"C:\CAD\src2\pin.par", @"C:\CAD\src2\pin.par")]
    public void A_listed_file_is_relative_to_the_top_folder_only_when_inside_it(string folder, string file, string expected) =>
        Assert.Equal(expected, DesignManagerService.RelativeTo(folder, file));

    [Fact]
    public void A_relative_path_as_links_lists_it_is_accepted_back_by_the_actions()
    {
        string sub = Directory.CreateDirectory(Path.Combine(_allowed, "sub")).FullName;
        File.WriteAllText(Path.Combine(sub, "deep.par"), "x");
        string listed = DesignManagerService.RelativeTo(_allowed, Path.Combine(sub, "deep.par"));
        Assert.Equal("sub/deep.par", listed);

        DesignManagerService.Precheck(_guard, DesignManagerAction.Rename, _top, [listed], ["deep_v2"], null);
        DesignManagerService.Precheck(_guard, DesignManagerAction.Move, _top, [listed], [Path.Combine(_allowed, "moved")], null);

        // The sources are compared with the full names Design Manager reports, so they must come back with backslashes.
        var plan = DesignManagerService.PlanAct(_guard, DesignManagerAction.Rename, _top, [listed], ["deep_v2"]);
        Assert.Equal([Path.Combine(sub, "deep.par")], plan.Sources);

        var pairs = DesignManagerService.RelinkPairs(_guard, _top, null, [listed, "pin.par"], [_pin, _pin]);
        Assert.Equal(Path.Combine(sub, "deep.par"), pairs[0].From);
        Assert.Equal(Path.Combine(_allowed, "pin.par"), pairs[1].From);

        // Without 'path' a bare name stays a file name, matched in any folder.
        var byName = DesignManagerService.RelinkPairs(_guard, null, [_allowed], ["pin.par"], [_pin]);
        Assert.Equal("pin.par", byName[0].From);
    }
}
