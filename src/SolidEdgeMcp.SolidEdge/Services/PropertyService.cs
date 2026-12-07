// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SolidEdgeFramework;
using SolidEdgeMcp.Core;
using SolidEdgeMcp.SolidEdge.Com;
using SolidEdgeMcp.SolidEdge.Session;

namespace SolidEdgeMcp.SolidEdge.Services;

/// <summary>
/// Document properties by sets (SummaryInformation, ProjectInformation, Custom...).
/// Changes stay in the open document: it must be saved to keep them.
/// </summary>
public static class PropertyService
{
    public const string CustomSet = "Custom";

    private const string SaveNote = "Save the document (se_documents 'save') to keep the change.";

    public static object List(SeContext context, string? documentHandle, string? set)
    {
        SolidEdgeDocument document = context.GetDocument(documentHandle);
        var sets = (PropertySets)document.Properties;
        var result = new List<object>();
        int budget = context.MaxListItems;
        for (int i = 1, count = sets.Count; i <= count; i++)
        {
            Properties properties = sets.Item(i);
            if (set is not null && !string.Equals(properties.Name, set, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            int empty = 0;
            for (int j = 1; j <= properties.Count && budget > 0; j++, budget--)
            {
                Property property = properties.Item(j);
                // A property with no value (null or empty text) is counted, not listed; 0 and false are values.
                if (ValueOf(property) is { } value and not "")
                {
                    // Some sets have unnamed properties: they are identified by their position.
                    values[string.IsNullOrEmpty(property.Name) ? $"#{j}" : property.Name] = value;
                }
                else
                {
                    empty++;
                }
            }

            result.Add(new { set = properties.Name, count = properties.Count, empty = empty > 0 ? empty : (int?)null, properties = values });
        }

        if (set is not null && result.Count == 0)
        {
            throw ToolException.NotFound($"There is no property set named '{set}'.", "Omit 'set' to list all sets.");
        }

        return new { document = context.DocumentHandle(document), sets = result, truncated = budget <= 0 ? true : (bool?)null };
    }

    /// <summary>Changes an existing property; in the Custom set it creates it if it does not exist. The value is read back.</summary>
    public static object Set(SeContext context, string? documentHandle, string? set, string name, JsonElement value)
    {
        SolidEdgeDocument document = context.GetDocument(documentHandle);
        Entry entry = Write(Plan(document, set, [(name, value)]))[0];
        return new
        {
            set = entry.Set.Name,
            name = entry.Property!.Name,
            value = ValueOf(entry.Property),
            created = entry.Existing is null,
            note = SaveNote,
        };
    }

    /// <summary>
    /// Several properties in one call. Every name is resolved and every value converted before the first write; each write is
    /// read back, and if one fails the earlier ones are put back (a property created here is deleted).
    /// </summary>
    public static object SetMany(SeContext context, string? documentHandle, string? set, IReadOnlyDictionary<string, JsonElement> values)
    {
        if (values.Count == 0)
        {
            throw ToolException.InvalidArgument("'values' is empty.", "Give property names and values, e.g. {\"Title\":\"Bracket\",\"Revision\":\"B\"}.");
        }

        SolidEdgeDocument document = context.GetDocument(documentHandle);
        List<Entry> written = Write(Plan(document, set, [.. values.Select(v => (v.Key, v.Value))]));
        return new
        {
            count = written.Count,
            properties = written.Select(e => new { set = e.Set.Name, name = e.Property!.Name, value = ValueOf(e.Property), created = e.Existing is null }).ToList(),
            note = SaveNote,
        };
    }

    private sealed class Entry(string name, Properties set, Property? existing, object value)
    {
        public string Name { get; } = name;

        public Properties Set { get; } = set;

        public Property? Existing { get; } = existing;

        public object Value { get; } = value;

        /// <summary>The property after the write: the existing one, or the one created.</summary>
        public Property? Property { get; set; }

        /// <summary>The existing property is deleted and added again instead of being written (see <see cref="Plan"/>).</summary>
        public bool Replace { get; init; }
    }

    private static List<Entry> Plan(SolidEdgeDocument document, string? set, IReadOnlyList<(string Name, JsonElement Value)> requested)
    {
        var plan = new List<Entry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, JsonElement value) in requested)
        {
            // Without a set, the name of a standard property (Title, Subject, Comments, Project Name...) goes to the set that holds
            // it, as in File > Properties; any other name is a custom property. Found in an end-to-end run: 'Title' without a set
            // had made a custom property and left the document title empty.
            (Properties Set, Property Property)? standard = string.IsNullOrWhiteSpace(set) ? StandardProperty(document, name) : null;
            Properties properties = standard?.Set ?? FindSet(document, string.IsNullOrWhiteSpace(set) ? CustomSet : set);
            Property? existing = standard?.Property ?? Find(properties, name);
            if (!seen.Add($"{properties.Name}/{existing?.Name ?? name}"))
            {
                throw ToolException.InvalidArgument($"'{name}' appears twice in 'values' (names are not case sensitive).");
            }

            object converted;
            bool replace = false;
            if (existing is not null)
            {
                // Verified in Solid Edge 2026: 'Last Print Date' written in an open document disappears from its
                // SummaryInformation set, and saving the document then failed with RPC_E_SERVERFAULT. The dates of that set
                // (Total Editing Time, Last Print Date, Origination Date, Last Save Date: ids 10 to 13) are kept by Solid Edge;
                // the file property library writes them in the closed file without harm.
                if (string.Equals(properties.Name, "SummaryInformation", StringComparison.OrdinalIgnoreCase) && (IdOf(existing) is >= 10 and <= 13 || (IdOf(existing) is null && KeptDates.Contains(existing.Name, StringComparer.OrdinalIgnoreCase))))
                {
                    throw new ToolException("not_supported", $"Solid Edge keeps '{existing.Name}' itself: written in an open document it is removed from the document.",
                        "Close the document and write it to the file: se_properties set with 'path'.");
                }

                bool date = IsDate(existing);
                bool text = !date && IsText(existing);
                converted = date
                    ? ForProperty(ConvertValue(value), true, existing.Name)
                    : text ? TextOf(value) : ForNumber(value, RawValue(existing), existing.Name);
                if (!date && !text)
                {
                    // Verified in Solid Edge 2026: writing a new value to an existing integer or decimal custom property ends the
                    // Solid Edge process (RPC 0x800706BE; Property.Value set through se_com_set, outside this server); deleting the
                    // property and adding it again with the value works. The same write in another set cannot be replaced that way.
                    if (!string.Equals(properties.Name, CustomSet, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ToolException("not_supported", $"'{existing.Name}' holds a number in the '{properties.Name}' set: writing it in an open document is not safe.",
                            "Close the document and write it to the file: se_properties set with 'path'.");
                    }

                    replace = true;
                }
            }
            else if (string.Equals(properties.Name, CustomSet, StringComparison.OrdinalIgnoreCase))
            {
                converted = ConvertValue(value);
            }
            else
            {
                throw ToolException.NotFound($"'{name}' does not exist in the '{properties.Name}' set.",
                    $"Only the '{CustomSet}' set accepts new properties; list the existing ones with action 'list'.");
            }

            plan.Add(new Entry(existing?.Name ?? name, properties, existing, converted) { Replace = replace });
        }

        return plan;
    }

    private static List<Entry> Write(List<Entry> plan)
    {
        var done = new List<(Entry Entry, object? Previous)>();
        try
        {
            foreach (Entry entry in plan)
            {
                object? previous = entry.Existing is null ? null : RawValue(entry.Existing);
                object converted = entry.Value;
                if (entry.Replace)
                {
                    entry.Existing!.Delete();
                    // Recorded once the old property is gone: if the add fails, the put-back adds the old value again.
                    done.Add((entry, previous));
                    entry.Property = entry.Set.Add(entry.Name, converted);
                }
                else if (entry.Existing is { } existing)
                {
                    existing.set_Value(ref converted);
                    entry.Property = existing;
                }
                else
                {
                    entry.Property = entry.Set.Add(entry.Name, converted);
                }

                if (!entry.Replace)
                {
                    done.Add((entry, previous));
                }

                object? read = RawValue(entry.Property);
                if (!ReadBackMatches(entry.Value, read))
                {
                    throw new ToolException("value_rejected", $"'{entry.Property.Name}' reads '{Normalize(read)}' after writing '{Normalize(entry.Value)}'; the properties written in this call were put back.",
                        "Check the type of the property (action 'list'); a text property takes a string.");
                }
            }
        }
        catch (Exception ex) when (ex is ToolException || (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex)))
        {
            for (int i = done.Count - 1; i >= 0; i--)
            {
                PutBack(done[i].Entry, done[i].Previous);
            }

            if (ex is ToolException)
            {
                throw;
            }

            throw new ToolException("write_failed", $"Solid Edge did not take the value: {ComErrors.Unwrap(ex).Message.Trim()}; the properties written in this call were put back.",
                "Check the property name, its set and the type of its value.", ex);
        }

        return plan;
    }

    private static void PutBack(Entry entry, object? previous)
    {
        try
        {
            if (entry.Replace)
            {
                entry.Property?.Delete();
                entry.Set.Add(entry.Name, previous ?? "");
            }
            else if (entry.Existing is { } existing)
            {
                object value = previous ?? "";
                existing.set_Value(ref value);
            }
            else
            {
                entry.Property?.Delete();
            }
        }
        catch (Exception ex) when (Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex))
        {
            // The caller reports the original failure.
        }
    }

    public static object Delete(SeContext context, string? documentHandle, string name)
    {
        SolidEdgeDocument document = context.GetDocument(documentHandle);
        Properties properties = FindSet(document, CustomSet);
        Property property = Find(properties, name) ?? throw ToolException.NotFound($"There is no custom property '{name}'.");
        property.Delete();
        return new { deleted = name, set = CustomSet, note = "Save the document to keep the change." };
    }

    /// <summary>The property of that name in a set other than the custom one, if any.</summary>
    private static (Properties Set, Property Property)? StandardProperty(SolidEdgeDocument document, string name)
    {
        var sets = (PropertySets)document.Properties;
        for (int i = 1, count = sets.Count; i <= count; i++)
        {
            var candidate = (Properties)sets.Item(i);
            if (!string.Equals(candidate.Name, CustomSet, StringComparison.OrdinalIgnoreCase) && Find(candidate, name) is { } property)
            {
                return (candidate, property);
            }
        }

        return null;
    }

    private static Properties FindSet(SolidEdgeDocument document, string name)
    {
        var sets = (PropertySets)document.Properties;
        for (int i = 1, count = sets.Count; i <= count; i++)
        {
            Properties properties = sets.Item(i);
            if (string.Equals(properties.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return properties;
            }
        }

        throw ToolException.NotFound($"There is no property set named '{name}'.", "List the sets with action 'list'.");
    }

    private static Property? Find(Properties properties, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw ToolException.InvalidArgument("'name' is required.");
        }

        for (int i = 1, count = properties.Count; i <= count; i++)
        {
            Property property = properties.Item(i);
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property;
            }
        }

        return null;
    }

    private static object? ValueOf(Property property) => Normalize(RawValue(property));

    /// <summary>VT_FILETIME, the type of the date properties (Property.Type; verified for the dates of both summary sets).</summary>
    private const int FileTimeType = 64;

    private static readonly string[] KeptDates = ["Total Editing Time", "Last Print Date", "Origination Date", "Last Save Date"];

    private static bool IsDate(Property property)
    {
        try
        {
            return Convert.ToInt32(property.Type, CultureInfo.InvariantCulture) == FileTimeType || RawValue(property) is DateTime;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or FormatException)
        {
            return RawValue(property) is DateTime;
        }
    }

    /// <summary>VT_BSTR, VT_LPSTR or VT_LPWSTR (Property.Type; custom and standard text properties read 31), or a text value.</summary>
    private static bool IsText(Property property)
    {
        try
        {
            if (Convert.ToInt32(property.Type, CultureInfo.InvariantCulture) is 8 or 30 or 31)
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or FormatException)
        {
            // The value decides.
        }

        return RawValue(property) is string;
    }

    private static int? IdOf(Property property)
    {
        try
        {
            return Convert.ToInt32(property.Id(), CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static object? RawValue(Property property)
    {
        try
        {
            return property.get_Value();
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>A property value as the tools return it: dates in ISO 8601, numbers and texts as they are.</summary>
    internal static object? Normalize(object? value) => value switch
    {
        null or DBNull => null,
        DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
        string or bool or int or double or float or short or long or decimal => value,
        _ => System.Convert.ToString(value, CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// The value to write to a property (<paramref name="isDate"/> when it holds a date): a text for a date property is
    /// read as a date (ISO 8601, "2026-11-20" or "2026-11-20T10:30"), which the property takes and a text is not.
    /// </summary>
    internal static object ForProperty(object converted, bool isDate, string name) =>
        isDate && converted is string text
            ? DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime date)
                ? DateTime.SpecifyKind(date, DateTimeKind.Unspecified)
                : throw ToolException.InvalidArgument($"'{name}' is a date: '{text}' is not one.", "Give it in ISO 8601, e.g. 2026-11-20 or 2026-11-20T10:30.")
            : converted;

    /// <summary>
    /// The text to write to a text property. A number is written as given (108 becomes "108", 1.50 stays "1.50") and a boolean as
    /// "true" or "false": written as a number, Solid Edge leaves a text property empty.
    /// </summary>
    public static string TextOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => throw ToolException.InvalidArgument("'value' must be a string, number or boolean."),
    };

    /// <summary>Whether a property reads back what was written: dates to the second, numbers by value, texts exactly (no value reads as an empty text).</summary>
    public static bool ReadBackMatches(object expected, object? read) => expected switch
    {
        DateTime date => read is DateTime back && Math.Abs((back - date).TotalSeconds) < 1,
        string text => string.Equals(read as string ?? (read is null or DBNull ? "" : null), text, StringComparison.Ordinal),
        bool flag => read is bool other && other == flag,
        int or double => read is int or double or float or short or long && NearlyEqual(Convert.ToDouble(read, CultureInfo.InvariantCulture), Convert.ToDouble(expected, CultureInfo.InvariantCulture)),
        _ => true,
    };

    private static bool NearlyEqual(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));

    /// <summary>
    /// The value for a property that holds a number or a boolean (<paramref name="current"/>): a text that reads as one is
    /// converted, any other text is refused before anything is written, since Solid Edge would turn the property into a text.
    /// </summary>
    public static object ForNumber(JsonElement value, object? current, string name)
    {
        object converted = ConvertValue(value);
        if (converted is not string text || current is not (int or double or bool or short or long or float))
        {
            return converted;
        }

        string trimmed = text.Trim();
        object? parsed = current switch
        {
            bool => bool.TryParse(trimmed, out bool flag) ? (object)flag : null,
            int or short or long => int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole) ? (object)whole : null,
            _ => double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? (object)number : null,
        };
        return parsed ?? throw ToolException.InvalidArgument($"'{name}' holds {(current is bool ? "a boolean" : "a number")}: '{text}' is not one.",
            current is bool ? "Give true or false." : "Give a number.");
    }

    internal static object ConvertValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt32(out int integer) => integer,
        JsonValueKind.Number => value.GetDouble(),
        _ => throw ToolException.InvalidArgument("'value' must be a string, number or boolean."),
    };
}
