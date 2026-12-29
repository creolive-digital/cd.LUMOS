using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Application = System.Windows.Application;

namespace Lumos.Desktop;

/// <summary>Manages the Windows system-tray notification icon and context menu.</summary>
internal sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _tray;
    private readonly AgentProcess _agent;
    private readonly LumosSettings _settings;
    private readonly Action _showEnrollment;
    private System.Windows.Threading.DispatcherTimer? _statusTimer;
    private MainWindow? _mainWindow;

    public TrayManager(AgentProcess agent, LumosSettings settings, Action showEnrollment)
    {
        _agent = agent;
        _settings = settings;
        _showEnrollment = showEnrollment;

        _tray = new NotifyIcon
        {
            Text = "LUMOS Personal AI",
            Icon = LoadIcon(),
            Visible = true,
        };

        BuildMenu();

        _tray.DoubleClick += (_, _) => OpenBrowser();
        _tray.BalloonTipClicked += (_, _) => OpenBrowser();

        // Poll agent status every 10 seconds to update tray tooltip.
        _statusTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
    }

    private static Icon LoadIcon()
    {
        // Try to load a resource icon; fall back to system icon.
        try
        {
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? ".";
            var icoPath = Path.Combine(exeDir, "lumos.ico");
            if (File.Exists(icoPath)) return new Icon(icoPath);
        }
        catch { }
        return SystemIcons.Application;
    }

    private void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open LUMOS", null, (_, _) => OpenBrowser());
        menu.Items.Add("Pair new device…", null, (_, _) => _showEnrollment());
        menu.Items.Add(new ToolStripSeparator());

        var statusItem = new ToolStripMenuItem("Agent status") { Enabled = false };
        menu.Items.Add(statusItem);
        menu.Opening += (_, _) =>
        {
            statusItem.Text = _agent.IsRunning ? "● Agent running" : "○ Agent not running";
        };

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit LUMOS", null, (_, _) => ExitApp());

        _tray.ContextMenuStrip = menu;
    }

    private void UpdateStatus()
    {
        _tray.Text = _agent.IsRunning
            ? "LUMOS Personal AI — Agent connected"
            : "LUMOS Personal AI — Agent offline";
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
        => _tray.ShowBalloonTip(3000, title, message, icon);

    private void OpenBrowser()
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (_mainWindow is { IsVisible: true })
            {
                _mainWindow.Activate();
                return;
            }
            var url = !string.IsNullOrEmpty(_settings.ServerUrl) ? _settings.ServerUrl : "http://127.0.0.1:5140";
            _mainWindow = new MainWindow(url);
            _mainWindow.Closed += (_, _) => _mainWindow = null;
            _mainWindow.Show();
        });
    }

    private static void ExitApp()
    {
        Application.Current?.Dispatcher.Invoke(() => Application.Current.Shutdown());
    }

    public void Dispose()
    {
        _statusTimer?.Stop();
        _statusTimer = null;
        _tray.Visible = false;
        _tray.Dispose();
    }
}
