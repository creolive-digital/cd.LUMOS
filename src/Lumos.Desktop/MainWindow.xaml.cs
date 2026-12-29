using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Lumos.Desktop;

/// <summary>Main application window hosting the LUMOS PWA in an embedded WebView2 control.</summary>
public partial class MainWindow : Window
{
    private readonly string _serverUrl;

    public MainWindow(string serverUrl)
    {
        InitializeComponent();
        _serverUrl = serverUrl.TrimEnd('/');
        Title = "LUMOS Personal AI";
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

            WebView.CoreWebView2.Settings.IsStatusBarEnabled         = false;
            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled         = false;
            WebView.CoreWebView2.Settings.IsZoomControlEnabled       = false;

            // Grant microphone (and camera if ever needed) permissions automatically for the
            // server origin so the voice features work without a browser permission prompt.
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

    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        // Auto-grant microphone for LUMOS voice features.
        // Camera and all other permissions remain at their defaults (not granted).
        if (e.PermissionKind == CoreWebView2PermissionKind.Microphone)
            e.State = CoreWebView2PermissionState.Allow;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        => Dispatcher.Invoke(() => LoadingOverlay.Visibility = Visibility.Collapsed);
}
