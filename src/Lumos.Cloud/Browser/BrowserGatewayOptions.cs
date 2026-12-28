namespace Lumos.Cloud;

/// <summary>Registered browser gateway configuration; shared by browser endpoints and enforcement middleware.</summary>
internal sealed record BrowserGatewayOptions(int BrowserPort)
{
    internal bool HasBrowserPort => BrowserPort > 0;

    /// <summary>
    /// Returns true when the Origin header is absent (same-origin) or matches the configured browser gateway origin.
    /// Only enforced when <see cref="HasBrowserPort"/> is true.
    /// </summary>
    internal bool IsValidOrigin(HttpContext context)
    {
        if (!HasBrowserPort) return false;
        if (context.Request.Headers.Origin.Count > 1) return false;
        if (context.Request.Host.Port != BrowserPort || context.Request.Host.Host is not ("localhost" or "127.0.0.1")) return false;
        var origin = context.Request.Headers.Origin.FirstOrDefault();
        if (string.IsNullOrEmpty(origin)) return true;
        return origin.Equals($"https://{context.Request.Host}", StringComparison.OrdinalIgnoreCase);
    }
}
