using GhNvda.Contracts.Formatting;
using Xunit;

namespace GhNvda.Tests;

/// <summary>A progress bar may speak four times, once per milestone, and never in a loop.</summary>
public class ProgressAnnouncementPolicyTests
{
    [Fact]
    public void OnlyTheFourMilestonesAnnounce()
    {
        var policy = new ProgressAnnouncementPolicy();
        var announced = new List<int>();

        for (var percent = 0; percent <= 100; percent++)
        {
            if (policy.ShouldAnnounce(percent))
            {
                announced.Add(percent);
            }
        }

        Assert.Equal(new[] { 25, 50, 75, 100 }, announced);
    }

    [Fact]
    public void AMilestoneIsAnnouncedOnce()
    {
        var policy = new ProgressAnnouncementPolicy();

        Assert.True(policy.ShouldAnnounce(25));
        Assert.False(policy.ShouldAnnounce(25));
        Assert.False(policy.ShouldAnnounce(30));
        Assert.True(policy.ShouldAnnounce(50));
    }

    [Fact]
    public void GoingBackwardsAnnouncesNothing()
    {
        var policy = new ProgressAnnouncementPolicy();

        Assert.True(policy.ShouldAnnounce(50));
        Assert.False(policy.ShouldAnnounce(10));
    }

    [Fact]
    public void AResetStartsANewOperation()
    {
        var policy = new ProgressAnnouncementPolicy();

        Assert.True(policy.ShouldAnnounce(100));
        policy.Reset();
        Assert.True(policy.ShouldAnnounce(25));
    }

    [Theory]
    [InlineData(24, 0)]
    [InlineData(25, 25)]
    [InlineData(49, 25)]
    [InlineData(100, 100)]
    public void TheMilestoneForAPercentageIsTheLastThresholdReached(int percent, int expected)
    {
        Assert.Equal(expected, new ProgressAnnouncementPolicy().MilestoneFor(percent));
    }
}
