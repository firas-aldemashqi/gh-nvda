using GhNvda.Contracts.Models;
using GhNvda.Services.Notifications;
using GhNvda.Services.Settings;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The Windows-notification behaviour, which is the part of that feature that can be proven without
/// Windows: one announcement per new notification, none for what was already announced, none for what is
/// already read, none on the first poll of a new account, and nothing at all while the switch is off or
/// the machine has no registered app identity.
/// </summary>
public class NotificationWatcherTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));

    [Fact]
    public async Task TheFirstPollRecordsWhatIsThereAndAnnouncesNoneOfIt()
    {
        var service = new FakeService(Notification("1"), Notification("2"));
        var publisher = new FakePublisher();
        var store = new MemoryStore();
        var watcher = Create(service, publisher, store);

        await watcher.LoadAsync("octocat", CancellationToken.None);
        var announced = await watcher.PollOnceAsync(CancellationToken.None);

        Assert.Equal(0, announced);
        Assert.Empty(publisher.Published);
        Assert.True(store.State.HasPolledBefore);
        Assert.True(store.State.IsKnown("1"));
        Assert.True(store.State.IsKnown("2"));
    }

    [Fact]
    public async Task ANewNotificationIsAnnouncedOnceAndNeverAgain()
    {
        var service = new FakeService(Notification("1"));
        var publisher = new FakePublisher();
        var store = new MemoryStore();
        var watcher = Create(service, publisher, store);

        await watcher.LoadAsync("octocat", CancellationToken.None);
        await watcher.PollOnceAsync(CancellationToken.None);

        service.Items.Add(Notification("2"));

        Assert.Equal(1, await watcher.PollOnceAsync(CancellationToken.None));
        Assert.Equal(0, await watcher.PollOnceAsync(CancellationToken.None));
        Assert.Equal(new[] { "2" }, publisher.Published.Select(row => row.Id));
    }

    [Fact]
    public async Task ANotificationThatIsAlreadyReadIsNeverAnnounced()
    {
        var service = new FakeService(Notification("1"));
        var publisher = new FakePublisher();
        var store = new MemoryStore();
        var watcher = Create(service, publisher, store);

        await watcher.LoadAsync("octocat", CancellationToken.None);
        await watcher.PollOnceAsync(CancellationToken.None);

        service.Items.Add(Notification("2", unread: false));

        Assert.Equal(0, await watcher.PollOnceAsync(CancellationToken.None));
        Assert.Empty(publisher.Published);
    }

    [Fact]
    public async Task ARestartDoesNotRepeatWhatWasAlreadyAnnounced()
    {
        var service = new FakeService(Notification("1"));
        var publisher = new FakePublisher();
        var store = new MemoryStore();

        var first = Create(service, publisher, store);
        await first.LoadAsync("octocat", CancellationToken.None);
        await first.PollOnceAsync(CancellationToken.None);
        first.Stop();

        var second = Create(service, publisher, store);
        await second.LoadAsync("octocat", CancellationToken.None);

        Assert.Equal(0, await second.PollOnceAsync(CancellationToken.None));
        Assert.Empty(publisher.Published);
    }

    [Fact]
    public async Task NothingIsAnnouncedWhileTheSwitchIsOff()
    {
        var service = new FakeService(Notification("1"));
        var publisher = new FakePublisher();
        var store = new MemoryStore();
        var enabled = false;
        var watcher = Create(service, publisher, store, () => enabled);

        await watcher.LoadAsync("octocat", CancellationToken.None);

        Assert.Equal(0, await watcher.PollOnceAsync(CancellationToken.None));
        Assert.Equal(0, service.Calls);
        Assert.Empty(publisher.Published);

        enabled = true;

        // The first poll after the switch goes on is still a first poll: it records and announces nothing.
        Assert.Equal(0, await watcher.PollOnceAsync(CancellationToken.None));

        service.Items.Add(Notification("2"));

        Assert.Equal(1, await watcher.PollOnceAsync(CancellationToken.None));
        Assert.Equal(new[] { "2" }, publisher.Published.Select(row => row.Id));
    }

    [Fact]
    public async Task NothingIsAnnouncedOnAMachineWithoutTheRegisteredAppIdentity()
    {
        var service = new FakeService(Notification("1"));
        var publisher = new FakePublisher { IsAvailable = false };
        var store = new MemoryStore();
        var watcher = Create(service, publisher, store);

        await watcher.LoadAsync("octocat", CancellationToken.None);

        Assert.Equal(0, await watcher.PollOnceAsync(CancellationToken.None));
        Assert.Equal(0, service.Calls);
    }

    [Fact]
    public async Task TheSeenIdsAreWrittenPerAccountSoAnotherAccountStartsClean()
    {
        var service = new FakeService(Notification("1"));
        var publisher = new FakePublisher();
        var store = new MemoryStore();

        var watcher = Create(service, publisher, store);
        await watcher.LoadAsync("octocat", CancellationToken.None);
        await watcher.PollOnceAsync(CancellationToken.None);

        Assert.True(store.Saved);
        Assert.Equal("octocat", store.Account);
    }

    [Fact]
    public void ASeenListRemembersWhatItWasGivenAndStopsAtItsCap()
    {
        var seen = new SeenNotifications();

        Assert.True(seen.Remember("1"));
        Assert.False(seen.Remember("1"));
        Assert.True(seen.IsKnown("1"));

        for (var index = 0; index < SeenNotifications.MaxRemembered + 20; index++)
        {
            seen.Remember("id-" + index);
        }

        Assert.Equal(SeenNotifications.MaxRemembered, seen.Ids.Count);
        Assert.False(seen.IsKnown("1"));
    }

    [Fact]
    public async Task TheSeenIdsSurviveOnDiskAndAnEmptyFileReadsAsEmpty()
    {
        using var folder = new TempFolder();
        var store = new FileNotificationSeenStore(folder.Path);

        var empty = await store.LoadAsync("octocat", CancellationToken.None);
        Assert.False(empty.HasPolledBefore);
        Assert.Empty(empty.Ids);

        empty.HasPolledBefore = true;
        empty.Remember("1");
        empty.Remember("2");
        await store.SaveAsync("octocat", empty, CancellationToken.None);

        var reloaded = await store.LoadAsync("octocat", CancellationToken.None);

        Assert.True(reloaded.HasPolledBefore);
        Assert.Equal(new[] { "1", "2" }, reloaded.Ids);
    }

    [Fact]
    public async Task ADamagedSeenFileReadsAsEmptyInsteadOfFailing()
    {
        using var folder = new TempFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "notifications-octocat.json"), "{ this is not json");

        var state = await new FileNotificationSeenStore(folder.Path).LoadAsync("octocat", CancellationToken.None);

        Assert.Empty(state.Ids);
        Assert.False(state.HasPolledBefore);
    }

    [Fact]
    public async Task TheWindowsNotificationSwitchIsOnByDefaultAndOffAfterItIsTurnedOff()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "settings.json");

        var settings = new JsonAppSettings(path);
        await settings.LoadAsync(CancellationToken.None);

        Assert.True(settings.WindowsNotifications);

        await settings.SetWindowsNotificationsAsync(false, CancellationToken.None);

        var reloaded = new JsonAppSettings(path);
        await reloaded.LoadAsync(CancellationToken.None);

        Assert.False(reloaded.WindowsNotifications);
    }

    private static NotificationWatcher Create(
        FakeService service,
        FakePublisher publisher,
        MemoryStore store,
        Func<bool>? enabled = null) =>
        new(service, store, publisher, new FakeLogger(), enabled ?? (() => true), TimeSpan.FromMinutes(5), (_, _) => Task.CompletedTask);

    private static NotificationSummary Notification(string id, bool unread = true) =>
        new(id, "mention", "Title " + id, "octocat/Hello-World", When, unread, "Issue", "https://api.github.com/repos/octocat/Hello-World/issues/" + id);

    private sealed class FakeService : INotificationService
    {
        public FakeService(params NotificationSummary[] items) => Items = items.ToList();

        public List<NotificationSummary> Items { get; }

        public int Calls { get; private set; }

        public Task<PagedResult<NotificationSummary>> GetNotificationsAsync(NotificationQuery query, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new PagedResult<NotificationSummary>(Items.ToList(), null, 0));
        }

        public Task MarkReadAsync(string id, CancellationToken ct) => Task.CompletedTask;

        public Task MarkAllReadAsync(CancellationToken ct) => Task.CompletedTask;

        public Task MarkDoneAsync(string id, CancellationToken ct) => Task.CompletedTask;

        public Task UnsubscribeAsync(string id, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePublisher : IToastPublisher
    {
        public List<NotificationSummary> Published { get; } = new();

        public bool IsAvailable { get; set; } = true;

        public bool Publish(NotificationSummary notification)
        {
            Published.Add(notification);
            return true;
        }
    }

    private sealed class MemoryStore : INotificationSeenStore
    {
        private readonly Dictionary<string, SeenNotifications> _states = new(StringComparer.Ordinal);

        public SeenNotifications State { get; private set; } = new();

        public bool Saved { get; private set; }

        public string? Account { get; private set; }

        public Task<SeenNotifications> LoadAsync(string account, CancellationToken ct)
        {
            Account = account;
            State = _states.TryGetValue(account, out var state) ? state : new SeenNotifications();
            return Task.FromResult(State);
        }

        public Task SaveAsync(string account, SeenNotifications state, CancellationToken ct)
        {
            _states[account] = state;
            State = state;
            Saved = true;
            return Task.CompletedTask;
        }
    }
}
