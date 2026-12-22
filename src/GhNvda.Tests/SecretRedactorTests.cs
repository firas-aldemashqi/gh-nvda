using GhNvda.Services.Logging;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The log is a plain file the user may paste anywhere. These tests prove a token cannot land in it,
/// which is the one rule the logging design may never break.
/// </summary>
public class SecretRedactorTests
{
    [Fact]
    public void ClassicTokenIsRemoved()
    {
        var text = SecretRedactor.Redact("Authorization failed for ghp_0123456789abcdefghijklmnopqrstuvwxyz");

        Assert.DoesNotContain("ghp_", text, StringComparison.Ordinal);
        Assert.Contains("[redacted]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FineGrainedTokenIsRemoved()
    {
        var text = SecretRedactor.Redact("token github_pat_11ABCDEFG0123456789_abcdefghijklmnop");

        Assert.DoesNotContain("github_pat_", text, StringComparison.Ordinal);
    }

    [Fact]
    public void BearerHeaderIsRemoved()
    {
        var text = SecretRedactor.Redact("sent Bearer abcdef1234567890 to the server");

        Assert.DoesNotContain("abcdef1234567890", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AssignedTokenIsRemoved()
    {
        var text = SecretRedactor.Redact("access_token=zzzz1111yyyy2222&scope=repo");

        Assert.DoesNotContain("zzzz1111yyyy2222", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OrdinaryTextSurvives()
    {
        var text = SecretRedactor.Redact("repo.list.load failed after 3 attempts");

        Assert.Equal("repo.list.load failed after 3 attempts", text);
    }

    [Fact]
    public void LongTextIsCapped()
    {
        var text = SecretRedactor.Redact(new string('a', SecretRedactor.MaxLength + 500));

        Assert.True(text.Length <= SecretRedactor.MaxLength + 5);
    }
}
