using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests;

/// <summary>The NameSilo logo is the official one, unaltered, wherever the repository shows it, and the listing images exist.</summary>
public sealed class BrandAssetsTests
{
    /// <summary>
    /// The SHA-256 of the icon file, the 201 by 201 frame of the NameSilo favicon written out as a PNG without any change
    /// to its pixels. A redrawn or recolored icon fails.
    /// </summary>
    private const string OfficialIconSha256 = "eccca8ed19a249964fd66a734890e3432365c07bde225a1bb9d8099df1574f67";

    /// <summary>
    /// The SHA-256 of the wordmark's paths, each written as its fill, a bar, its path data and a line feed, in the order the
    /// official file lists them. It pins the path data and the colors, so a redrawn or recolored logo fails.
    /// </summary>
    private const string OfficialLogoDigest = "34d029f918cec3bca36ad35f914bf06168933bc019f625e7c7d66c0fa4dd9c05";

    /// <summary>The design sources that show the logo.</summary>
    private static readonly string[] DesignSources =
    [
        "namesilo-cover.svg",
        "namesilo-1-hero.svg",
        "namesilo-2-settings.svg",
        "namesilo-3-domain.svg",
    ];

    /// <summary>Hashes the logo paths of an SVG file the way <see cref="OfficialLogoDigest"/> was made.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The lower case hexadecimal digest.</returns>
    private static string LogoDigest(string path)
    {
        // XDocument.Load refuses a DTD by default, so the file cannot pull in anything external.
        var document = XDocument.Load(path);
        var text = string.Concat(document.Descendants()
            .Where(element => element.Name.LocalName == "path")
            .Select(element => element.Attribute("fill")!.Value + "|" + element.Attribute("d")!.Value + "\n"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>The icon is the official favicon, unchanged.</summary>
    [Fact]
    public void Icon_TheFile_IsTheOfficialFaviconUnchanged()
    {
        var bytes = File.ReadAllBytes(RepositoryFiles.ProjectPath("assets", "icon.png"));

        Assert.Equal(OfficialIconSha256, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    /// <summary>Every design source carries the official path data and colors unchanged.</summary>
    [Fact]
    public void DesignSources_TheLogo_IsTheOfficialPathDataUnchanged()
    {
        foreach (var name in DesignSources)
        {
            Assert.Equal(OfficialLogoDigest, LogoDigest(RepositoryFiles.Path("design", name)));
        }
    }

    /// <summary>Every design source has its rendered WebP in the screenshots folder, the folder that ships.</summary>
    [Fact]
    public void Screenshots_EveryDesignSource_HasItsWebpImage()
    {
        foreach (var name in DesignSources)
        {
            var image = RepositoryFiles.Path("screenshots", System.IO.Path.GetFileNameWithoutExtension(name) + ".webp");
            Assert.True(File.Exists(image), image + " is missing");
            Assert.Equal("RIFF", Encoding.ASCII.GetString(File.ReadAllBytes(image), 0, 4));
        }
    }

    /// <summary>The readme names where the logo and the icon came from.</summary>
    [Fact]
    public void Readme_TheBrandSection_NamesTheSourcesOfTheArtwork()
    {
        var readme = File.ReadAllText(RepositoryFiles.Path("README.md"));

        Assert.Contains("https://www.namesilo.com/static/assets/img/logo-light.svg", readme, StringComparison.Ordinal);
        Assert.Contains("https://www.namesilo.com/favicon.ico", readme, StringComparison.Ordinal);
    }
}
