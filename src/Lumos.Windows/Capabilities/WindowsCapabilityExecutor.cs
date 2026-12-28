using Lumos.Contracts;
using Microsoft.Extensions.Logging;

namespace Lumos.Windows.Capabilities;

/// <summary>Orchestrates policy check → capability lookup → execution → structured result.</summary>
public sealed class WindowsCapabilityExecutor(
    ICapabilityRegistry registry,
    ICapabilityPolicy policy,
    ILogger<WindowsCapabilityExecutor> logger) : ICapabilityExecutor
{
    /// <inheritdoc/>
    public async Task<CapabilityResult> ExecuteAsync(CapabilityRequest request, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        // Policy check first — never reveals capability internals on denial.
        var policyResult = await policy.CheckAsync(request, cancellationToken);
        if (policyResult != CapabilityErrorCode.None)
        {
            logger.LogWarning("Capability {CapId} denied: {Code}", request.CapabilityId, policyResult);
            return Fail(request.RequestId, policyResult);
        }

        var cap = registry.GetCapability(request.CapabilityId);
        if (cap is null) return Fail(request.RequestId, CapabilityErrorCode.CapabilityNotFound);

        var context = new CapabilityExecutionContext(request.RequestId, request.TargetDeviceId);

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(30)); // Hard per-capability timeout.

            var payload = await cap.ExecuteAsync(request.Arguments ?? new Dictionary<string, string>(), context, cts.Token);
            return new CapabilityResult(request.RequestId, Protocol.Version, CapabilityStatus.Succeeded, payload, CapabilityErrorCode.None, DateTimeOffset.UtcNow);
        }
        catch (CapabilityException ex)
        {
            logger.LogWarning("Capability {CapId} failed: {Code}", request.CapabilityId, ex.ErrorCode);
            return Fail(request.RequestId, ex.ErrorCode);
        }
        catch (OperationCanceledException)
        {
            return Fail(request.RequestId, CapabilityErrorCode.ExecutionTimeout);
        }
        catch (Exception ex)
        {
            // Never surface internal exception details.
            logger.LogError(ex, "Capability {CapId} threw unexpected exception.", request.CapabilityId);
            return Fail(request.RequestId, CapabilityErrorCode.AgentError);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<CapabilityDescriptor> GetDescriptors() => registry.GetAll();

    private static CapabilityResult Fail(Guid requestId, CapabilityErrorCode code)
        => new(requestId, Protocol.Version, CapabilityStatus.Failed, null, code, DateTimeOffset.UtcNow);
}
