namespace Lumos.Brain;

/// <summary>Manager-owned, serialized known/unknown accounting; never stores prompts, keys or output.</summary>
internal sealed class UsageTracker
{
    private long _attempts, _successes, _withUsage, _input, _output, _thoughts, _cached, _total;
    private decimal _knownCost;
    private bool _unknownCost;

    internal void Record(ProviderSettings provider, ProviderReply reply)
    {
        _attempts++;
        if (reply.Status is GenerationStatus.Succeeded or GenerationStatus.FunctionCallRequested) _successes++;
        var usage = reply.Usage;
        _input += usage.InputTokens ?? 0;
        _output += usage.OutputTokens ?? 0;
        _thoughts += usage.ThoughtTokens;
        _cached += usage.CachedInputTokens;
        _total += usage.TotalTokens ?? 0;
        if (usage.InputTokens is { } input && usage.OutputTokens is { } output && usage.TotalTokens is not null)
        {
            _withUsage++;
            if (provider.InputUsdPerMillion is { } inputPrice && provider.OutputUsdPerMillion is { } outputPrice
                && (usage.CachedInputTokens == 0 || provider.CachedInputUsdPerMillion is not null))
                _knownCost += ((input - usage.CachedInputTokens) * inputPrice
                    + usage.CachedInputTokens * (provider.CachedInputUsdPerMillion ?? 0)
                    + (output + usage.ThoughtTokens) * outputPrice) / 1000000m;
            else _unknownCost = true;
        }
        else _unknownCost = true;
    }

    internal ProviderUsage Snapshot() => new(_attempts, _successes, _attempts - _successes, _withUsage,
        _input, _output, _thoughts, _cached, _total, _attempts == 0 || _unknownCost ? null : _knownCost);
}
