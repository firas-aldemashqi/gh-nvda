namespace GhNvda.Contracts.Formatting;

/// <summary>
/// Decides when a progress bar may speak. Announcing every percent turns a download into noise, so the
/// policy announces at four points only, once each, and never backwards.
/// Pure logic, so the tests hold it still.
/// </summary>
public sealed class ProgressAnnouncementPolicy
{
    private readonly int[] _thresholds = { 25, 50, 75, 100 };
    private readonly HashSet<int> _announced = new();
    private int _highest = -1;

    /// <summary>True when this percentage is a milestone that has not been announced yet.</summary>
    public bool ShouldAnnounce(int percent)
    {
        if (percent < 0)
        {
            return false;
        }

        if (percent < _highest)
        {
            // A bar that goes backwards is a new operation, not a milestone.
            return false;
        }

        _highest = percent;

        foreach (var threshold in _thresholds)
        {
            if (percent >= threshold && _announced.Add(threshold))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The milestone this percentage reached, for the sentence that goes with it.</summary>
    public int MilestoneFor(int percent)
    {
        var milestone = 0;

        foreach (var threshold in _thresholds)
        {
            if (percent >= threshold)
            {
                milestone = threshold;
            }
        }

        return milestone;
    }

    /// <summary>Starts a new operation: every milestone may be announced again.</summary>
    public void Reset()
    {
        _announced.Clear();
        _highest = -1;
    }
}
