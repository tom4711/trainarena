using System.Text.RegularExpressions;

namespace TrainArena.Tests;

/// <summary>Links between the Markdown files of the repository lead somewhere (#118).</summary>
public class DocumentationLinksTests
{
    [Fact]
    public void RelativeLinks_PointToExistingFiles()
    {
        var root = RepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories)
            .Append(Path.Combine(root, "README.md"));

        var dead =
            from file in files
            let text = Regex.Replace(File.ReadAllText(file), "```.*?```", "", RegexOptions.Singleline)
            from Match link in Regex.Matches(text, @"\]\(([^)#\s]+)[^)]*\)")
            let target = link.Groups[1].Value
            where !target.Contains(':', StringComparison.Ordinal)
                && !Path.Exists(Path.Combine(Path.GetDirectoryName(file)!, target))
            select $"{Path.GetRelativePath(root, file)}: {target}";

        Assert.Empty(dead);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "TrainArena.sln")))
        {
            directory = directory.Parent;
        }

        return directory.FullName;
    }
}
