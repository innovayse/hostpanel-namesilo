using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Configuration;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests;

/// <summary>
/// The shipped <c>plugin.json</c> against the code: what it declares is what the plugin class is, reads and needs.
/// </summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// The first host release that ships the pinned <c>Hostpanel.Sdk</c> 3.19.0: the row (3.19.0, 0.12.0) of the SDK's
    /// <c>PluginSdkHostReleases</c> table. Move it together with the SDK pin in <c>Directory.Packages.props</c>.
    /// </summary>
    private const string FirstHostWithPinnedSdk = "0.12.0";

    /// <summary>
    /// The minor version of the pinned <c>Hostpanel.Sdk</c> 3.19.0.
    /// </summary>
    private const int PinnedSdkMinor = 19;

    /// <summary>
    /// The settings that hold a credential and must be stored encrypted by the host.
    /// </summary>
    private static readonly string[] SecretKeys = ["apiKey"];

    /// <summary>
    /// The serializer options that read the manifest the way the SDK does.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Reads the shipped manifest into the SDK model.
    /// </summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        return JsonSerializer.Deserialize<PluginManifest>(RepositoryFiles.ManifestText(), Options)
            ?? throw new InvalidOperationException("The manifest did not read.");
    }

    /// <summary>
    /// The manifest is a version 2 registrar plugin with the id the code uses.
    /// </summary>
    [Fact]
    public void Manifest_TheShippedFile_DeclaresAV2RegistrarPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Registrar, manifest.Type);
        Assert.Equal(NameSiloDefaults.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("1.0", manifest.SdkVersion);
    }

    /// <summary>
    /// The entry point is the registrar plugin class of the plugin assembly.
    /// </summary>
    [Fact]
    public void Manifest_TheEntryPoint_IsTheRegistrarPlugin()
    {
        var manifest = Load();

        var type = typeof(NameSiloRegistrarPlugin).Assembly.GetType(manifest.EntryPoint);

        Assert.Equal(typeof(NameSiloRegistrarPlugin), type);
        Assert.True(typeof(IRegistrarOperationsPlugin).IsAssignableFrom(type));
    }

    /// <summary>
    /// The callback routes follow the SDK's rule: no permission and no streaming.
    /// </summary>
    [Fact]
    public void Manifest_TheCallbacks_FollowTheSdkRule()
    {
        Assert.Empty(Load().Api.CallbackProblems());
    }

    /// <summary>
    /// The plugin needs the first host release that ships the SDK it is built against, and names that SDK.
    /// </summary>
    [Fact]
    public void Manifest_TheMinimumHost_IsTheFirstHostShippingThePinnedSdk()
    {
        using var manifest = RepositoryFiles.ManifestDocument();

        Assert.Equal(FirstHostWithPinnedSdk, manifest.RootElement.GetProperty("minHostVersion").GetString());
        Assert.Equal("3.19.0", manifest.RootElement.GetProperty("sdkPackageVersion").GetString());
    }

    /// <summary>
    /// The plugin is built against the pinned SDK, so the minimum host above is the right one.
    /// </summary>
    [Fact]
    public void Plugin_TheAssembly_IsBuiltAgainstThePinnedSdk()
    {
        var sdk = typeof(NameSiloRegistrarPlugin).Assembly.GetReferencedAssemblies()
            .Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version?.Major);
        Assert.Equal(PinnedSdkMinor, sdk.Version?.Minor);
    }

    /// <summary>
    /// The version of the manifest is the version of the assembly.
    /// </summary>
    [Fact]
    public void Manifest_TheVersion_MatchesTheAssembly()
    {
        var assemblyVersion = typeof(NameSiloRegistrarPlugin).Assembly.GetName().Version
            ?? throw new InvalidOperationException("The assembly has no version.");

        Assert.Equal(
            Version.Parse(Load().Version),
            new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build));
    }

    /// <summary>
    /// Every credential is a required secret setting, so the host stores it encrypted and never shows it again.
    /// </summary>
    [Fact]
    public void Manifest_TheCredentials_AreRequiredSecrets()
    {
        var settings = Load().GetSettings().ToDictionary(s => s.Key);

        foreach (var key in SecretKeys)
        {
            Assert.Equal(PluginSettingType.Secret, settings[key].Type);
            Assert.True(settings[key].Required, $"The secret setting {key} must be required.");
        }
    }

    /// <summary>
    /// A select setting that has a default defaults to one of its options.
    /// </summary>
    [Fact]
    public void Manifest_TheSelectDefaults_AreOptions()
    {
        var selects = Load().GetSettings().Where(s => s.Type == PluginSettingType.Select && s.Default is not null);
        foreach (var setting in selects)
        {
            Assert.Contains(setting.Default, setting.Options.Select(o => o.Value));
        }
    }

    /// <summary>
    /// Every label and description of a setting is a key of the English locale.
    /// </summary>
    [Fact]
    public void Manifest_TheSettingTexts_AreKeysOfTheEnglishLocale()
    {
        var manifest = Load();

        foreach (var setting in manifest.GetSettings())
        {
            Assert.Contains(setting.Label, manifest.Locales["en"].Keys);
            if (setting.Description is not null)
            {
                Assert.Contains(setting.Description, manifest.Locales["en"].Keys);
            }
        }
    }

    /// <summary>
    /// The icon the manifest names ships beside it and is a square PNG of at least 32 pixels.
    /// </summary>
    [Fact]
    public void Manifest_TheIcon_IsASquarePngInsideThePackage()
    {
        using var manifest = RepositoryFiles.ManifestDocument();
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal("assets/icon.png", icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString());

        var bytes = File.ReadAllBytes(RepositoryFiles.ProjectPath(icon!.Split('/')));
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.Equal(signature, bytes[..signature.Length]);
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        Assert.Equal(width, height);
        Assert.True(width >= 32);
    }
}
