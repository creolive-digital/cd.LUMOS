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
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // Store WebView2 user data adjacent to the app settings directory.
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LUMOS", "Desktop", "WebView2");
            Directory.CreateDirectory(dataDir);

            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: dataDir);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            WebView.CoreWebView2.Settings.IsZoomControlEnabled = false;

            // Hide the loading overlay once WebView is ready.
            WebView.NavigationCompleted += (_, _) => Dispatcher.Invoke(() => LoadingOverlay.Visibility = Visibility.Collapsed);
            WebView.CoreWebView2.Navigate(_serverUrl);
        }
        catch
        {
            // WebView2 runtime may not be installed; fall back to external browser.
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
}
