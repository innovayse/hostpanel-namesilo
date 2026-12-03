using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

/// <summary>
/// The one place the tests reach the files of the repository: where its root is, the manifest as written
/// and the changelog. The release and manifest tests read through it.
/// </summary>
internal static class RepositoryFiles
{
    /// <summary>
    /// The folder of the plugin project below the repository root.
    /// </summary>
    private const string ProjectFolder = "Innovayse.Hostpanel.Plugins.NameSilo";

    /// <summary>
    /// Finds the repository root: the nearest folder above the test output that holds a solution file.
    /// </summary>
    /// <returns>The repository root folder.</returns>
    /// <exception cref="InvalidOperationException">No solution file was found above the test output.</exception>
    public static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>
    /// Builds the path of a file below the repository root.
    /// </summary>
    /// <param name="parts">The folders and the file name.</param>
    /// <returns>The path.</returns>
    public static string Path(params string[] parts)
    {
        return System.IO.Path.Combine([Root(), .. parts]);
    }

    /// <summary>
    /// Builds the path of a file of the plugin project.
    /// </summary>
    /// <param name="parts">The folders below the project and the file name.</param>
    /// <returns>The path.</returns>
    public static string ProjectPath(params string[] parts)
    {
        return System.IO.Path.Combine([Root(), "src", ProjectFolder, .. parts]);
    }

    /// <summary>
    /// Reads the manifest as written in the repository.
    /// </summary>
    /// <returns>The manifest text.</returns>
    public static string ManifestText()
    {
        return File.ReadAllText(ProjectPath("plugin.json"));
    }

    /// <summary>
    /// Reads the manifest as written in the repository into a document.
    /// </summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ManifestDocument()
    {
        return JsonDocument.Parse(ManifestText());
    }
}
