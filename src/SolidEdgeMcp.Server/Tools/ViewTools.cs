// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.Server.Infrastructure;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Services;
using static SolidEdgeMcp.Server.Tools.FeatureTools;

namespace SolidEdgeMcp.Server.Tools;

[McpServerToolType]
public sealed class ViewTools(ToolRunner runner)
{
    [McpServerTool(Name = "se_view", Title = "Solid Edge view", Destructive = true, OpenWorld = false)]
    [Description("""
        Window view of a document. Changes only the display, never the model; view styles, backgrounds and saved views are kept in the document.
        capture (image of the current view, optionally also saved to 'path') | fit (drawings: the whole sheet with its title block) | orient (a standard view and fit, or 'plane' to see a sketch, reference plane or planar face square: Sketch View) | render_mode | named_views | save_view (the current view of a 3D window) | apply_view | delete_view (a saved one).
        3D windows: style (apply a view style; without name, the current one and the list) |
        background (without kind: the current one and the images that come with Solid Edge; otherwise returns the previous one, to put it back) |
        camera (eye and target in mm, up, direction, perspective, field of view in degrees) | set_camera | zoom | rotate (turns the camera about 'axis' through the target, right-handed).
        Example: {"action":"background","kind":"gradient","colors":["#203040","#FFFFFF"]}.
        """)]
    public Task<CallToolResult> View(
        ViewAction action,
        string? document = null,
        [Description("orient: standard view (iso, front, top...).")] ViewOrientation? orientation = null,
        [Description("render_mode: SeRenderModeType name: seRenderModeSmooth, seRenderModeSmoothVHL, seRenderModeVHL, seRenderModeOutline, seRenderModeWireframe or seRenderModePhong.")] string? mode = null,
        [Description("capture: image width in pixels (16 or more; a larger image costs more tokens).")] int width = 800,
        [Description("capture: image height in pixels (16 or more). Raise width and height only to read small text.")] int height = 600,
        [Description("capture: absolute path to also save the image (.png, .jpg or .bmp, allowed folder). background, kind image: the image file.")] string? path = null,
        [Description("capture, set_camera: zoom to fit (drawings: the whole sheet).")] bool fit = true,
        [Description("capture: also return the colours (#RRGGBB) of the corners, the middle of the top and bottom edges and the centre.")] bool samples = false,
        [Description("save_view, apply_view, delete_view: the named view. style: the view style.")] string? name = null,
        [Description("save_view: description.")] string? description = null,
        [Description("background: solid, gradient or image.")] BackgroundKind? kind = null,
        [Description("background: '#RRGGBB' colours (solid: one; gradient: one or two, the first at the top for horizontal and at the right for vertical).")] string[]? colors = null,
        [Description("background, kind gradient: direction (default horizontal).")] GradientShape? gradient = null,
        [Description("set_camera: eye point [x,y,z] in mm.")] double[]? eye = null,
        [Description("set_camera: point looked at [x,y,z] in mm.")] double[]? target = null,
        [Description("set_camera: up direction [x,y,z].")] double[]? up = null,
        [Description("set_camera: true for a perspective camera, false for a parallel one.")] bool? perspective = null,
        [Description("set_camera: field of view of a perspective camera in degrees (default 30). rotate: the rotation in degrees.")] double? angle = null,
        [Description("rotate: axis [x,y,z] through the target; default the up direction of the camera.")] double[]? axis = null,
        [Description("zoom: scale factor; 2 = twice as large, below 1 zooms out.")] double? factor = null,
        [Description("orient, instead of 'orientation': a sketch, reference plane ('1'-'3' or a handle) or planar face.")] string? plane = null,
        CancellationToken cancellationToken = default)
    {
        const string tool = "se_view";
        string op = action.ToString();
        return action switch
        {
            ViewAction.Capture => runner.RunAsync(tool, op, c =>
            {
                CapturedImage image = ViewService.Capture(c, document, width, height, path, fit, samples);
                return new ToolImage(image.Data, image.MimeType, new { image.Document, image.Width, image.Height, image.SavedTo, image.Samples, image.Warning });
            }, cancellationToken),
            ViewAction.Fit => runner.RunAsync(tool, op, c => ViewService.Fit(c, document), cancellationToken),
            ViewAction.Orient when !string.IsNullOrWhiteSpace(plane) => runner.RunAsync(tool, op, c => orientation is null
                ? ViewService.OrientToPlane(c, document, plane)
                : throw ToolException.InvalidArgument("Give 'orientation' or 'plane', not both."), cancellationToken),
            ViewAction.Orient => runner.RunAsync(tool, op, c => ViewService.Orient(c, document,
                ToolRunner.RequireValue(orientation, "orientation", "orient")), cancellationToken),
            ViewAction.RenderMode => runner.RunAsync(tool, op, c => ViewService.SetRenderMode(c, document,
                ToolRunner.Require(mode, "mode", "render_mode")), cancellationToken),
            ViewAction.NamedViews => runner.RunAsync(tool, op, c => ViewService.NamedViews(c, document), cancellationToken),
            ViewAction.SaveView => runner.RunAsync(tool, op, c => ViewService.SaveView(c, document, name, description), cancellationToken),
            ViewAction.ApplyView => runner.RunAsync(tool, op, c => ViewService.ApplyView(c, document, name), cancellationToken),
            ViewAction.DeleteView => runner.RunAsync(tool, op, c => ViewService.DeleteView(c, document, name), cancellationToken),
            ViewAction.Style => runner.RunAsync(tool, op, c => ViewService.Style(c, document, name), cancellationToken),
            ViewAction.Background => runner.RunAsync(tool, op, c => ViewService.Background(c, document,
                kind, colors, gradient, path), cancellationToken),
            ViewAction.Camera => runner.RunAsync(tool, op, c => ViewService.GetCamera(c, document), cancellationToken),
            ViewAction.SetCamera => runner.RunAsync(tool, op, c => ViewService.SetCamera(c, document, eye, target, up, perspective, angle, fit), cancellationToken),
            ViewAction.Zoom => runner.RunAsync(tool, op, c => ViewService.Zoom(c, document,
                factor ?? throw ToolException.InvalidArgument("Action 'zoom' requires 'factor'.")), cancellationToken),
            ViewAction.Rotate => runner.RunAsync(tool, op, c => ViewService.Rotate(c, document,
                angle ?? throw ToolException.InvalidArgument("Action 'rotate' requires 'angle' (degrees)."), axis), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
