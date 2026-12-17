namespace MarketMind.Api.Composition;

/// <summary>Finds the repository root that holds samples/ and data/ paths.</summary>
public static class WorkspaceLocator
{
    public static string Resolve(IConfiguration configuration, string contentRootPath)
    {
        var configured = Environment.GetEnvironmentVariable("MARKETMIND_WORKSPACE_ROOT")
            ?? configuration["MarketMind:WorkspaceRoot"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        DirectoryInfo? current = new(contentRootPath);
        for (var depth = 0; depth < 10 && current is not null; depth++, current = current.Parent)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "samples")))
            {
                return current.FullName;
            }
        }

        return contentRootPath;
    }
}
