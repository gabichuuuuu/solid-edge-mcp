// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using SolidEdgeAssembly;
using SolidEdgeMcp.Core;

namespace SolidEdgeMcp.SolidEdge.Services;

/// <summary>
/// Face or edge of an occurrence's part, seen from the assembly. All occurrences of a part share
/// their topology objects, so the handle also carries the occurrence to tell them apart.
/// </summary>
public sealed record OccurrenceElement(Occurrence Occurrence, object Element) : ICompositeHandleValue
{
    /// <summary>Reference of the element in the assembly, the one expected by relations, measurements and selection.</summary>
    public object Reference(AssemblyDocument assembly) => assembly.CreateReference(Occurrence, Element);
}

/// <summary>
/// Position of an occurrence in its assembly. <c>Occurrence.GetMatrix</c> gives a 4×4 matrix by columns, with the
/// row-vector convention (p' = p·M): rows 0-2 = X, Y, Z axes of the part in the assembly and row 3 = origin
/// (verified: a part inserted at (0.2; 0; 0) returns the translation in elements 12-14). Metres.
/// </summary>
public sealed class Placement
{
    private readonly double[] _m;

    private Placement(double[] matrix) => _m = matrix;

    public static Placement Of(Occurrence occurrence)
    {
        Array matrix = new double[16];
        occurrence.GetMatrix(ref matrix);
        return new Placement(Geo.Doubles(matrix).ToArray());
    }

    /// <summary>Copy of the 16 values, in the order of <c>GetMatrix</c>/<c>PutMatrix</c>.</summary>
    public double[] Matrix => (double[])_m.Clone();

    /// <summary>The matrix as the tools show it and take it: elements 12-14 (the translation) in mm, the rest unitless.</summary>
    public double[] MatrixMm => ToMillimetres(_m);

    /// <summary>The tool form of an API matrix (metres): translation in mm, every value rounded, no negative zero.</summary>
    internal static double[] ToMillimetres(double[] metres) =>
        [.. metres.Select((v, i) => (i is >= 12 and <= 14 ? Geo.Mm(v) : Geo.R(v)) + 0.0)];

    /// <summary>
    /// The API matrix (metres) for a matrix given to a tool: 16 numbers in the layout of <see cref="MatrixMm"/> (translation in mm).
    /// It must be a proper rotation with no scale or mirror; values typed with a few decimals are accepted (rows within 1e-4 of
    /// unit length and of each other's perpendicular) and made exactly orthonormal, so what is written can be checked.
    /// </summary>
    internal static double[] FromMillimetres(double[]? values, string name = "matrix")
    {
        const string layout = "16 numbers by rows: rows 0-2 the X, Y and Z axes of the part in the assembly (unit vectors, 4th value 0), row 3 the origin in mm and 1 (as list with matrices true returns it).";
        if (values is not { Length: 16 } || !values.All(double.IsFinite))
        {
            throw ToolException.InvalidArgument($"'{name}' must be {layout}");
        }

        if (new[] { 3, 7, 11 }.Any(i => Math.Abs(values[i]) > 1e-6) || Math.Abs(values[15] - 1) > 1e-6)
        {
            throw ToolException.InvalidArgument($"'{name}' has a projective part: its 4th column must be 0, 0, 0, 1. It must be {layout}");
        }

        double[] x = [values[0], values[1], values[2]];
        double[] y = [values[4], values[5], values[6]];
        double[] z = [values[8], values[9], values[10]];
        if (new[] { x, y, z }.Any(a => Math.Abs(Geo.Length(a) - 1) > 1e-4)
            || Math.Abs(Dot(x, y)) > 1e-4 || Math.Abs(Dot(x, z)) > 1e-4 || Math.Abs(Dot(y, z)) > 1e-4)
        {
            throw ToolException.InvalidArgument($"The rotation of '{name}' is not a rotation (axes of unit length, perpendicular to each other): a scale or a skew is not a placement.",
                $"It must be {layout}");
        }

        double[] cross = [(x[1] * y[2]) - (x[2] * y[1]), (x[2] * y[0]) - (x[0] * y[2]), (x[0] * y[1]) - (x[1] * y[0])];
        if (Dot(cross, z) <= 0)
        {
            throw ToolException.InvalidArgument($"The rotation of '{name}' is a mirror image (left-handed axes), which is not a placement.",
                "Use right-handed axes: the Z row must be the cross product of the X and Y rows.");
        }

        double[] ex = Scaled(x, 1 / Geo.Length(x));
        double[] yy = [y[0] - (Dot(y, ex) * ex[0]), y[1] - (Dot(y, ex) * ex[1]), y[2] - (Dot(y, ex) * ex[2])];
        double[] ey = Scaled(yy, 1 / Geo.Length(yy));
        double[] ez = [(ex[1] * ey[2]) - (ex[2] * ey[1]), (ex[2] * ey[0]) - (ex[0] * ey[2]), (ex[0] * ey[1]) - (ex[1] * ey[0])];
        return
        [
            ex[0], ex[1], ex[2], 0,
            ey[0], ey[1], ey[2], 0,
            ez[0], ez[1], ez[2], 0,
            Units.MmToM(values[12]), Units.MmToM(values[13]), Units.MmToM(values[14]), 1,
        ];
    }

    private static double Dot(double[] a, double[] b) => (a[0] * b[0]) + (a[1] * b[1]) + (a[2] * b[2]);

    private static double[] Scaled(double[] a, double factor) => [a[0] * factor, a[1] * factor, a[2] * factor];

    public double[] Origin => [_m[12], _m[13], _m[14]];

    public double[] XAxis => [_m[0], _m[1], _m[2]];

    public double[] YAxis => [_m[4], _m[5], _m[6]];

    public double[] ZAxis => [_m[8], _m[9], _m[10]];

    /// <summary>Point of the part (m) in assembly coordinates (m).</summary>
    public double[] Point(IReadOnlyList<double> p) =>
    [
        (p[0] * _m[0]) + (p[1] * _m[4]) + (p[2] * _m[8]) + _m[12],
        (p[0] * _m[1]) + (p[1] * _m[5]) + (p[2] * _m[9]) + _m[13],
        (p[0] * _m[2]) + (p[1] * _m[6]) + (p[2] * _m[10]) + _m[14],
    ];

    /// <summary>Point of the assembly (m) in the coordinates of the part (m): the inverse of <see cref="Point"/>.</summary>
    public double[] Local(IReadOnlyList<double> p)
    {
        double[] d = [p[0] - _m[12], p[1] - _m[13], p[2] - _m[14]];
        return
        [
            (d[0] * _m[0]) + (d[1] * _m[1]) + (d[2] * _m[2]),
            (d[0] * _m[4]) + (d[1] * _m[5]) + (d[2] * _m[6]),
            (d[0] * _m[8]) + (d[1] * _m[9]) + (d[2] * _m[10]),
        ];
    }

    /// <summary>Direction of the part in assembly coordinates (rotation only).</summary>
    public double[] Vector(IReadOnlyList<double> v) =>
    [
        (v[0] * _m[0]) + (v[1] * _m[4]) + (v[2] * _m[8]),
        (v[0] * _m[1]) + (v[1] * _m[5]) + (v[2] * _m[9]),
        (v[0] * _m[2]) + (v[1] * _m[6]) + (v[2] * _m[10]),
    ];

    /// <summary>
    /// Matrix of the occurrence rotated by <paramref name="angle"/> radians (right-hand rule) about the axis that
    /// passes through <paramref name="point"/> with direction <paramref name="direction"/> (m, assembly coordinates).
    /// </summary>
    public double[] Rotated(IReadOnlyList<double> point, IReadOnlyList<double> direction, double angle)
    {
        double length = Math.Sqrt((direction[0] * direction[0]) + (direction[1] * direction[1]) + (direction[2] * direction[2]));
        double[] u = [direction[0] / length, direction[1] / length, direction[2] / length];
        double cos = Math.Cos(angle);
        double sin = Math.Sin(angle);

        // Rodrigues' formula: v' = v·cos + (u×v)·sin + u·(u·v)·(1 − cos).
        double[] Turn(double x, double y, double z)
        {
            double dot = (u[0] * x) + (u[1] * y) + (u[2] * z);
            return
            [
                (x * cos) + (((u[1] * z) - (u[2] * y)) * sin) + (u[0] * dot * (1 - cos)),
                (y * cos) + (((u[2] * x) - (u[0] * z)) * sin) + (u[1] * dot * (1 - cos)),
                (z * cos) + (((u[0] * y) - (u[1] * x)) * sin) + (u[2] * dot * (1 - cos)),
            ];
        }

        double[] result = Matrix;
        for (int row = 0; row < 3; row++)
        {
            double[] axis = Turn(_m[row * 4], _m[(row * 4) + 1], _m[(row * 4) + 2]);
            Array.Copy(axis, 0, result, row * 4, 3);
        }

        double[] origin = Turn(_m[12] - point[0], _m[13] - point[1], _m[14] - point[2]);
        result[12] = origin[0] + point[0];
        result[13] = origin[1] + point[1];
        result[14] = origin[2] + point[2];
        return result;
    }

    /// <summary>Box aligned with the assembly axes that contains the part's box (its 8 rotated corners).</summary>
    public (double[] Min, double[] Max) Box(IReadOnlyList<double> min, IReadOnlyList<double> max)
    {
        double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
        double[] hi = [double.MinValue, double.MinValue, double.MinValue];
        for (int corner = 0; corner < 8; corner++)
        {
            double[] p = Point([(corner & 1) == 0 ? min[0] : max[0], (corner & 2) == 0 ? min[1] : max[1], (corner & 4) == 0 ? min[2] : max[2]]);
            for (int i = 0; i < 3; i++)
            {
                lo[i] = Math.Min(lo[i], p[i]);
                hi[i] = Math.Max(hi[i], p[i]);
            }
        }

        return (lo, hi);
    }
}
