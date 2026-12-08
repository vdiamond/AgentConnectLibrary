using System.Diagnostics;

namespace AgentConnectLibrary.Tests;

public sealed class TimeoutTests
{
    [Fact(Timeout = 60000)]
    [Trait("Spec", "T-8")]
    public async Task T_8_DefaultTimeout_FailsAfterThirtySeconds()
    {
        var handler = new StandInHandler
        {
            OnRequest = async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                return StandInHandler.Json("{}");
            },
        };
        using var client = Clients.Create(handler);
        Assert.Equal(TimeSpan.FromSeconds(30), client.Timeout);
        var watch = Stopwatch.StartNew();
        var exception = await Assert.ThrowsAsync<AgentConnectException>(() => client.Rest.GetTenantAsync());
        watch.Stop();
        Assert.Equal(AgentConnectErrorKind.Timeout, exception.Kind);
        Assert.Null(exception.StatusCode);
        Assert.Equal(LibraryMessages.Timeout, exception.Message);
        Assert.DoesNotContain("$:", exception.Message, StringComparison.Ordinal);
        Assert.InRange(watch.Elapsed.TotalSeconds, 28, 40);
    }

    [Fact]
    [Trait("Spec", "T-40")]
    public async Task T_40_TimeoutZeroOrTooLarge_ThrowsWhenTheCallStarts()
    {
        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json(Payloads.Tenant)),
        };
        using var client = Clients.Create(handler);

        client.Timeout = TimeSpan.MaxValue;
        Assert.Equal(TimeSpan.MaxValue, client.Timeout);
        Assert.Empty(handler.Requests);
        var tenant = await client.Rest.GetTenantAsync(timeout: TimeSpan.FromSeconds(5));
        Assert.Equal("t1", tenant.Id);
        Assert.Single(handler.Requests);

        client.Timeout = TimeSpan.Zero;
        Assert.Equal(TimeSpan.Zero, client.Timeout);
        var zero = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync());
        Assert.Contains(LibraryMessages.BadTimeout, zero.Message, StringComparison.Ordinal);

        client.Timeout = TimeSpan.FromTicks(-1);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync());

        client.Timeout = Timeout.InfiniteTimeSpan;
        var infinite = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync());
        Assert.Contains(LibraryMessages.BadTimeout, infinite.Message, StringComparison.Ordinal);

        client.Timeout = TimeSpan.FromSeconds(30);
        var perCallZero = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync(timeout: TimeSpan.Zero));
        Assert.Contains(LibraryMessages.BadTimeout, perCallZero.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync(timeout: TimeSpan.FromMilliseconds(-5)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync(timeout: Timeout.InfiniteTimeSpan));
        var tooLarge = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync(timeout: TimeSpan.MaxValue));
        Assert.Contains(LibraryMessages.TimeoutTooLarge, tooLarge.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Mcp.ListWorkspacesAsync(timeout: TimeSpan.Zero));

        client.Timeout = TimeSpan.MaxValue;
        var instanceTooLarge = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.GetTenantAsync());
        Assert.Contains(LibraryMessages.TimeoutTooLarge, instanceTooLarge.Message, StringComparison.Ordinal);
        Assert.Single(handler.Requests);
    }
}
