using System.Globalization;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>
/// Tolerant readers for the NameSilo JSON replies. The documented samples show the same field as a number on one page and
/// as a string on another (<c>order_amount</c>, <c>ttl</c>), and a list of one item as a bare object
/// (<c>unavailable</c>), so every read accepts both shapes and answers <see langword="null"/> for anything else.
/// </summary>
internal static class NameSiloJson
{
    /// <summary>The date format of <c>created</c> and <c>expires</c>.</summary>
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Reads a member as text, from a string or a number.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The text, or <see langword="null"/> when it is absent or of another kind.</returns>
    public static string? Text(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    /// <summary>Reads a member as a whole number, from a number or a numeric string.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static int? Integer(JsonElement element, string name)
    {
        return int.TryParse(Text(element, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary>Reads a member as a decimal amount, from a number or a numeric string.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The amount, or <see langword="null"/>.</returns>
    public static decimal? Amount(JsonElement element, string name)
    {
        return decimal.TryParse(Text(element, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary>Reads a <c>yyyy-MM-dd</c> date as midnight UTC.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The date, or <see langword="null"/>.</returns>
    public static DateTimeOffset? Date(JsonElement element, string name)
    {
        var text = Text(element, name);

        return DateTime.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc))
            : null;
    }

    /// <summary>Reads a <c>Yes</c>/<c>No</c> flag.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The flag, or <see langword="null"/> when it is neither.</returns>
    public static bool? Flag(JsonElement element, string name)
    {
        var text = Text(element, name);
        if (string.Equals(text, "Yes", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(text, "No", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return null;
    }

    /// <summary>Reads a member that is a list, or a single object standing for a list of one.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The items; empty when the member is absent.</returns>
    public static IReadOnlyList<JsonElement> Items(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return [];
        }

        return value.ValueKind switch
        {
            JsonValueKind.Array => [.. value.EnumerateArray()],
            JsonValueKind.Object or JsonValueKind.String => [value],
            _ => [],
        };
    }

    /// <summary>Reads every text of a member that is a string or a list of strings.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The texts; empty when the member is absent.</returns>
    public static IReadOnlyList<string> Texts(JsonElement element, string name)
    {
        List<string> texts = [];
        foreach (var item in Items(element, name))
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } text)
            {
                texts.Add(text);
            }
        }

        return texts;
    }
}
