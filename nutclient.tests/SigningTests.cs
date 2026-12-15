using System.Text.RegularExpressions;

namespace NutClient.Tests;

public class SigningTests
{
    private static string Workflow()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, ".github", "workflows")))
            root = root.Parent;
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine(root.FullName, ".github", "workflows", "release.yml"))
            .ReplaceLineEndings("\n");
    }

    [Fact]
    public void OnlySigningJobCanRequestIdentity()
    {
        var yaml = Workflow();
        Assert.Single(Regex.Matches(yaml, "id-token: write"));
        var signing = yaml.Split("\n  sign:\n")[1].Split("\n  release:\n")[0];
        Assert.Contains("needs: build", signing);
        Assert.Contains("id-token: write", signing);
        Assert.DoesNotContain("contents: write", signing);
        Assert.DoesNotContain("actions/checkout", signing);
    }

    [Fact]
    public void ReleaseRequiresVerifiedArchivesAndSignedChecksums()
    {
        var yaml = Workflow();
        Assert.Contains("cosign sign-blob", yaml);
        Assert.Contains("cosign verify-blob", yaml);
        Assert.Contains("--certificate-identity \"$GITHUB_SERVER_URL/$GITHUB_WORKFLOW_REF\"", yaml);
        Assert.Contains("--certificate-oidc-issuer https://token.actions.githubusercontent.com", yaml);
        Assert.Contains("SHA256SUMS", yaml);
        var release = yaml.Split("\n  release:\n")[1];
        Assert.Contains("needs: sign", release);
        Assert.Contains("name: signed-release", release);
        Assert.Contains("fail_on_unmatched_files: true", release);
    }
}
