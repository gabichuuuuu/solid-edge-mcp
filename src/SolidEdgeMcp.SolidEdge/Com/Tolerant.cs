// Copyright (c) 2026 Gabriel Spoleto Couto
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

namespace SolidEdgeMcp.SolidEdge.Com;

/// <summary>
/// Reads that skip an element Solid Edge refuses (E_INVALIDARG on one annotation of a sheet failed a whole list) and count it
/// by kind, so a list returns what it can read and says what it could not.
/// </summary>
public static class Tolerant
{
    /// <summary>An argument or member failure of the API; Solid Edge being gone is not skippable.</summary>
    public static bool IsSkippable(Exception ex) => Late.IsMemberFailure(ex) && !ComErrors.IsGone(ex);

    /// <summary>Runs <paramref name="read"/>; a skippable failure adds one to <paramref name="unreadable"/>[kind] and returns false.</summary>
    public static bool TryRead<T>(string kind, Func<T> read, Func<Exception, bool> skippable, IDictionary<string, int> unreadable, out T? value)
    {
        try
        {
            value = read();
            return true;
        }
        catch (Exception ex) when (skippable(ex))
        {
            unreadable[kind] = unreadable.TryGetValue(kind, out int n) ? n + 1 : 1;
            value = default;
            return false;
        }
    }

    /// <summary>
    /// The items 1..count of a collection. A count that cannot be read counts as one unreadable element of the kind and gives
    /// no items; an item that cannot be read is skipped and counted.
    /// </summary>
    public static List<T> Items<T>(string kind, Func<int> count, Func<int, T?> item, Func<Exception, bool> skippable, IDictionary<string, int> unreadable)
        where T : class
    {
        var items = new List<T>();
        if (!TryRead(kind, count, skippable, unreadable, out int total))
        {
            return items;
        }

        for (int i = 1; i <= total; i++)
        {
            if (TryRead(kind, () => item(i), skippable, unreadable, out T? value) && value is not null)
            {
                items.Add(value);
            }
        }

        return items;
    }
}
