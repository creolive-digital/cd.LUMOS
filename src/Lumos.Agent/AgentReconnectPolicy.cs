using Microsoft.AspNetCore.SignalR.Client;

namespace Lumos.Agent;

/// <summary>
/// Bounded, non-escalating reconnect backoff policy for the Agent SignalR connection.
/// Caps at 60 seconds after the 6th attempt to avoid unbounded reconnect storms.
/// </summary>
internal sealed class AgentReconnectPolicy : IRetryPolicy
{
    private static readonly TimeSpan[] s_delays =
    [
        TimeSpan.Zero,
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(60),
    ];

    public TimeSpan? NextRetryDelay(RetryContext retryContext)
    {
        // Always retry (never return null to stop) since the owner may restart Cloud.
        // After the fixed table is exhausted, stay at 60-second intervals.
        var idx = (int)Math.Min(retryContext.PreviousRetryCount, s_delays.Length - 1);
        return s_delays[idx];
    }
}
