// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Runtime.InteropServices;
using SolidEdgeDraft;
using SolidEdgeFrameworkSupport;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Com;
using SolidEdgeMcp.SolidEdge.Session;

namespace SolidEdgeMcp.SolidEdge.Services;

/// <summary>
/// Deleting and placing several dimensions of a drawing in one call. Verified in Solid Edge 2026 on dimensions of a
/// drawing view: Dimension.Delete removes the dimension (its handle then reads as deleted), TrackDistance and
/// SetTextOffsets read back as written (to float precision), and a new track distance moves the dimension.
/// </summary>
public static partial class DimensionService
{
    /// <summary>TrackDistance of a dimension that Solid Edge has not placed yet (metres).</summary>
    private const double Unplaced = -123456;

    /// <summary>Tolerance of the read-back: the API stores these values as single-precision numbers (metres).</summary>
    private const double ReadBackTolerance = 1e-6;

    /// <summary>The style name of a dimension (the first of two hops: Style, then its Name), or null if it has none.</summary>
    internal static string? StyleName(object dimension) =>
        Late.TryGet(dimension, "Style") is { } style ? Empty(Late.TryGetString(style, "Name")) : null;

    /// <summary>Metres as mm to 0.1 micrometre: the API keeps these values as single-precision numbers (14 mm reads 14.000000432).</summary>
    private static double Shown(double metres) => Math.Round(Units.MToMm(metres), 4) + 0.0;

    /// <summary>The track distance in mm, or null when the dimension is not placed.</summary>
    internal static double? TrackMm(object dimension) =>
        Late.TryGet(dimension, "TrackDistance") is double metres && Math.Abs(metres - Unplaced) > 1 ? Shown(metres) : null;

    internal static double[]? TextOffsetMm(Dimension dimension)
    {
        try
        {
            dimension.GetTextOffsets(out double x, out double y);
            return [Shown(x), Shown(y)];
        }
        catch (Exception ex) when (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes drawing dimensions. Every handle is checked before the first delete; the sheet's dimension count is read before and
    /// after, and each deleted dimension must no longer answer. The handles are retired.
    /// </summary>
    public static object Delete(SeContext context, string[]? handles)
    {
        List<(string Handle, Dimension Dimension, Sheet Sheet, string Key)> chosen = DrawingDimensions(context, handles);
        var counts = new Dictionary<string, (string Sheet, int Before)>();
        foreach (var (_, _, sheet, key) in chosen)
        {
            counts.TryAdd(key, (sheet.Name, Late.Count(sheet.Dimensions)));
        }

        var deleted = new List<string>();
        try
        {
            foreach ((string handle, Dimension dimension, _, _) in chosen)
            {
                // A dimension that went with an earlier one (linked dimensions) no longer answers: nothing left to delete.
                if (Late.TryGet(dimension, "Value") is not null)
                {
                    dimension.Delete();
                }

                deleted.Add(handle);
            }
        }
        catch (Exception ex) when (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex))
        {
            Retire(context, deleted);
            string done = deleted.Count == 0 ? "none were deleted" : $"deleted before the failure: {string.Join(", ", deleted)}";
            throw new ToolException("delete_failed", $"Solid Edge did not delete every dimension ({done}): {ComErrors.Unwrap(ex).Message.Trim()}",
                "List the dimensions again (se_drawing dimensions) and delete the rest.", ex);
        }

        Retire(context, deleted);
        string[] stillThere = [.. chosen.Where(c => Late.TryGet(c.Dimension, "Value") is not null).Select(c => c.Handle)];
        var sheets = chosen.GroupBy(c => c.Key).Select(g => (Name: counts[g.Key].Sheet, Before: counts[g.Key].Before, After: Late.Count(g.First().Sheet.Dimensions), Deleted: g.Count())).ToList();
        if (stillThere.Length > 0 || sheets.Any(s => s.After > s.Before - s.Deleted))
        {
            throw new ToolException("delete_failed", $"Solid Edge still has {(stillThere.Length > 0 ? string.Join(", ", stillThere) : "dimensions that should be gone")} after deleting.",
                "List the dimensions again (se_drawing dimensions).");
        }

        return new
        {
            deleted = chosen.Select(c => c.Handle).ToList(),
            count = chosen.Count,
            sheets = sheets.Select(s => new { sheet = s.Name, before = s.Before, after = s.After }).ToList(),
        };
    }

    /// <summary>
    /// Sets the track distance (mm: how far the dimension line sits from what it measures; the sign depends on the direction of the
    /// measured edge) and the text offsets (mm from the default text position) of several drawing dimensions. Each value is read
    /// back; if one is not kept, every dimension of the call goes back to what it had.
    /// </summary>
    public static object Place(SeContext context, string[]? handles, double[]? trackDistances, double[]? textOffsets)
    {
        if (trackDistances is null && textOffsets is null)
        {
            throw ToolException.InvalidArgument("place needs 'trackDistances' (mm), 'textOffsets' (mm: x, y per dimension) or both.");
        }

        List<(string Handle, Dimension Dimension, Sheet Sheet, string Key)> chosen = DrawingDimensions(context, handles);
        int n = chosen.Count;
        double[]? tracks = PerDimension(trackDistances, n, 1, "trackDistances");
        double[]? offsets = PerDimension(textOffsets, n, 2, "textOffsets");
        // A dimension that is not placed yet reads the sentinel; it is never written back.
        var previous = chosen.Select(c => (Track: Late.TryGet(c.Dimension, "TrackDistance") is double metres && Math.Abs(metres - Unplaced) > 1 ? (double?)metres : null, Offsets: OffsetsMetres(c.Dimension))).ToList();
        var written = new List<int>();
        try
        {
            for (int i = 0; i < n; i++)
            {
                Dimension dimension = chosen[i].Dimension;
                written.Add(i);
                if (tracks is not null)
                {
                    double metres = Units.MmToM(tracks[i]);
                    dimension.TrackDistance = metres;
                    Check(Math.Abs(dimension.TrackDistance - metres) <= ReadBackTolerance, chosen[i].Handle, "track distance");
                }

                if (offsets is not null)
                {
                    (double x, double y) = (Units.MmToM(offsets[2 * i]), Units.MmToM(offsets[2 * i + 1]));
                    dimension.SetTextOffsets(x, y);
                    dimension.GetTextOffsets(out double readX, out double readY);
                    Check(Math.Abs(readX - x) <= ReadBackTolerance && Math.Abs(readY - y) <= ReadBackTolerance, chosen[i].Handle, "text offsets");
                }
            }
        }
        catch (Exception ex) when (ex is ToolException || (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex)))
        {
            foreach (int i in written)
            {
                try
                {
                    if (tracks is not null && previous[i].Track is { } track)
                    {
                        chosen[i].Dimension.TrackDistance = track;
                    }

                    if (offsets is not null && previous[i].Offsets is { } back)
                    {
                        chosen[i].Dimension.SetTextOffsets(back.X, back.Y);
                    }
                }
                catch (Exception inner) when (Late.IsMemberFailure(inner) && !ComErrors.IsGone(inner))
                {
                    // The caller reports the original failure.
                }
            }

            if (ex is ToolException)
            {
                throw;
            }

            throw new ToolException("place_failed", $"Solid Edge did not take the placement: {ComErrors.Unwrap(ex).Message.Trim()}; the dimensions were put back.",
                "Pass dimensions placed on a sheet and distances in mm.", ex);
        }

        return new
        {
            count = n,
            dimensions = chosen.Select(c => new
            {
                dimension = c.Handle,
                trackDistance = TrackMm(c.Dimension),
                textOffset = TextOffsetMm(c.Dimension),
                at = CentreOf(c.Dimension),
            }).ToList(),
        };
    }

    private static void Check(bool kept, string handle, string what)
    {
        if (!kept)
        {
            throw new ToolException("value_rejected", $"Solid Edge did not keep the {what} of {handle}; the dimensions were put back.",
                "Try another value; a dimension that is not placed on a sheet cannot take it.");
        }
    }

    private static (double X, double Y)? OffsetsMetres(Dimension dimension)
    {
        try
        {
            dimension.GetTextOffsets(out double x, out double y);
            return (x, y);
        }
        catch (Exception ex) when (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex))
        {
            return null;
        }
    }

    private static double[]? CentreOf(Dimension dimension)
    {
        try
        {
            dimension.Range(out double x1, out double y1, out double x2, out double y2);
            return [Shown((x1 + x2) / 2), Shown((y1 + y2) / 2)];
        }
        catch (COMException ex) when (!ComErrors.IsGone(ex))
        {
            return null;
        }
    }

    /// <summary>The handles of 'dimension' (one) or 'dimensions' (several); both together are ambiguous and refused.</summary>
    public static string[]? Handles(string? dimension, string[]? dimensions) =>
        dimension is not null && dimensions is not null
            ? throw ToolException.InvalidArgument("Give 'dimension' or 'dimensions', not both.", "Put every handle in 'dimensions'.")
            : dimensions ?? (dimension is null ? null : [dimension]);

    /// <summary>One value (or pair) for all dimensions, or one per dimension; every number finite.</summary>
    public static double[]? PerDimension(double[]? values, int dimensions, int width, string name)
    {
        if (values is null)
        {
            return null;
        }

        if (values.Length != width && values.Length != width * dimensions)
        {
            throw ToolException.InvalidArgument($"'{name}' has {values.Length} numbers for {dimensions} dimension(s).",
                width == 1
                    ? "Give one value for all, or one per dimension in the order of 'dimensions'."
                    : "Give one x, y pair for all, or one pair per dimension in the order of 'dimensions'.");
        }

        foreach (double value in values)
        {
            Units.RequireFinite(value, name);
        }

        return values.Length == width * dimensions ? values : [.. Enumerable.Range(0, dimensions).SelectMany(_ => values)];
    }

    private static List<(string Handle, Dimension Dimension, Sheet Sheet, string Key)> DrawingDimensions(SeContext context, string[]? handles)
    {
        if (handles is not { Length: > 0 })
        {
            throw ToolException.InvalidArgument("'dimensions' is required: handles from se_drawing dimensions or se_drawing dimension.");
        }

        var chosen = new List<(string, Dimension, Sheet, string)>();
        foreach (string handle in handles.Distinct(StringComparer.Ordinal))
        {
            Dimension dimension = context.Handles.Resolve<Dimension>(handle, "dimensions");
            Sheet sheet = Late.TryGet(dimension, "Parent") as Sheet
                ?? throw ToolException.InvalidArgument($"'{handle}' is not a dimension of a drawing sheet.", "Sketch and PMI dimensions are changed with their own tools (se_sketch_constraint, se_pmi).");
            chosen.Add((handle, dimension, sheet, $"{context.DocumentHandle(context.DocumentOf(handle))}/{sheet.Name}"));
        }

        return chosen;
    }

    private static void Retire(SeContext context, IEnumerable<string> handles)
    {
        foreach (string handle in handles)
        {
            context.Handles.Remove(handle, "the dimension was deleted");
        }
    }
}
