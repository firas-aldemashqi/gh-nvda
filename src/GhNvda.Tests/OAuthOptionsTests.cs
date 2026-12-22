using GhNvda.Services.Auth;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The client id a build signs in as. The app has to sign in on a machine where nobody set anything, so a
/// build carries the GhNvda OAuth app's id as its default, and the environment variable is an override for
/// a build that belongs to a different app. The id is public: it identifies the app, and the device flow
/// needs no client secret.
/// </summary>
public class OAuthOptionsTests
{
    [Fact]
    public void ABuildWithNothingConfiguredSignsInAsTheGhNvdaApp()
    {
        var options = new GitHubOAuthOptions(GitHubOAuthOptions.Resolve(null));

        Assert.Equal(GitHubOAuthOptions.DefaultClientId, options.ClientId);
        Assert.True(options.HasClientId);
        Assert.False(string.IsNullOrWhiteSpace(GitHubOAuthOptions.DefaultClientId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyOverrideFallsBackToTheBuiltInId(string? configured)
    {
        Assert.Equal(GitHubOAuthOptions.DefaultClientId, GitHubOAuthOptions.Resolve(configured));
    }

    [Fact]
    public void AConfiguredOverrideWinsOverTheBuiltInId()
    {
        Assert.Equal("Iv1abcdef01234567", GitHubOAuthOptions.Resolve("Iv1abcdef01234567"));
        Assert.Equal("Iv1abcdef01234567", GitHubOAuthOptions.Resolve("  Iv1abcdef01234567  "));
    }

    [Fact]
    public void TheProcessStartsConfiguredOnAMachineWithNoEnvironmentVariable()
    {
        // Whatever this machine has, a sign-in can start: the variable, or the built-in default.
        var options = GitHubOAuthOptions.FromEnvironment();

        Assert.True(options.HasClientId);
        Assert.False(string.IsNullOrWhiteSpace(options.ClientId));
    }

    [Fact]
    public void TheBuiltInIdIsAClientIdAndNotASecret()
    {
        // GitHub's OAuth app client ids start with Ov23 (or the older Iv1); a client *secret* is a
        // different value that must never appear in this repository.
        Assert.StartsWith("Ov23", GitHubOAuthOptions.DefaultClientId, StringComparison.Ordinal);
        Assert.True(GitHubOAuthOptions.DefaultClientId.Length >= 16, "the built-in id looks truncated");
        Assert.DoesNotContain("secret", GitHubOAuthOptions.DefaultClientId, StringComparison.OrdinalIgnoreCase);
    }
}
