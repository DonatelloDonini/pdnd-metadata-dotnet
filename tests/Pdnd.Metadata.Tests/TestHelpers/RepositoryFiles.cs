// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
namespace Pdnd.Metadata.Tests.TestHelpers;

/// <summary>Reads repository files that are not copied to the test output directory.</summary>
internal static class RepositoryFiles
{
    public static string ReadAllText(params string[] relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine([directory.FullName, .. relativePath]);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
        }

        throw new FileNotFoundException(
            $"Could not locate {string.Join('/', relativePath)} by walking up from the test output directory.");
    }
}
