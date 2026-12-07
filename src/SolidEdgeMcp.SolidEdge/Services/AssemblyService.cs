// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using SolidEdgeAssembly;
using SolidEdgeFramework;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Arguments;
using SolidEdgeMcp.SolidEdge.Com;
using SolidEdgeMcp.SolidEdge.Session;

namespace SolidEdgeMcp.SolidEdge.Services;

/// <summary>
/// Assemblies: occurrences (insert, move, rotate, ground, replace, hide and delete), interferences and bill of
/// materials. Solid Edge grounds each occurrence inserted through the API; to position it with relations
/// that grounding must be removed, which se_relations does for the part being moved.
/// </summary>
public static partial class AssemblyService
{
    internal static AssemblyDocument Assembly(SeContext context, string? documentHandle) =>
        context.GetDocument<AssemblyDocument>(documentHandle, "assembly");

    internal static Occurrence Occurrence(SeContext context, string? handle, string argumentName = "occurrence") =>
        string.IsNullOrWhiteSpace(handle)
            ? throw ToolException.InvalidArgument($"'{argumentName}' is required: an occurrence handle from se_assembly 'list' or 'insert'.")
            : context.Handles.Resolve<Occurrence>(handle, argumentName);

    /// <summary>Part or sheet metal document of an occurrence (not of a subassembly).</summary>
    internal static ModelDocument PartOf(Occurrence occurrence)
    {
        if (occurrence.Subassembly)
        {
            throw new ToolException("wrong_occurrence", $"'{occurrence.Name}' is a subassembly; its geometry belongs to its parts.",
                "Open the subassembly (se_documents open) to work on its parts, or use a part occurrence of this assembly.");
        }

        object? part;
        try
        {
            part = occurrence.OccurrenceDocument;
        }
        catch (UnauthorizedAccessException ex)
        {
            // Verified: the part of an internal component or of a CAD Direct component (kept inside the assembly file) gives
            // E_ACCESSDENIED.
            throw new ToolException("not_supported", $"'{occurrence.Name}' is kept inside the assembly file ({occurrence.OccurrenceFileName}); Solid Edge does not give its part through the API.",
                "Publish internal components first (se_internal_component publish); for a CAD Direct component, open its source file (se_documents open).", ex);
        }

        return part is SolidEdgeDocument document
            ? ModelDocument.From(document)
            : throw new ToolException("file_missing", $"The file of '{occurrence.Name}' is not loaded ({occurrence.OccurrenceFileName}).",
                "Check that the file exists, then reopen the assembly.");
    }

    /// <summary>
    /// Top-level occurrences (and, with <paramref name="recursive"/>, those of subassemblies). Suppressed ones are already
    /// not in Occurrences: they are listed at the end with their suppressed-component handle (for 'unsuppress').
    /// The rows are counted and the page chosen first, and only the rows of the page are read: the COM calls of a row
    /// (name, file, transform, status...) are the cost of a long assembly. A top-level row that cannot be read is
    /// reported as not available, and its subassembly rows are still counted.
    /// </summary>
    public static object List(SeContext context, string? documentHandle, bool recursive, int offset, int limit, bool matrices = false)
    {
        AssemblyDocument assembly = Assembly(context, documentHandle);
        var plan = new List<ListRow>();
        foreach (Occurrence occurrence in Items<Occurrence>(assembly.Occurrences))
        {
            var row = new ListRow(occurrence);
            plan.Add(row);
            if (recursive && occurrence.Subassembly)
            {
                PlanSubOccurrences(occurrence.SubOccurrences, row, plan);
            }
        }

        plan.AddRange(SuppressedComponents(assembly).Select(component => new ListRow(component)));

        int start = Math.Max(offset, 0);
        int take = Math.Clamp(limit, 1, context.MaxListItems);
        List<ListRow> selected = plan.Skip(start).Take(take).ToList();
        HashSet<int> grounded = selected.Any(r => r.Top is not null) ? GroundedIds(assembly) : [];
        List<object> page = selected.Select(row => row.Describe(context, assembly, grounded, matrices)).ToList();
        return new
        {
            document = context.DocumentHandle((SolidEdgeDocument)assembly),
            count = plan.Count,
            offset = start,
            returned = page.Count,
            more = start + page.Count < plan.Count,
            occurrences = page,
        };
    }

    /// <summary>
    /// Mirrors an occurrence about an assembly plane (Occurrence.Mirror). Verified in Solid Edge 2026: a new occurrence of the
    /// same file is placed as the mirror image of the first (a pin at x 50 mirrored about the yz plane lands at x −50, turned
    /// 180° about y): it is the mirror of a part symmetric about its own mid-plane, not a mirrored part file.
    /// </summary>
    public static object Mirror(SeContext context, string? handle, string? plane)
    {
        Occurrence occurrence = Occurrence(context, handle);
        AssemblyDocument assembly = occurrence.TopLevelDocument;
        if (string.IsNullOrWhiteSpace(plane))
        {
            throw ToolException.InvalidArgument("mirror needs 'plane': an assembly plane ('xy', 'yz', 'xz' or an index) or a reference plane handle.");
        }

        object mirrorPlane = RefPlaneService.ResolveAssemblyParent(context, assembly, plane, "plane").Element;
        var before = Late.Items(assembly.Occurrences).OfType<Occurrence>().Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        occurrence.Mirror(mirrorPlane);
        Occurrence? made = Late.Items(assembly.Occurrences).OfType<Occurrence>().FirstOrDefault(o => !before.Contains(o.Name));
        return made is null
            ? throw new ToolException("mirror_failed", "Solid Edge made no mirrored occurrence.", "Use an assembly plane or a reference plane of the assembly.")
            : new { mirrored = Describe(context, assembly, made, GroundedIds(assembly)), of = occurrence.Name };
    }

    /// <summary>Inserts a file (part, sheet metal or subassembly) with a position (mm) and rotations (degrees) relative to the assembly.</summary>
    public static object Insert(SeContext context, string? documentHandle, string? path, double[]? origin, double[]? angles, bool ground)
    {
        AssemblyDocument assembly = Assembly(context, documentHandle);
        string file = context.Paths.Check(path, "path");
        if (!File.Exists(file))
        {
            throw ToolException.NotFound($"The file '{file}' does not exist.", "Save the part first (se_documents save_as) or check the path.");
        }

        (double x, double y, double z) = Vector3(origin, "origin");
        (double ax, double ay, double az) = Vector3(angles, "angles");
        Occurrence occurrence = assembly.Occurrences.AddWithTransform(file, Units.MmToM(x), Units.MmToM(y), Units.MmToM(z),
            Units.DegToRad(ax), Units.DegToRad(ay), Units.DegToRad(az));
        if (!ground)
        {
            Unground(assembly, occurrence);
        }

        return Describe(context, assembly, occurrence, GroundedIds(assembly));
    }

    /// <summary>Position tolerance when checking a movement (m): 0.0001 mm.</summary>
    private const double PlacementTolerance = 1e-7;

    /// <summary>
    /// Moves (delta) or places (absolute origin and rotations, or a whole matrix) an occurrence and checks that it arrived: if
    /// its relations hold it, it is left where it was and this is reported. With a matrix and with rotate, grounded
    /// occurrences move too: grounding is a relation that fixes the occurrence where it is, not a lock on its placement.
    /// </summary>
    public static object Move(SeContext context, string? handle, double[]? delta, double[]? origin, double[]? angles, double[]? matrix = null)
    {
        Occurrence occurrence = Occurrence(context, handle);
        AssemblyDocument assembly = occurrence.TopLevelDocument;
        if (matrix is not null && (delta is not null || origin is not null || angles is not null))
        {
            throw ToolException.InvalidArgument("Pass 'matrix' alone, not together with 'delta', 'origin' or 'angles'.");
        }

        Place(occurrence, delta, origin, angles, matrix is null ? null : Placement.FromMillimetres(matrix));
        return Placed(context, assembly, occurrence);
    }

    /// <summary>
    /// Places several occurrences in one call (move with 'placements'). Every entry is validated before the first write; if one
    /// is held by its relations, fails, or a later write moves an earlier one again, all of them go back to where they were.
    /// </summary>
    public static object MoveMany(SeContext context, OccurrencePlacement[]? placements, bool otherTargets = false)
    {
        if (otherTargets)
        {
            throw ToolException.InvalidArgument("'placements' replaces 'occurrence', 'delta', 'origin', 'angles' and 'matrix' of the call: put each in its own entry.");
        }

        if (placements is not { Length: > 0 })
        {
            throw ToolException.InvalidArgument("'placements' must hold at least one entry: {occurrence, matrix} or {occurrence, origin and/or angles}.");
        }

        var targets = new List<(Occurrence Occurrence, string Name, double[]? Matrix, double[]? Origin, double[]? Angles)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < placements.Length; i++)
        {
            string where = $"placements[{i}]";
            OccurrencePlacement entry = placements[i]
                ?? throw ToolException.InvalidArgument($"{where} must be an object with 'occurrence' and 'matrix', or 'origin' and/or 'angles'.");
            Occurrence occurrence = Occurrence(context, entry.Occurrence, $"{where}.occurrence");
            if (!seen.Add(entry.Occurrence))
            {
                throw ToolException.InvalidArgument($"{where}: '{entry.Occurrence}' appears twice; place each occurrence once.");
            }

            if (entry.Matrix is not null && (entry.Origin is not null || entry.Angles is not null))
            {
                throw ToolException.InvalidArgument($"{where}: give 'matrix', or 'origin' and/or 'angles', not both.");
            }

            if (entry.Matrix is null && entry.Origin is null && entry.Angles is null)
            {
                throw ToolException.InvalidArgument($"{where}: give 'matrix', or 'origin' and/or 'angles'.");
            }

            double[]? matrix = entry.Matrix is null ? null : Placement.FromMillimetres(entry.Matrix, $"{where}.matrix");
            _ = Vector3(entry.Origin, $"{where}.origin");
            _ = Vector3(entry.Angles, $"{where}.angles");
            targets.Add((occurrence, occurrence.Name, matrix, entry.Origin, entry.Angles));
        }

        double[][] originals = [.. targets.Select(t => Placement.Of(t.Occurrence).Matrix)];
        var placed = new List<double[]>();
        int current = 0;
        int written = 0;
        try
        {
            for (; current < targets.Count; current++)
            {
                (Occurrence occurrence, _, double[]? matrix, double[]? origin, double[]? angles) = targets[current];
                // The entry being written may already have moved others, and a failed write can leave it half moved: it is restored too.
                written = current + 1;
                Place(occurrence, null, origin, angles, matrix);
                placed.Add(Placement.Of(occurrence).Matrix);
            }

            for (int i = 0; i < targets.Count; i++)
            {
                if (MatrixDiffers(Placement.Of(targets[i].Occurrence).Matrix, placed[i]))
                {
                    current = i;
                    throw new ToolException("occurrence_held", $"'{targets[i].Name}' moved again when the later placements were written: its relations carry it along.",
                        "Place it after the occurrences it is related to, or delete the relations (se_relations).");
                }
            }
        }
        catch (Exception ex) when (ex is ToolException || (ex is COMException com && !ComErrors.IsGone(com)))
        {
            string[] notRestored = RestorePlacements([.. targets.Take(written).Select(t => t.Occurrence)], originals);
            if (ex is not ToolException tool)
            {
                throw;
            }

            string outcome = notRestored.Length == 0
                ? $"None of the {targets.Count} occurrences was moved."
                : $"Putting the others back failed for {string.Join(", ", notRestored)}: check their placement with se_assembly list.";
            throw new ToolException(tool.Code, $"placements[{current}] ('{targets[current].Name}'): {tool.Message} {outcome}", tool.NextStep, tool);
        }

        var groundedBy = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        object[] rows = [.. targets.Select(t =>
        {
            AssemblyDocument assembly = t.Occurrence.TopLevelDocument;
            string key = context.DocumentHandle((SolidEdgeDocument)assembly);
            if (!groundedBy.TryGetValue(key, out HashSet<int>? grounded))
            {
                groundedBy[key] = grounded = GroundedIds(assembly);
            }

            return Describe(context, assembly, t.Occurrence, grounded);
        })];
        return new { placed = rows.Length, occurrences = rows };
    }

    /// <summary>Puts occurrences back to the matrices they had (last first); returns the names of those that did not return.</summary>
    private static string[] RestorePlacements(Occurrence[] occurrences, double[][] originals)
    {
        var failed = new List<string>();
        for (int i = occurrences.Length - 1; i >= 0; i--)
        {
            try
            {
                if (!TryWriteMatrix(occurrences[i], originals[i], originals[i]))
                {
                    failed.Add(occurrences[i].Name);
                }
            }
            catch (COMException ex) when (!ComErrors.IsGone(ex))
            {
                failed.Add(occurrences[i].Name);
            }
        }

        return [.. failed];
    }

    /// <summary>Writes the placement and checks it; if the occurrence is held, puts it back (the original) and throws.</summary>
    private static void Place(Occurrence occurrence, double[]? delta, double[]? origin, double[]? angles, double[]? matrix)
    {
        if (matrix is not null)
        {
            if (!TryWriteMatrix(occurrence, matrix, Placement.Of(occurrence).Matrix))
            {
                throw Held(occurrence);
            }

            return;
        }

        occurrence.GetTransform(out double x0, out double y0, out double z0, out double ax0, out double ay0, out double az0);
        double[] before = Placement.Of(occurrence).Matrix;
        double x = x0, y = y0, z = z0, ax = ax0, ay = ay0, az = az0;
        if (delta is not null)
        {
            if (origin is not null || angles is not null)
            {
                throw ToolException.InvalidArgument("Pass either 'delta' (relative move) or 'origin'/'angles' (absolute placement), not both.");
            }

            // Occurrence.Move fails with E_FAIL in Solid Edge 2026 (verified); the origin is repositioned.
            (double dx, double dy, double dz) = Vector3(delta, "delta");
            (x, y, z) = (x0 + Units.MmToM(dx), y0 + Units.MmToM(dy), z0 + Units.MmToM(dz));
            occurrence.PutOrigin(x, y, z);
        }
        else if (origin is not null || angles is not null)
        {
            if (origin is not null)
            {
                (double ox, double oy, double oz) = Vector3(origin, "origin");
                (x, y, z) = (Units.MmToM(ox), Units.MmToM(oy), Units.MmToM(oz));
            }

            if (angles is not null)
            {
                (double rx, double ry, double rz) = Vector3(angles, "angles");
                (ax, ay, az) = (Units.DegToRad(rx), Units.DegToRad(ry), Units.DegToRad(rz));
            }

            occurrence.PutTransform(x, y, z, ax, ay, az);
        }
        else
        {
            throw ToolException.InvalidArgument("'move' needs 'delta' [dx,dy,dz], 'origin' [x,y,z] / 'angles' [ax,ay,az], 'matrix' (16 numbers) or 'placements'.");
        }

        occurrence.GetTransform(out double x1, out double y1, out double z1, out _, out _, out _);
        bool placed = Math.Abs(x1 - x) <= PlacementTolerance && Math.Abs(y1 - y) <= PlacementTolerance && Math.Abs(z1 - z) <= PlacementTolerance;
        bool turnRequested = AngleDiffers(ax, ax0) || AngleDiffers(ay, ay0) || AngleDiffers(az, az0);
        bool turned = !turnRequested || RotationDiffers(before, Placement.Of(occurrence).Matrix);
        if (!placed || !turned)
        {
            occurrence.PutTransform(x0, y0, z0, ax0, ay0, az0);
            throw Held(occurrence);
        }
    }

    /// <summary>
    /// Writes a placement matrix (metres) and reads it back. If it did not take (relations hold the occurrence), the
    /// <paramref name="original"/> matrix is written again and false is returned.
    /// </summary>
    private static bool TryWriteMatrix(Occurrence occurrence, double[] matrix, double[] original)
    {
        Array write = (double[])matrix.Clone();
        occurrence.PutMatrix(ref write, true);
        if (!MatrixDiffers(Placement.Of(occurrence).Matrix, matrix))
        {
            return true;
        }

        Array back = (double[])original.Clone();
        occurrence.PutMatrix(ref back, true);
        return false;
    }

    private static bool MatrixDiffers(double[] actual, double[] expected) =>
        actual.Zip(expected, (a, b) => Math.Abs(a - b)).Max() > PlacementTolerance;

    /// <summary>Rotates an occurrence by an angle (degrees) about the axis through two points (mm, assembly).</summary>
    public static object Rotate(SeContext context, string? handle, double[]? axis, double? angle)
    {
        Occurrence occurrence = Occurrence(context, handle);
        List<(double X, double Y, double Z)> points = Geo.Points3(axis, "axis", 2);
        if (points.Count != 2)
        {
            throw ToolException.InvalidArgument("'axis' must be two points [x1,y1,z1, x2,y2,z2] in mm (assembly coordinates).");
        }

        double radians = Units.DegToRad(angle ?? throw ToolException.InvalidArgument("'rotate' needs 'angle' (degrees)."));
        double[] direction = [points[1].X - points[0].X, points[1].Y - points[0].Y, points[1].Z - points[0].Z];
        if (Geo.Length(direction) < 1e-9)
        {
            throw ToolException.InvalidArgument("The two 'axis' points must be different.");
        }

        // Occurrence.Rotate fails with E_FAIL in Solid Edge 2026 (verified); the rotated matrix is calculated and applied.
        Placement start = Placement.Of(occurrence);
        double[] expected = start.Rotated([points[0].X, points[0].Y, points[0].Z], direction, radians);
        AssemblyDocument assembly = occurrence.TopLevelDocument;
        string[] partners = RelationService.GearPartners(occurrence);
        if (partners.Length > 0 && RelationService.TurnThroughAngle(occurrence, direction, radians, expected) is { } driven)
        {
            HashSet<int> grounded = GroundedIds(assembly);
            Dictionary<string, object?> turned = Describe(context, assembly, occurrence, grounded);
            turned["driven"] = driven.Select(o => Describe(context, assembly, o, grounded)).ToArray();
            turned["note"] = $"Turned as dragging it does (through a temporary angle relation), so its gear relations drove {string.Join(", ", partners)}.";
            return turned;
        }

        if (!TryWriteMatrix(occurrence, expected, start.Matrix))
        {
            throw Held(occurrence);
        }

        Dictionary<string, object?> placed = Describe(context, assembly, occurrence, GroundedIds(assembly));
        // Verified in Solid Edge 2026: a placement written through the API does not drive gear relations, while an angle
        // relation does (and DragComponentRotation fails through COM in every form tried). The turn above goes through one
        // when the axis is along an assembly base axis and is the one the part turns about.
        if (partners.Length > 0)
        {
            placed["note"] = $"The gear relation did not turn {string.Join(", ", partners)}: the axis is not along an assembly base axis or not the one the part turns about, so the rotation was written directly. "
                + "To drive the gear, turn this part through an angle relation: se_relations add (type 'angle', a face or plane of this part and one of another part or the assembly), then se_relations edit with the new angle.";
        }

        return placed;
    }

    /// <summary>Grounds or releases an occurrence (grounding relation).</summary>
    public static object Ground(SeContext context, string? handle, bool ground)
    {
        Occurrence occurrence = Occurrence(context, handle);
        AssemblyDocument assembly = occurrence.TopLevelDocument;
        bool changed = ground
            ? !GroundedIds(assembly).Contains(occurrence.OccurrenceID) && assembly.Relations3d.AddGround(occurrence) is not null
            : Unground(assembly, occurrence);
        object description = Describe(context, assembly, occurrence, GroundedIds(assembly));
        return new { occurrence = description, changed };
    }

    /// <summary>Replaces the file of an occurrence (or of all occurrences of the same file).</summary>
    public static object Replace(SeContext context, string? handle, string? path, bool all)
    {
        Occurrence occurrence = Occurrence(context, handle);
        string file = context.Paths.Check(path, "path");
        if (!File.Exists(file))
        {
            throw ToolException.NotFound($"The file '{file}' does not exist.");
        }

        AssemblyDocument assembly = occurrence.TopLevelDocument;
        occurrence.Replace(file, all);
        return Describe(context, assembly, occurrence, GroundedIds(assembly));
    }

    public static object SetVisible(SeContext context, string? handle, bool visible)
    {
        Occurrence occurrence = Occurrence(context, handle);
        occurrence.Visible = visible;
        AssemblyDocument assembly = occurrence.TopLevelDocument;
        return Describe(context, assembly, occurrence, GroundedIds(assembly));
    }

    /// <summary>Suppresses an occurrence: it stops loading and counting, but stays in the assembly so it can be recovered.</summary>
    public static object Suppress(SeContext context, string? handle)
    {
        Occurrence occurrence = Occurrence(context, handle);
        AssemblyDocument assembly = occurrence.TopLevelDocument;
        string name = occurrence.Name;
        assembly.SetSuppressComponent(occurrence, out SuppressComponent component);
        context.Handles.Remove(handle!, "the occurrence was suppressed; use the 'suppressed' handle to unsuppress it");
        context.ModelChanged((SolidEdgeDocument)assembly, "an occurrence was suppressed");
        return new { suppressed = name, handle = context.Register(component, "suppressed", (SolidEdgeDocument)assembly) };
    }

    /// <summary>Recovers a suppressed occurrence (handle from 'suppress' or 'list').</summary>
    public static object Unsuppress(SeContext context, string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle))
        {
            throw ToolException.InvalidArgument("'occurrence' is required: the suppressed handle from se_assembly 'suppress' or 'list'.");
        }

        SuppressComponent component = context.Handles.Resolve<SuppressComponent>(handle, "occurrence");
        AssemblyDocument assembly = context.GetDocument<AssemblyDocument>(context.Handles.GetScope(handle), "assembly");
        int id = component.OccurrenceID;
        component.UnSuppress();
        context.Handles.Remove(handle, "the occurrence was unsuppressed");
        context.ModelChanged((SolidEdgeDocument)assembly, "an occurrence was unsuppressed");
        Occurrence occurrence = Items<Occurrence>(assembly.Occurrences).FirstOrDefault(o => o.OccurrenceID == id)
            ?? throw new ToolException("unsuppress_failed", "Solid Edge did not bring the occurrence back.", "Check the assembly with se_assembly 'list'.");
        return Describe(context, assembly, occurrence, GroundedIds(assembly));
    }

    /// <summary>
    /// Removes an occurrence, or a suppressed component (its 'suppressed' handle), from the assembly, or with
    /// <paramref name="allSuppressed"/> every suppressed component (the files are not deleted).
    /// </summary>
    public static object Delete(SeContext context, string? handle, string? documentHandle = null, bool allSuppressed = false)
    {
        if (allSuppressed)
        {
            return string.IsNullOrWhiteSpace(handle)
                ? DeleteAllSuppressed(context, Assembly(context, documentHandle))
                : throw ToolException.InvalidArgument("'allSuppressed' deletes every suppressed component of the assembly: leave 'occurrence' out.");
        }

        if (handle is not null && handle.StartsWith("suppressed:", StringComparison.Ordinal))
        {
            return DeleteSuppressed(context, handle);
        }

        Occurrence occurrence = Occurrence(context, handle);
        string name = occurrence.Name;
        occurrence.Delete();
        context.Handles.Remove(handle!, "the occurrence was deleted");
        return new { deleted = name };
    }

    private static object DeleteSuppressed(SeContext context, string handle)
    {
        SuppressComponent component = context.Handles.Resolve<SuppressComponent>(handle, "occurrence");
        AssemblyDocument assembly = context.GetDocument<AssemblyDocument>(context.Handles.GetScope(handle), "assembly");
        int before = ReadSuppressed(assembly).Count;
        string name = component.Name;
        component.Delete();
        context.Handles.Remove(handle, "the suppressed component was deleted");
        int after = ReadSuppressed(assembly).Count;
        return after == before - 1
            ? new { deleted = name, suppressed = true }
            : throw new ToolException("delete_failed", $"Solid Edge did not remove '{name}': the assembly still has {after} suppressed components (it had {before}).",
                "Check the assembly with se_assembly 'list'.");
    }

    private static object DeleteAllSuppressed(SeContext context, AssemblyDocument assembly)
    {
        List<SuppressComponent> components = ReadSuppressed(assembly);
        var deleted = new List<string>();
        var failed = new List<string>();
        foreach (SuppressComponent component in components)
        {
            string name = component.Name;
            try
            {
                component.Delete();
                deleted.Add(name);
            }
            catch (COMException ex) when (!ComErrors.IsGone(ex))
            {
                failed.Add($"{name} ({ex.Message})");
            }
        }

        context.Handles.InvalidateScope(context.DocumentHandle((SolidEdgeDocument)assembly), "the suppressed components were deleted", "suppressed");
        int remaining = ReadSuppressed(assembly).Count;
        return remaining == 0 && failed.Count == 0
            ? new { count = deleted.Count, names = deleted, remaining }
            : throw new ToolException("delete_failed", $"{remaining} of {components.Count} suppressed components are still in the assembly"
                + (failed.Count == 0 ? "." : $" ({string.Join("; ", failed)}).") + $" Deleted: {(deleted.Count == 0 ? "none" : string.Join(", ", deleted))}; a deletion cannot be undone.",
                "Check the assembly with se_assembly 'list' and delete the rest by their 'suppressed' handles.");
    }

    /// <summary>
    /// Interferences: the given occurrences against each other, or against <paramref name="against"/>; with none, all
    /// top-level occurrences against each other.
    /// </summary>
    /// <summary>
    /// Interference check (Inspect > Check Interference). <paramref name="compare"/>: auto ('against', or the set among itself),
    /// others (the set against every other occurrence) or visible (against the visible ones). The Interference Options that
    /// ignore threads (InterferenceOptionsConstants, the last arguments of CheckInterference2, 3 and 4) changed nothing in
    /// Solid Edge 2026 with a plain and a threaded M10 pin in tapped M10 holes (1 and 2, true, 3): not offered.
    /// </summary>
    public static object Interference(SeContext context, string? documentHandle, string[]? occurrences, string[]? against,
        InterferenceCompare compare = InterferenceCompare.Auto)
    {
        if (compare != InterferenceCompare.Auto && (occurrences is not { Length: > 0 } || against is { Length: > 0 }))
        {
            throw ToolException.InvalidArgument($"compare {ArgumentNames.Snake(compare)} checks 'occurrences' against the {(compare == InterferenceCompare.Others ? "other" : "visible")} occurrences: give 'occurrences' and no 'against'.");
        }

        AssemblyDocument assembly = occurrences is { Length: > 0 } ? Occurrence(context, occurrences[0], "occurrences").TopLevelDocument : Assembly(context, documentHandle);
        // Verified in Solid Edge 2026: CheckInterference gives E_FAIL when a set holds an occurrence excluded from interference
        // analysis (Occurrence Properties), so those are left out of the default set and refused when named.
        object[] set1 = occurrences is { Length: > 0 }
            ? occurrences.Select(h => (object)Checked(Occurrence(context, h, "occurrences"))).ToArray()
            : Items<Occurrence>(assembly.Occurrences).Where(o => o.IncludeInInterference).Cast<object>().ToArray();
        object[]? set2 = against is { Length: > 0 } ? against.Select(h => (object)Checked(Occurrence(context, h, "against"))).ToArray() : null;
        if (set2 is null && set1.Length < 2 && compare == InterferenceCompare.Auto)
        {
            throw occurrences is { Length: > 0 }
                ? ToolException.InvalidArgument("Interference needs at least two occurrences, or 'against'.")
                : ToolException.InvalidArgument("The assembly has fewer than two occurrences included in interference analysis.",
                    "Include them with se_assembly set_property (include_in_interference true).");
        }

        // 1: set 1 against set 2; 2: against all the others; 3: against the visible ones; 4: set 1 against itself.
        int method = compare switch { InterferenceCompare.Others => 2, InterferenceCompare.Visible => 3, _ => set2 is null ? 4 : 1 };
        Array first = set1;

        // The output lists of the API come back empty in Solid Edge 2026 (verified): the pairs and the common volume are
        // read from the report (names + volume = 1 + 8), which is written to its own temporary folder and then deleted.
        string report = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SolidEdgeMcp", $"interference-{Guid.NewGuid():N}.txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(report)!);
        InterferenceStatusConstants status;
        IReadOnlyList<InterferenceReport.Pair> found;
        try
        {
            object none1 = null!;
            object none2 = null!;
            object none3 = null!;
            assembly.CheckInterference(set1.Length, ref first, out status, method,
                set2 is null ? Missing.Value : set2.Length, set2 is null ? Missing.Value : set2, false, report, 9,
                out object _, ref none1, ref none2, ref none3, out object _);
            // A report that writes the volume without its unit writes it in the volume unit of the document.
            double volumeUnitMm3 = Units.M3ToMm3(Convert.ToDouble(((SolidEdgeDocument)assembly).UnitsOfMeasure.ParseUnit(
                (int)UnitTypeConstants.igUnitVolume, "1"), CultureInfo.InvariantCulture));
            found = File.Exists(report) ? InterferenceReport.Parse(File.ReadAllText(report), volumeUnitMm3) : [];
        }
        finally
        {
            TryDeleteFile(report);
        }

        Dictionary<string, Occurrence> byName = Items<Occurrence>(assembly.Occurrences)
            .GroupBy(o => o.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        object Named(string name) => new
        {
            name,
            handle = byName.TryGetValue(name, out Occurrence? occurrence) ? context.Register(occurrence, "occurrence", (SolidEdgeDocument)assembly) : null,
        };
        var pairs = found.Select(p => new { occurrences = new[] { Named(p.Occurrence1), Named(p.Occurrence2) }, volume = p.VolumeMm3 }).ToList();

        return new
        {
            status = status switch
            {
                InterferenceStatusConstants.seInterferenceStatusNoInterference => "none",
                InterferenceStatusConstants.seInterferenceStatusConfirmedInterference => "confirmed",
                InterferenceStatusConstants.seInterferenceStatusProbableInterference => "probable",
                InterferenceStatusConstants.seInterferenceStatusConfirmedAndProbableInterference => "confirmed_and_probable",
                _ => "incomplete",
            },
            checkedOccurrences = set1.Length + (set2?.Length ?? 0),
            interferences = pairs.Count,
            pairs,
            note = pairs.Count == 0 && status is not InterferenceStatusConstants.seInterferenceStatusNoInterference
                ? "Solid Edge reported interference but its report listed no pairs; check the occurrences in pairs or with se_view capture."
                : null,
        };
    }

    private static Occurrence Checked(Occurrence occurrence) => occurrence.IncludeInInterference
        ? occurrence
        : throw ToolException.InvalidArgument($"'{occurrence.Name}' is excluded from interference analysis.",
            "Include it with se_assembly set_property (include_in_interference true), or leave it out.");

    /// <summary>
    /// Bill of materials. top: top-level occurrences grouped by file (subassemblies count as
    /// one line); flat: parts only, with the quantities multiplied by those of their subassemblies.
    /// </summary>
    public static object Bom(SeContext context, string? documentHandle, BomStructure structure, string? path = null, bool overwrite = false)
    {
        AssemblyDocument assembly = Assembly(context, documentHandle);
        bool flat = structure switch
        {
            BomStructure.Top => false,
            BomStructure.Flat => true,
            _ => throw new ArgumentOutOfRangeException(nameof(structure)),
        };
        var lines = new Dictionary<string, BomLine>(StringComparer.OrdinalIgnoreCase);
        foreach (Occurrence occurrence in Items<Occurrence>(assembly.Occurrences))
        {
            if (!occurrence.IncludeInBom)
            {
                continue;
            }

            int quantity = Math.Max(occurrence.Quantity, 1);
            if (flat && occurrence.Subassembly)
            {
                AddFlat(occurrence.SubOccurrences, quantity, lines);
            }
            else
            {
                Count(lines, occurrence.OccurrenceFileName, occurrence.Subassembly, quantity);
            }
        }

        List<BomLine> ordered = [.. lines.Values.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)];
        string? savedTo = path is null ? null : TableFile.Write(context, path, overwrite, ["Item", "Kind", "Quantity", "File"],
            ordered.Select(l => (IReadOnlyList<object?>)[l.Name, l.Kind, l.Quantity, l.File]));
        return new
        {
            document = context.DocumentHandle((SolidEdgeDocument)assembly),
            structure = ArgumentNames.Snake(structure),
            lines = ordered.Select(l => new { item = l.Name, file = l.File, kind = l.Kind, quantity = l.Quantity }).ToList(),
            totalQuantity = lines.Values.Sum(l => l.Quantity),
            savedTo,
        };
    }

    /// <summary>Removes the grounding relations of an occurrence. Returns whether there were any.</summary>
    internal static bool Unground(AssemblyDocument assembly, Occurrence occurrence)
    {
        int id = occurrence.OccurrenceID;
        bool removed = false;
        foreach (object relation in Items<object>(assembly.Relations3d).ToList())
        {
            if (relation is GroundRelation3d ground && GroundedId(ground) == id)
            {
                ground.Delete();
                removed = true;
            }
        }

        return removed;
    }

    /// <summary>
    /// Suppressed components (no longer in Occurrences). With early binding GetSuppressedComponents gives E_POINTER
    /// (verified): Solid Edge needs an array that already exists, which 'out Array' does not allow. Through IDispatch it is given
    /// an empty one, which must be typed as SuppressComponent: an object one gives DISP_E_TYPEMISMATCH.
    /// </summary>
    internal static List<SuppressComponent> SuppressedComponents(AssemblyDocument assembly)
    {
        try
        {
            return ReadSuppressed(assembly);
        }
        catch (Exception ex) when (ex is COMException or TargetInvocationException or NullReferenceException && !ComErrors.IsGone(ex))
        {
            return [];
        }
    }

    /// <summary>The suppressed components, with a failed read thrown: the counts that check a deletion must not read an error as zero.</summary>
    private static List<SuppressComponent> ReadSuppressed(AssemblyDocument assembly)
    {
        object?[] args = [(int)AssemblyComponentTypeConstants.seAssemblyComponentTypeAll, 0, Array.Empty<SuppressComponent>()];
        Late.CallByRef(assembly, "GetSuppressedComponents", args, 1, 2);
        return args[2] is Array components ? components.OfType<SuppressComponent>().ToList() : [];
    }

    /// <summary>Grounded occurrences. Grounding a suppressed occurrence does not allow reading its occurrence (0x80020005).</summary>
    internal static HashSet<int> GroundedIds(AssemblyDocument assembly)
    {
        var ids = new HashSet<int>();
        foreach (GroundRelation3d ground in Items<object>(assembly.Relations3d).OfType<GroundRelation3d>())
        {
            if (GroundedId(ground) is { } id)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private static int? GroundedId(GroundRelation3d ground)
    {
        try
        {
            return ground.Occurrence.OccurrenceID;
        }
        catch (COMException ex) when (!ComErrors.IsGone(ex))
        {
            return null;
        }
    }

    /// <summary>Description with position; flags whether any relation (other than grounding) can reposition it.</summary>
    internal static object Placed(SeContext context, AssemblyDocument assembly, Occurrence occurrence)
    {
        // Moving an occurrence does not change its faces: the occurrence handles stay valid.
        return Describe(context, assembly, occurrence, GroundedIds(assembly));
    }

    internal static Dictionary<string, object?> Describe(SeContext context, AssemblyDocument assembly, Occurrence occurrence, HashSet<int> grounded, bool matrix = false)
    {
        occurrence.GetTransform(out double x, out double y, out double z, out double ax, out double ay, out double az);
        var description = new Dictionary<string, object?>
        {
            ["handle"] = context.Register(occurrence, "occurrence", (SolidEdgeDocument)assembly),
            ["name"] = occurrence.Name,
            ["file"] = occurrence.OccurrenceFileName,
            ["kind"] = occurrence.Subassembly ? "assembly" : KindOf(occurrence.OccurrenceFileName),
            ["origin"] = new[] { Geo.Mm(x), Geo.Mm(y), Geo.Mm(z) },
            ["angles"] = new[] { Geo.Deg(ax), Geo.Deg(ay), Geo.Deg(az) },
            ["grounded"] = grounded.Contains(occurrence.OccurrenceID),
            ["status"] = StatusName(occurrence),
            ["visible"] = occurrence.Visible,
            ["active"] = IsActive(occurrence),
        };
        if (matrix)
        {
            description["matrix"] = Placement.Of(occurrence).MatrixMm;
        }

        return description;
    }

    /// <summary>
    /// Items of an assembly collection. Occurrences, subassembly occurrences and relations, the long ones, are read through
    /// their interfaces, since a call by name costs Solid Edge a second round trip per item. The type asked for tells which
    /// collection it is, so no other collection is asked for an interface it lacks (also a round trip).
    /// </summary>
    internal static IEnumerable<T> Items<T>(object collection)
    {
        IEnumerable<object> items =
            typeof(T) == typeof(Occurrence) && collection is Occurrences occurrences ? Typed(occurrences.Count, i => occurrences.Item(i))
            : typeof(T) == typeof(SubOccurrence) && collection is SubOccurrences children ? Typed(children.Count, i => children.Item(i))
            : typeof(T) == typeof(object) && collection is Relations3d relations ? Typed(relations.Count, i => relations.Item(i))
            : Late.Items(collection);
        foreach (object item in items)
        {
            if (item is T typed)
            {
                yield return typed;
            }
        }

        static IEnumerable<object> Typed(int count, Func<int, object?> item)
        {
            for (int i = 1; i <= count; i++)
            {
                if (item(i) is { } value)
                {
                    yield return value;
                }
            }
        }
    }

    private static void PlanSubOccurrences(SubOccurrences? children, ListRow parent, List<ListRow> plan)
    {
        // An empty subassembly has no SubOccurrences collection (null).
        foreach (SubOccurrence child in children is null ? [] : Items<SubOccurrence>(children))
        {
            var row = new ListRow(child, parent, child.Subassembly);
            plan.Add(row);
            if (row.ChildIsAssembly)
            {
                PlanSubOccurrences(child.SubOccurrences, row, plan);
            }
        }
    }

    /// <summary>A row of 'list' that is described only if it falls in the page.</summary>
    private sealed class ListRow
    {
        private string? _path;

        public ListRow(Occurrence top) => Top = top;

        public ListRow(SubOccurrence child, ListRow parent, bool isAssembly)
        {
            Child = child;
            Parent = parent;
            ChildIsAssembly = isAssembly;
        }

        public ListRow(SuppressComponent component) => Suppressed = component;

        public Occurrence? Top { get; }

        public SubOccurrence? Child { get; }

        public bool ChildIsAssembly { get; }

        public ListRow? Parent { get; }

        public SuppressComponent? Suppressed { get; }

        /// <summary>Name of the occurrence, or of a nested one with the names of its subassemblies (<c>sub.asm:1/pin.par:2</c>).</summary>
        private string Path => _path ??= Top is not null ? Top.Name : $"{Parent!.Path}/{Child!.Name}";

        public object Describe(SeContext context, AssemblyDocument assembly, HashSet<int> grounded, bool matrix)
        {
            if (Top is not null)
            {
                try
                {
                    return AssemblyService.Describe(context, assembly, Top, grounded, matrix);
                }
                catch (COMException ex) when (!ComErrors.IsGone(ex))
                {
                    return new { handle = context.Register(Top, "occurrence", (SolidEdgeDocument)assembly), name = Top.Name, available = false, error = ex.Message };
                }
            }

            if (Child is not null)
            {
                string file = Child.SubOccurrenceFileName;
                return new { name = Path, file, kind = ChildIsAssembly ? "assembly" : KindOf(file), visible = Child.Visible, nested = true };
            }

            SuppressComponent component = Suppressed!;
            string componentFile = component.OccurrenceFileName;
            return new
            {
                handle = context.Register(component, "suppressed", (SolidEdgeDocument)assembly),
                name = component.Name,
                file = componentFile,
                kind = KindOf(componentFile),
                suppressed = true,
            };
        }
    }

    private static void AddFlat(SubOccurrences? children, int multiplier, Dictionary<string, BomLine> lines)
    {
        foreach (SubOccurrence child in children is null ? [] : Items<SubOccurrence>(children))
        {
            if (child.Subassembly)
            {
                AddFlat(child.SubOccurrences, multiplier, lines);
            }
            else
            {
                Count(lines, child.SubOccurrenceFileName, false, multiplier);
            }
        }
    }

    private static void Count(Dictionary<string, BomLine> lines, string file, bool subassembly, int quantity)
    {
        if (!lines.TryGetValue(file, out BomLine? line))
        {
            line = new BomLine(System.IO.Path.GetFileNameWithoutExtension(file), file, subassembly ? "assembly" : KindOf(file));
            lines.Add(file, line);
        }

        line.Quantity += quantity;
    }

    private static string KindOf(string file) => System.IO.Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".par" => "part",
        ".psm" => "sheet_metal",
        ".asm" => "assembly",
        _ => "other",
    };

    internal static string StatusName(Occurrence occurrence)
    {
        try
        {
            return occurrence.Status switch
            {
                OccurrenceStatusConstants.seOccurrenceStatusWellDefined => "fully_constrained",
                OccurrenceStatusConstants.seOccurrenceStatusFixed => "fixed",
                OccurrenceStatusConstants.seOccurrenceStatusUnderDefined => "under_constrained",
                OccurrenceStatusConstants.seOccurrenceStatusOverDefined => "over_constrained",
                OccurrenceStatusConstants.seOccurrenceStatusNotConsistent => "inconsistent",
                _ => "unknown",
            };
        }
        catch (COMException ex) when (!ComErrors.IsGone(ex))
        {
            return "unknown";
        }
    }

    private static (double X, double Y, double Z) Vector3(double[]? values, string name)
    {
        if (values is null)
        {
            return (0, 0, 0);
        }

        if (values.Length != 3 || !values.All(double.IsFinite))
        {
            throw ToolException.InvalidArgument($"'{name}' must be [x, y, z].");
        }

        return (values[0], values[1], values[2]);
    }

    private static ToolException Held(Occurrence occurrence) => new("occurrence_held",
        $"'{occurrence.Name}' did not move: its relations hold it, so it was left where it was.",
        "See its relations with se_relations action 'list' and 'occurrence'; delete the ones that hold it, then move it again.");

    /// <summary>Angles that differ, except for full turns (rad).</summary>
    private static bool AngleDiffers(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 2 * Math.PI)) > 1e-9;

    /// <summary>Whether the rotation part of the matrix has changed (axis rows).</summary>
    private static bool RotationDiffers(double[] before, double[] after) =>
        new[] { 0, 1, 2, 4, 5, 6, 8, 9, 10 }.Any(i => Math.Abs(before[i] - after[i]) > 1e-9);

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Temporary file: if Solid Edge still has it open, it stays in the user's temporary folder.
        }
    }

    private sealed class BomLine(string name, string file, string kind)
    {
        public string Name { get; } = name;

        public string File { get; } = file;

        public string Kind { get; } = kind;

        public int Quantity { get; set; }
    }
}
