using System.Text.RegularExpressions;

namespace NutClient.Tests;

public class WorkflowTests
{
    [Theory]
    [InlineData("ci.yml")]
    [InlineData("release.yml")]
    public void PinExternalActionsAndRestrictDefaultToken(string name)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, ".github", "workflows")))
            root = root.Parent;
        Assert.NotNull(root);
        var workflow = File.ReadAllText(Path.Combine(root.FullName, ".github", "workflows", name))
            .ReplaceLineEndings("\n");
        var refs = Regex.Matches(workflow, @"uses:\s+([^\s]+)");
        Assert.NotEmpty(refs);
        foreach (Match action in refs)
            Assert.Matches(@"@[a-f0-9]{40}$", action.Groups[1].Value);
        Assert.Contains("\npermissions:\n  contents: read\n", workflow);
        Assert.Contains("persist-credentials: false", workflow);
        Assert.Equal(name == "release.yml" ? 1 : 0, Regex.Matches(workflow, "contents: write").Count);
    }
}
