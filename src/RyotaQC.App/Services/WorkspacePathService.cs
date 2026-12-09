using System.IO;

namespace RyotaQC.App.Services;

public static class WorkspacePathService
{
    public static bool IsPortable => File.Exists(Path.Combine(AppContext.BaseDirectory, "RyotaQC.portable"));

    public static bool IsSourceCheckout(string workspaceRoot) =>
        !string.IsNullOrWhiteSpace(workspaceRoot) &&
        File.Exists(Path.Combine(workspaceRoot, "src", "RyotaQC.App", "RyotaQC.App.csproj"));

    public static string GetWritableAppDataRoot()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            return Path.Combine(localAppData, "RyotaQC");
        }

        return Path.Combine(Path.GetTempPath(), "RyotaQC");
    }

    public static string GetWritableTempFolder()
    {
        var candidates = new[]
        {
            Path.Combine(GetWritableAppDataRoot(), "temp"),
            Path.Combine(Path.GetTempPath(), "RyotaQC")
        };

        foreach (var dir in candidates)
        {
            try
            {
                Directory.CreateDirectory(dir);
                return dir;
            }
            catch
            {
                // Try next fallback folder.
            }
        }

        return Path.GetTempPath();
    }

    public static string FindWorkspaceRoot()
    {
        var candidates = new[]
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        };

        foreach (var candidate in candidates)
        {
            var root = WalkUpToWorkspace(candidate);
            if (!string.IsNullOrWhiteSpace(root))
            {
                return root;
            }
        }

        return AppContext.BaseDirectory;
    }

    /// <summary>Returns the absolute path to the bundled tools/ folder.</summary>
    public static string FindToolsRoot()
    {
        return Path.Combine(FindWorkspaceRoot(), "tools");
    }

    private static string? WalkUpToWorkspace(string startDirectory)
    {
        if (string.IsNullOrWhiteSpace(startDirectory))
        {
            return null;
        }

        DirectoryInfo? directory;
        try
        {
            directory = new DirectoryInfo(startDirectory);
        }
        catch
        {
            return null;
        }

        var hops = 0;

        while (directory is not null && hops < 10)
        {
            try
            {
                var toolsPath = Path.Combine(directory.FullName, "tools");
                if (Directory.Exists(toolsPath))
                {
                    return directory.FullName;
                }
            }
            catch
            {
                // Ignore directories that cannot be inspected.
            }

            directory = directory.Parent;
            hops++;
        }

        return null;
    }
}
