namespace soft.square.net.ModularBlazor.Abstractions;

/// <summary>
/// The address a text's link to a keyword's page is stored with: <c>/tags/{id}</c>. The id stays when the keyword is renamed
/// or its slug changes. It names no language and not the tenant's own tag prefix: the public site (Module.Site) adds the
/// language folder and the prefix, and goes on to the keyword's current address.
/// </summary>
public static class KeywordLinks
{
    /// <summary>The first part of every stored address, whatever prefix the tenant's tag pages have.</summary>
    public const string Prefix = "/tags/";

    /// <summary>The address stored for a keyword.</summary>
    /// <param name="id">The keyword's id, as <see cref="PickerCapabilities.Keyword"/> gives it.</param>
    public static string PathOf(string id) => Prefix + Uri.EscapeDataString(id);
}
