using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace Lumos.Desktop;

public partial class EnrollmentWindow : Window
{
    private sealed record PairRequest(
        [property: JsonPropertyName("pairingCode")] string PairingCode,
        [property: JsonPropertyName("deviceId")] string DeviceId,
        [property: JsonPropertyName("deviceName")] string DeviceName);

    private sealed record PairResponse(
        [property: JsonPropertyName("deviceToken")] string DeviceToken,
        [property: JsonPropertyName("deviceId")] string DeviceId,
        [property: JsonPropertyName("deviceName")] string DeviceName);

    public EnrollmentWindow()
    {
        InitializeComponent();
        // Pre-fill device name from machine name as a sensible default.
        DeviceNameBox.Text = Environment.MachineName;
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        var serverUrl = ServerUrlBox.Text.Trim().TrimEnd('/');
        var pairingCode = PairingCodeBox.Text.Trim().Replace("-", "").ToUpperInvariant();
        var deviceName = DeviceNameBox.Text.Trim();

        if (!ValidateInputs(serverUrl, pairingCode, deviceName)) return;

        ConnectButton.IsEnabled = false;
        HideStatus();
        ConnectButton.Content = "Connecting…";

        try
        {
            await PairDeviceAsync(serverUrl, pairingCode, deviceName);
        }
        catch (Exception ex)
        {
            ShowError($"Connection failed: {ex.Message}");
            ConnectButton.IsEnabled = true;
            ConnectButton.Content = "Connect";
        }
    }

    private async Task PairDeviceAsync(string serverUrl, string pairingCode, string deviceName)
    {
        // Generate a stable device ID from machine name + user.
        var deviceId = GenerateDeviceId();

        using var client = new HttpClient { BaseAddress = new Uri(serverUrl), Timeout = TimeSpan.FromSeconds(30) };

        var request = new PairRequest(pairingCode, deviceId, deviceName);
        var response = await client.PostAsJsonAsync("/api/devices/pair", request);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            var detail = TryExtractProblemDetail(body);
            ShowError($"Pairing failed ({(int)response.StatusCode}): {detail}");
            ConnectButton.IsEnabled = true;
            ConnectButton.Content = "Connect";
            return;
        }

        var result = await response.Content.ReadFromJsonAsync<PairResponse>();
        if (result is null || string.IsNullOrEmpty(result.DeviceToken))
        {
            ShowError("Server returned an unexpected response. Please try again.");
            ConnectButton.IsEnabled = true;
            ConnectButton.Content = "Connect";
            return;
        }

        // Save settings and token.
        var settings = LumosSettings.Load();
        settings.ServerUrl = serverUrl;
        settings.DeviceId = deviceId;
        settings.DeviceName = deviceName;
        settings.Save();
        settings.SaveToken(result.DeviceToken);

        DialogResult = true;
        Close();
    }

    private static string GenerateDeviceId()
    {
        // Build a stable slug: "machine-user" lowercased, letters/digits/hyphens only, max 40 chars.
        var raw = $"{Environment.MachineName}-{Environment.UserName}".ToLowerInvariant();
        var slug = new System.Text.StringBuilder();
        foreach (var c in raw)
        {
            if (char.IsLetterOrDigit(c)) slug.Append(c);
            else if (c == '-' || c == '_') slug.Append('-');
        }
        var result = slug.ToString().Trim('-');
        if (result.Length > 40) result = result[..40];
        if (string.IsNullOrEmpty(result)) result = "lumos-device";
        return result;
    }

    private static string TryExtractProblemDetail(string body)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("title", out var title))
                return title.GetString() ?? body;
        }
        catch { }
        return body.Length > 200 ? body[..200] : body;
    }

    private bool ValidateInputs(string serverUrl, string pairingCode, string deviceName)
    {
        if (string.IsNullOrEmpty(serverUrl) || !Uri.TryCreate(serverUrl, UriKind.Absolute, out var parsedUrl))
        {
            ShowError("Please enter a valid server URL (e.g. https://your-server.example.com).");
            return false;
        }

        // Require HTTPS for any non-loopback address. Device tokens and pairing codes must
        // never be transmitted in plaintext over a network connection.
        var host = parsedUrl.Host;
        var isLocal = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.StartsWith("127.", StringComparison.Ordinal)
            || host.Equals("::1", StringComparison.Ordinal);

        if (!isLocal && parsedUrl.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
        {
            ShowError("HTTPS is required for remote servers. Use https:// to protect your pairing credentials.");
            return false;
        }

        if (pairingCode.Length != 8)
        {
            ShowError("Pairing code must be 8 characters (e.g. ABCD-EFGH).");
            return false;
        }
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            ShowError("Please enter a name for this device.");
            return false;
        }
        return true;
    }

    private void ShowError(string message)
    {
        StatusText.Text = message;
        StatusText.Visibility = Visibility.Visible;
    }

    private void HideStatus()
    {
        StatusText.Text = "";
        StatusText.Visibility = Visibility.Collapsed;
    }
}
