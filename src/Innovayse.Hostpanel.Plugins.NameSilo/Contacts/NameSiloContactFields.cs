using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Contacts;

/// <summary>
/// Maps a <see cref="RegistrarContact"/> to the contact parameters of <c>registerDomain</c>, <c>transferDomain</c> and
/// <c>contactAdd</c> (<c>fn</c>, <c>ln</c>, <c>ad</c>, ...), with the documented length limits, and back from a
/// <c>contactList</c> entry. A contact that breaks a limit is refused before any request, because NameSilo would
/// otherwise silently use the account's default profile (reply 302).
/// </summary>
internal static partial class NameSiloContactFields
{
    /// <summary>The registry specific attributes NameSilo accepts as contact parameters (.US, .CA and .EU).</summary>
    public static readonly IReadOnlySet<string> ExtendedKeys =
        new HashSet<string>(["usnc", "usap", "calf", "caln", "caag", "cawd", "eucs"], StringComparer.Ordinal);

    /// <summary>The longest value of any registry specific attribute the plugin passes on.</summary>
    private const int MaxExtendedLength = 16;

    /// <summary>Builds the contact parameters, or answers <see langword="null"/> when the contact breaks a documented limit.</summary>
    /// <param name="contact">The contact.</param>
    /// <param name="extended">The registry specific attributes; keys outside <see cref="ExtendedKeys"/> are refused.</param>
    /// <returns>The parameters, or <see langword="null"/>.</returns>
    public static List<KeyValuePair<string, string>>? ToParameters(
        RegistrarContact contact,
        IReadOnlyDictionary<string, string> extended)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(extended);

        List<KeyValuePair<string, string>> fields = [];
        var valid =
            Required(fields, "fn", contact.FirstName, 32)
            && Required(fields, "ln", contact.LastName, 32)
            && Required(fields, "ad", contact.Address1, 128)
            && Required(fields, "cy", contact.City, 64)
            && Required(fields, "st", contact.State, 64)
            && Required(fields, "zp", contact.PostalCode, 16)
            && Country(fields, contact.Country)
            && Email(fields, contact.Email)
            && Phone(fields, contact)
            && Optional(fields, "cp", contact.Organization, 64)
            && Optional(fields, "ad2", contact.Address2, 128);

        if (!valid)
        {
            return null;
        }

        foreach (var (key, value) in extended)
        {
            if (!ExtendedKeys.Contains(key) || !Optional(fields, key, value, MaxExtendedLength))
            {
                return null;
            }
        }

        return fields;
    }

    /// <summary>Reads one <c>contactList</c> entry.</summary>
    /// <param name="entry">The <c>contact</c> object.</param>
    /// <returns>The contact, or <see langword="null"/> when a required field is missing.</returns>
    public static RegistrarContact? FromEntry(JsonElement entry)
    {
        var first = NameSiloJson.Text(entry, "first_name");
        var last = NameSiloJson.Text(entry, "last_name");
        var email = NameSiloJson.Text(entry, "email");
        var phone = NameSiloJson.Text(entry, "phone");
        var address = NameSiloJson.Text(entry, "address");
        var city = NameSiloJson.Text(entry, "city");
        var country = NameSiloJson.Text(entry, "country");
        if (first is null || last is null || email is null || phone is null || address is null || city is null || country is null)
        {
            return null;
        }

        return new RegistrarContact(
            first,
            last,
            Blank(NameSiloJson.Text(entry, "company")),
            email,
            phone,
            address,
            Blank(NameSiloJson.Text(entry, "address2")),
            city,
            NameSiloJson.Text(entry, "state") ?? string.Empty,
            NameSiloJson.Text(entry, "zip") ?? string.Empty,
            country.ToUpperInvariant());
    }

    /// <summary>Tells whether two contacts hold the same details, ignoring case and surrounding spaces.</summary>
    /// <param name="left">One contact.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true"/> when every field matches.</returns>
    public static bool SameDetails(RegistrarContact left, RegistrarContact right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return Same(left.FirstName, right.FirstName)
            && Same(left.LastName, right.LastName)
            && Same(left.Organization, right.Organization)
            && Same(left.Email, right.Email)
            && Same(PhoneText(left), PhoneText(right))
            && Same(left.Address1, right.Address1)
            && Same(left.Address2, right.Address2)
            && Same(left.City, right.City)
            && Same(left.State, right.State)
            && Same(left.PostalCode, right.PostalCode)
            && Same(left.Country, right.Country);
    }

    /// <summary>Compares two optional texts.</summary>
    /// <param name="left">One text.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    private static bool Same(string? left, string? right)
    {
        return string.Equals((left ?? string.Empty).Trim(), (right ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Turns an empty text into <see langword="null"/>.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The text or <see langword="null"/>.</returns>
    private static string? Blank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>Adds a required field within its length.</summary>
    /// <param name="fields">The parameters.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The value.</param>
    /// <param name="maxLength">The documented limit.</param>
    /// <returns><see langword="false"/> when the value is missing or too long.</returns>
    private static bool Required(List<KeyValuePair<string, string>> fields, string name, string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > maxLength || trimmed.Any(char.IsControl))
        {
            return false;
        }

        fields.Add(new(name, trimmed));
        return true;
    }

    /// <summary>Adds an optional field within its length, or nothing when it is empty.</summary>
    /// <param name="fields">The parameters.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The value.</param>
    /// <param name="maxLength">The documented limit.</param>
    /// <returns><see langword="false"/> when the value is too long.</returns>
    private static bool Optional(List<KeyValuePair<string, string>> fields, string name, string? value, int maxLength)
    {
        return string.IsNullOrWhiteSpace(value) || Required(fields, name, value, maxLength);
    }

    /// <summary>Adds the two letter country code.</summary>
    /// <param name="fields">The parameters.</param>
    /// <param name="country">The country code.</param>
    /// <returns><see langword="false"/> when it is not two letters.</returns>
    private static bool Country(List<KeyValuePair<string, string>> fields, string? country)
    {
        var code = country?.Trim().ToUpperInvariant();
        if (code is null || !CountryCode().IsMatch(code))
        {
            return false;
        }

        fields.Add(new("ct", code));
        return true;
    }

    /// <summary>Adds the e-mail address.</summary>
    /// <param name="fields">The parameters.</param>
    /// <param name="email">The address.</param>
    /// <returns><see langword="false"/> when it is not a plain address within 128 characters.</returns>
    private static bool Email(List<KeyValuePair<string, string>> fields, string? email)
    {
        var trimmed = email?.Trim();
        if (string.IsNullOrEmpty(trimmed)
            || !MailAddress.TryCreate(trimmed, out var parsed)
            || !string.Equals(parsed.Address, trimmed, StringComparison.Ordinal))
        {
            return false;
        }

        return Required(fields, "em", trimmed, 128);
    }

    /// <summary>
    /// Answers the phone number text of a contact: the structured number the host validated, formatted as <c>+CC.NSN</c>, and
    /// only when the host sent none the stored text.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The text, which may be empty.</returns>
    private static string PhoneText(RegistrarContact contact)
    {
        return contact.PhoneNumber?.ToEpp() ?? contact.Phone ?? string.Empty;
    }

    /// <summary>Adds the phone number in the documented <c>+CC.NSN</c> format.</summary>
    /// <param name="fields">The parameters.</param>
    /// <param name="contact">The contact; its structured number is preferred over its stored text.</param>
    /// <returns><see langword="false"/> when the number is not in that format.</returns>
    private static bool Phone(List<KeyValuePair<string, string>> fields, RegistrarContact contact)
    {
        var text = PhoneText(contact).Trim();
        if (!PhoneNumber().IsMatch(text))
        {
            return false;
        }

        return Required(fields, "ph", text, 32);
    }

    /// <summary>A two letter country code.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex CountryCode();

    /// <summary>A phone number as <c>+CC.NSN</c>.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^\+[0-9]{1,3}\.[0-9]{4,14}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PhoneNumber();
}
