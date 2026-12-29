using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Lumos.Desktop;

/// <summary>Main application window hosting the LUMOS PWA in an embedded WebView2 control.</summary>
public partial class MainWindow : Window
{
    private readonly string _serverUrl;
    private Uri? _serverOrigin;

    public MainWindow(string serverUrl)
    {
        InitializeComponent();
        _serverUrl = serverUrl.TrimEnd('/');
        Title = "LUMOS Personal AI";
        if (Uri.TryCreate(_serverUrl, UriKind.Absolute, out var u))
            _serverOrigin = new Uri($"{u.Scheme}://{u.Authority}");
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // Store WebView2 user data adjacent to the app settings directory so session cookies
            // persist across window closes (the user stays logged in between sessions).
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LUMOS", "Desktop", "WebView2");
            Directory.CreateDirectory(dataDir);

            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: dataDir);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.CoreWebView2.Settings.IsStatusBarEnabled             = false;
            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled  = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled             = false;
            WebView.CoreWebView2.Settings.IsZoomControlEnabled           = false;

            // Block navigation away from the LUMOS server origin; open external URLs in the
            // default browser instead. Prevents the embedded WebView2 from being used as a
            // general browser and limits the attack surface for redirect/phishing attacks.
            WebView.CoreWebView2.NavigationStarting += OnNavigationStarting;

            // Auto-grant microphone permission only for the trusted LUMOS server origin.
            // Camera and all other permissions are denied by default.
            WebView.CoreWebView2.PermissionRequested += OnPermissionRequested;

            // Hide the loading overlay once the first navigation completes.
            WebView.NavigationCompleted += OnNavigationCompleted;
            WebView.CoreWebView2.Navigate(_serverUrl);
        }
        catch
        {
            // WebView2 runtime may not be installed; show a fallback message.
            LoadingOverlay.Visibility = Visibility.Collapsed;
            var label = new System.Windows.Controls.TextBlock
            {
                Text = "WebView2 Runtime not installed.\nOpen in browser: " + _serverUrl,
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 14,
                TextAlignment = System.Windows.TextAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                TextWrapping = System.Windows.TextWrapping.Wrap,
                Margin = new Thickness(40),
            };
            ((System.Windows.Controls.Grid)Content).Children.Add(label);
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // Allow any navigation to the LUMOS server origin (all paths and query strings).
        // Block everything else; open external links in the default browser.
        if (_serverOrigin is null) return;
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var target)) return;

        var targetOrigin = new Uri($"{target.Scheme}://{target.Authority}");
        if (string.Equals(targetOrigin.ToString().TrimEnd('/'),
                          _serverOrigin.ToString().TrimEnd('/'),
                          StringComparison.OrdinalIgnoreCase))
            return; // same origin — allow

        // External URL: cancel navigation and open in default browser.
        e.Cancel = true;
        System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(e.Uri) { UseShellExecute = true });
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        // Grant microphone only when the request comes from the trusted LUMOS server origin.
        if (e.PermissionKind != CoreWebView2PermissionKind.Microphone) return;
        if (_serverOrigin is null) return;

        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var requestOrigin)
            && string.Equals(
                new Uri($"{requestOrigin.Scheme}://{requestOrigin.Authority}").ToString().TrimEnd('/'),
                _serverOrigin.ToString().TrimEnd('/'),
                StringComparison.OrdinalIgnoreCase))
        {
            e.State = CoreWebView2PermissionState.Allow;
        }
        // All other origins and permission types are left at the default (prompt/deny).
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        => Dispatcher.Invoke(() => LoadingOverlay.Visibility = Visibility.Collapsed);
}
