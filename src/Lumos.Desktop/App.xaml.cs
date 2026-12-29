using System.Windows;
using Application = System.Windows.Application;

namespace Lumos.Desktop;

public partial class App : Application
{
    private AgentProcess? _agent;
    private TrayManager? _tray;
    private UpdateChecker? _updater;
    private SessionBridgeServer? _bridge;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Start the session bridge server so the Windows Service Agent can request screen
        // captures and application launches from this interactive user session.
        _bridge = new SessionBridgeServer();
        _bridge.Start();

        var settings = LumosSettings.Load();
        _agent = new AgentProcess(settings);
        _tray = new TrayManager(_agent, settings, ShowEnrollment);

        // Start a non-blocking update check; result shown as a tray balloon.
        _updater = new UpdateChecker(
            (title, msg, url) => Dispatcher.Invoke(() => _tray?.ShowBalloon(title, msg)),
            url => Dispatcher.Invoke(() =>
            {
                if (!string.IsNullOrEmpty(url))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }));
        _updater.CheckInBackground();

        if (settings.IsConfigured)
        {
            _agent.Start();
            _tray.ShowBalloon("LUMOS", "Personal AI assistant is running.");
        }
        else
        {
            ShowEnrollment();
        }
    }

    private void ShowEnrollment()
    {
        Dispatcher.Invoke(() =>
        {
            var window = new EnrollmentWindow();
            var result = window.ShowDialog();
            if (result == true)
            {
                // Reload settings after successful enrollment.
                var settings = LumosSettings.Load();
                _agent?.Dispose();
                _agent = new AgentProcess(settings);
                _tray?.Dispose();
                _tray = new TrayManager(_agent, settings, ShowEnrollment);
                _agent.Start();
                _tray.ShowBalloon("LUMOS", "Device paired successfully. Agent starting…");
            }
            else if (!LumosSettings.Load().IsConfigured)
            {
                // User closed without pairing — exit.
                Shutdown();
            }
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _bridge?.Dispose();
        _tray?.Dispose();
        _agent?.Dispose();
        base.OnExit(e);
    }
}
