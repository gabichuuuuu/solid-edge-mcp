// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SolidEdgeMcp.Server.Infrastructure;

/// <summary>
/// How a floating-point number is written in a result: at most 12 significant digits (the noise of a double that
/// went through metres and radians, or of a widened float, is dropped), no negative zero, no exponent for values from 1e-12
/// to 1e12, and <c>null</c> for NaN and infinity (which JSON cannot hold). Values from 1e12 up keep every digit.
/// </summary>
internal static class CompactNumber
{
    /// <summary>The JSON text of <paramref name="value"/>, or <c>null</c> when it has no JSON form.</summary>
    public static string? Format(double value)
    {
        if (!double.IsFinite(value))
        {
            return null;
        }

        if (value == 0)
        {
            return "0";
        }

        double magnitude = Math.Abs(value);
        if (magnitude >= 1e12)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        string text = value.ToString("G12", CultureInfo.InvariantCulture);
        if (!text.Contains('E'))
        {
            return text;
        }

        // G12 switches to an exponent below 1e-5 and when rounding reaches 1e12; the rounded value is written in fixed notation instead.
        double rounded = double.Parse(text, CultureInfo.InvariantCulture);
        if (magnitude < 1e-12 || Math.Abs(rounded) >= 1e12)
        {
            return rounded.ToString("R", CultureInfo.InvariantCulture);
        }

        int decimals = 11 - (int)Math.Floor(Math.Log10(magnitude));
        return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).TrimEnd('0');
    }

    /// <summary>The shortest text a float reads back as: 0.1f is 0.1, not 0.10000000149011612.</summary>
    public static double Widen(float value) => double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

internal sealed class CompactDoubleConverter : JsonConverter<double>
{
    public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDouble();

    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
    {
        if (CompactNumber.Format(value) is { } text)
        {
            writer.WriteRawValue(text, skipInputValidation: true);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

internal sealed class CompactFloatConverter : JsonConverter<float>
{
    public override float Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetSingle();

    public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
    {
        if (float.IsFinite(value) && CompactNumber.Format(CompactNumber.Widen(value)) is { } text)
        {
            writer.WriteRawValue(text, skipInputValidation: true);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
