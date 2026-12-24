using Alife.Client.Android;
using NUnit.Framework;

namespace Alife.Test.Android;

public class OverlayPermissionTests
{
    [Test]
    public async Task AlreadyGrantedDoesNotOpenSettings()
    {
        int opened = 0;
        OverlayPermissionFlow flow = new(() => true, () => opened++, Timeout.InfiniteTimeSpan);

        Assert.That(await flow.Request(false), Is.True);
        Assert.That(opened, Is.Zero);
    }

    [Test]
    public async Task ConcurrentRequestsShareOneSettingsLaunchAndCompleteWhenGranted()
    {
        bool granted = false;
        int opened = 0;
        OverlayPermissionFlow flow = new(() => granted, () => opened++, Timeout.InfiniteTimeSpan);

        Task<bool> first = flow.Request(false);
        Task<bool> second = flow.Request(false);
        Assert.That(opened, Is.EqualTo(1));
        Assert.That(first.IsCompleted, Is.False);
        Assert.That(ReferenceEquals(first, second), Is.True);

        granted = true;
        Assert.That(flow.OnResumed(), Is.True);
        Assert.That(await first, Is.True);
        Assert.That(await second, Is.True);
        Assert.That(opened, Is.EqualTo(1));
    }

    [Test]
    public async Task DenialCompletesWaitersAndSuppressesNextAutomaticRequest()
    {
        bool granted = false;
        int opened = 0;
        OverlayPermissionFlow flow = new(() => granted, () => opened++, Timeout.InfiniteTimeSpan);

        Task<bool> pending = flow.Request(false);
        Assert.That(flow.OnResumed(), Is.False);
        Assert.That(await pending, Is.False);
        Assert.That(opened, Is.EqualTo(1));

        Task<bool> suppressed = flow.Request(false);
        Assert.That(suppressed.IsCompletedSuccessfully, Is.True);
        Assert.That(await suppressed, Is.False);
        Assert.That(opened, Is.EqualTo(1));
    }

    [Test]
    public async Task ExplicitRequestOpensSettingsAgainAfterDenial()
    {
        bool granted = false;
        int opened = 0;
        OverlayPermissionFlow flow = new(() => granted, () => opened++, Timeout.InfiniteTimeSpan);

        Task<bool> first = flow.Request(false);
        Assert.That(flow.OnResumed(), Is.False);
        Assert.That(await first, Is.False);

        Task<bool> retry = flow.Request(true);
        Assert.That(opened, Is.EqualTo(2));
        Assert.That(retry.IsCompleted, Is.False);
        granted = true;
        Assert.That(flow.OnResumed(), Is.True);
        Assert.That(await retry, Is.True);
    }

    [Test]
    public async Task PausingClearsDenialForNextForegroundSession()
    {
        bool granted = false;
        int opened = 0;
        OverlayPermissionFlow flow = new(() => granted, () => opened++, Timeout.InfiniteTimeSpan);

        Task<bool> first = flow.Request(false);
        Assert.That(flow.OnResumed(), Is.False);
        Assert.That(await first, Is.False);

        flow.OnPaused();
        Task<bool> second = flow.Request(false);
        Assert.That(opened, Is.EqualTo(2));
        Assert.That(second.IsCompleted, Is.False);
    }

    [Test]
    public void SettingsLaunchFailureLeavesNoPendingRequest()
    {
        OverlayPermissionFlow flow = new(() => false, () => throw new InvalidOperationException("settings unavailable"),
            Timeout.InfiniteTimeSpan);

        Assert.ThrowsAsync<InvalidOperationException>(() => flow.Request(false));
        Assert.That(flow.OnResumed(), Is.Null);
    }

    [Test]
    public void ResumeWithoutPendingRequestDoesNothing()
    {
        OverlayPermissionFlow flow = new(() => false, () => { }, Timeout.InfiniteTimeSpan);

        Assert.That(flow.OnResumed(), Is.Null);
    }

    [Test]
    public async Task RequestTimesOutWithoutHangingAndSuppressesAutomaticRetry()
    {
        bool granted = false;
        int opened = 0;
        OverlayPermissionFlow flow = new(() => granted, () => opened++, TimeSpan.FromMilliseconds(30));

        Task<bool> request = flow.Request(false);
        Assert.That(await request.WaitAsync(TimeSpan.FromSeconds(2)), Is.False);
        Assert.That(opened, Is.EqualTo(1));
        Assert.That(flow.OnResumed(), Is.Null);

        Task<bool> suppressed = flow.Request(false);
        Assert.That(await suppressed, Is.False);
        Assert.That(opened, Is.EqualTo(1));
    }
}
