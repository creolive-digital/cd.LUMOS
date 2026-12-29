using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumos.Contracts;
using Lumos.Windows.Capabilities;
using Lumos.Windows.SessionBridge;
using ImagingEncoder = global::System.Drawing.Imaging.Encoder;
using SB = global::System.Text.StringBuilder;

namespace Lumos.Windows.Screen;

/// <summary>
/// Screen capture capability (L3). Requires explicit owner approval for each capture.
/// Never stores screenshots persistently. Never captures authentication screens or protected desktop.
/// When running as a Windows Service (no interactive desktop), routes via ISessionBridge to the
/// Desktop app running in the user session.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ScreenCaptureCapability : IWindowsCapability
{
    private readonly ISessionBridge _bridge;

    public ScreenCaptureCapability(ISessionBridge bridge) => _bridge = bridge;

    /// <summary>Maximum screenshot dimension in pixels (either width or height).</summary>
    public const int MaxDimension = 2560;
    /// <summary>Maximum output JPEG size in bytes (5 MB).</summary>
    public const int MaxOutputBytes = 5 * 1024 * 1024;

    /// <inheritdoc/>
    public string CapabilityId => "screen.capture";
    /// <inheritdoc/>
    public string DisplayName => "Screen Capture";
    /// <inheritdoc/>
    public string Category => "Screen";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L3Sensitive;
    /// <inheritdoc/>
    public bool IsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    /// <inheritdoc/>
    public string? UnavailableReason => IsAvailable ? null : "Requires Windows.";

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        if (!IsAvailable)
            throw new CapabilityException(CapabilityErrorCode.HardwareUnavailable, "Screen capture requires Windows.");

        arguments.TryGetValue("displayIndex", out var displayIndexStr);
        var displayIndex = 0;
        if (!string.IsNullOrEmpty(displayIndexStr) && !int.TryParse(displayIndexStr, out displayIndex))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "displayIndex must be a non-negative integer.");
        displayIndex = Math.Max(0, displayIndex);

        arguments.TryGetValue("maxWidth", out var maxWidthStr);
        var maxWidth = MaxDimension;
        if (!string.IsNullOrEmpty(maxWidthStr) && int.TryParse(maxWidthStr, out var mw))
            maxWidth = Math.Clamp(mw, 100, MaxDimension);

        arguments.TryGetValue("quality", out var qualityStr);
        var quality = 70;
        if (!string.IsNullOrEmpty(qualityStr) && int.TryParse(qualityStr, out var q))
            quality = Math.Clamp(q, 20, 95);

        // When running as a Windows Service (no interactive desktop), route via the session bridge
        // to the Desktop app executing in the user's interactive session.
        if (!Environment.UserInteractive && _bridge.IsAvailable)
        {
            var jpegBytes = await _bridge.CaptureScreenAsync(displayIndex, maxWidth, quality, cancellationToken);
            return JsonSerializer.Serialize(new
            {
                captured = true,
                format = "jpeg",
                imageBase64 = Convert.ToBase64String(jpegBytes),
                metadata = new { displayIndex, bridged = true, sizeBytes = jpegBytes.Length }
            });
        }

        if (!Environment.UserInteractive)
            throw new CapabilityException(CapabilityErrorCode.HardwareUnavailable,
                "Screen capture requires the LUMOS Desktop app to be running. " +
                "The agent is running as a background service with no display access.");

        // Capture runs synchronously on Windows GDI+; wrap in Task.Run to avoid blocking.
        var (imageBase64, metadata) = await Task.Run(() => CaptureScreen(displayIndex, maxWidth, quality), cancellationToken);

        return JsonSerializer.Serialize(new
        {
            captured = true,
            format = "jpeg",
            imageBase64,
            metadata
        });
    }

    private static (string imageBase64, object metadata) CaptureScreen(int displayIndex, int maxWidth, int quality)
    {
        // Guard: refuse if the secure desktop (UAC, login screen) is active.
        if (IsSecureDesktopActive())
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "Screen capture blocked on secure desktop.");

        var screens = GetScreenBounds();
        if (displayIndex >= screens.Count)
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, $"Display index {displayIndex} not available ({screens.Count} displays found).");

        var bounds = screens[displayIndex];

        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        }

        // Downscale if requested.
        Bitmap output = bitmap;
        bool scaled = false;
        if (bounds.Width > maxWidth)
        {
            var ratio = (double)maxWidth / bounds.Width;
            var newH = (int)(bounds.Height * ratio);
            output = new Bitmap(bitmap, new Size(maxWidth, newH));
            scaled = true;
        }

        try
        {
            using var ms = new MemoryStream();
            var encoderParams = new EncoderParameters(1);
            encoderParams.Param[0] = new EncoderParameter(ImagingEncoder.Quality, (long)quality);
            var jpegEncoder = GetJpegEncoder();
            output.Save(ms, jpegEncoder, encoderParams);

            var bytes = ms.ToArray();
            if (bytes.Length > MaxOutputBytes)
                throw new CapabilityException(CapabilityErrorCode.ResultTooLarge, "Screenshot exceeds the maximum allowed size.");

            var b64 = Convert.ToBase64String(bytes);
            var meta = new
            {
                displayIndex,
                captureWidth = output.Width,
                captureHeight = output.Height,
                originalWidth = bounds.Width,
                originalHeight = bounds.Height,
                wasScaled = scaled,
                quality,
                sizeBytes = bytes.Length
            };
            return (b64, meta);
        }
        finally
        {
            if (scaled) output.Dispose();
        }
    }

    private static bool IsSecureDesktopActive()
    {
        try
        {
            // GetUserObjectInformation on the current desktop name; "Winlogon" indicates secure desktop.
            var desktop = OpenInputDesktop(0, false, 0x0100 /* READ_CONTROL */);
            if (desktop == IntPtr.Zero) return true;
            try
            {
                var sb = new SB(256);
                if (!GetUserObjectInformationW(desktop, 2, sb, sb.Capacity * 2, out _)) return false;
                var name = sb.ToString();
                return name.Equals("Winlogon", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Screen-saver", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }
        catch { return false; }
    }

    private static IReadOnlyList<Rectangle> GetScreenBounds()
    {
        var bounds = new List<Rectangle>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMonitor, ref info))
                bounds.Add(new Rectangle(info.rcMonitor.Left, info.rcMonitor.Top,
                    info.rcMonitor.Right - info.rcMonitor.Left, info.rcMonitor.Bottom - info.rcMonitor.Top));
            return true;
        }, IntPtr.Zero);
        return bounds.Count == 0 ? [new Rectangle(0, 0, 1920, 1080)] : bounds;
    }

    private static ImageCodecInfo GetJpegEncoder()
        => ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);

    // P/Invoke declarations
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hDC, ref RECT lpRect, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformationW(IntPtr hObj, int nIndex, SB pvInfo, int nLength, out int lpnLengthNeeded);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
}
