using GhNvda.Contracts.Navigation;

namespace GhNvda.Services.Navigation;

/// <summary>
/// Back and forward over navigation entries. The stacks keep the whole entry, not just the screen id, so
/// returning to a place also returns focus to the element the user was on.
/// It lives here, not in the app, because it is pure logic with no window in it, and the tests run it.
/// </summary>
public sealed class NavigationService : INavigationService
{
    private readonly Stack<NavigationEntry> _back = new();
    private readonly Stack<NavigationEntry> _forward = new();

    /// <inheritdoc />
    public NavigationEntry? Current { get; private set; }

    /// <inheritdoc />
    public bool CanGoBack => _back.Count > 0;

    /// <inheritdoc />
    public bool CanGoForward => _forward.Count > 0;

    /// <inheritdoc />
    public event EventHandler<NavigationEntry?>? CurrentChanged;

    /// <inheritdoc />
    public Task NavigateAsync(NavigationEntry entry, CancellationToken ct)
    {
        if (Current is not null)
        {
            _back.Push(Current);
        }

        _forward.Clear();
        SetCurrent(entry);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task GoBackAsync(CancellationToken ct)
    {
        if (_back.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (Current is not null)
        {
            _forward.Push(Current);
        }

        SetCurrent(_back.Pop());
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task GoForwardAsync(CancellationToken ct)
    {
        if (_forward.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (Current is not null)
        {
            _back.Push(Current);
        }

        SetCurrent(_forward.Pop());
        return Task.CompletedTask;
    }

    /// <summary>
    /// Remembers which element the user is on inside the current place, so a later back or forward step
    /// lands on that element rather than at the top of the screen. It does not raise
    /// <see cref="CurrentChanged"/>: nothing is being navigated to, so no screen should reload.
    /// </summary>
    public void RecordFocus(string? elementId)
    {
        if (Current is null || string.Equals(Current.FocusElementId, elementId, StringComparison.Ordinal))
        {
            return;
        }

        Current = Current with { FocusElementId = elementId };
    }

    private void SetCurrent(NavigationEntry entry)
    {
        Current = entry;
        CurrentChanged?.Invoke(this, entry);
    }
}
