using DeepCool_Display.Devices;
using DeepCool_Display.Monitor;
using DeepCool_Display.Utils;

namespace DeepCool_Display;

public class TrayApplicationContext : ApplicationContext
{
    private readonly TrayIconManager _trayIconManager;
    private readonly CpuMonitor _cpuMonitor;
    // Null while the device is disconnected; the update timer keeps trying to reconnect
    private IDisplayDevice? _device;
    private int _reconnectDelaySeconds = InitialReconnectDelaySeconds;
    private long _nextReconnectTime;
    private readonly System.Windows.Forms.Timer _updateTimer;

    private const int InitialReconnectDelaySeconds = 2;
    private const int MaxReconnectDelaySeconds = 15;

    private const string CpuTemperatureOptionText = "Show CPU Temperature";
    private const string CpuUsageOptionText = "Show CPU Usage";

    // Without the PawnIO driver there are no temperature readings, so only CPU usage can be shown
    private readonly bool _isPawnIoInstalled = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled;

    private bool _isFahrenheit;
    private bool _showCpuUsage;
    private bool _useCoreAverage;
    private int _updateIntervalSeconds;

    public TrayApplicationContext()
    {
        _isFahrenheit = Properties.Settings.Default.UseFahrenheit;
        _showCpuUsage = Properties.Settings.Default.ShowCpuUsage;
        _useCoreAverage = Properties.Settings.Default.UseCoreAverage;
        _updateIntervalSeconds = Math.Clamp(Properties.Settings.Default.UpdateIntervalSeconds,
            TrayIconManager.MinUpdateIntervalSeconds, TrayIconManager.MaxUpdateIntervalSeconds);

        // Detect the device first so a failure doesn't leave a stale tray icon behind
        var device = DeviceFactory.Create();
        _device = device;
        _trayIconManager = new TrayIconManager();
        _cpuMonitor = new CpuMonitor();

        _updateTimer = new System.Windows.Forms.Timer { Interval = _updateIntervalSeconds * 1000 };
        _updateTimer.Tick += UpdateTimer_Tick;
        _updateTimer.Start();

        _trayIconManager.TemperatureUnitToggled += TrayIconManager_TemperatureUnitToggled;
        _trayIconManager.DisplayModeToggled += TrayIconManager_DisplayModeToggled;
        _trayIconManager.ExitClicked += TrayIconManager_ExitClicked;
        _trayIconManager.AutoStartToggled += TrayIconManager_AutoStartToggled;
        _trayIconManager.UpdateIntervalChanged += TrayIconManager_UpdateIntervalChanged;
        _trayIconManager.CoreAverageToggled += (_, useCoreAverage) => _useCoreAverage = useCoreAverage;

        InitializeMenuState(device);
    }

    private void UpdateTimer_Tick(object? sender, EventArgs e)
    {
        if (_device == null)
        {
            if (Environment.TickCount64 < _nextReconnectTime) return;

            _device = TryReconnect();
            if (_device == null)
            {
                ScheduleReconnect();
                return;
            }
        }

        // Celsius-only devices always get Celsius, regardless of the saved preference
        var useFahrenheit = _isFahrenheit && _device.SupportsFahrenheit;
        var status = _cpuMonitor.Read(useFahrenheit, _useCoreAverage);
        _device.SetDisplayMode(_showCpuUsage || !_isPawnIoInstalled ? DisplayMode.CpuUsage : DisplayMode.CpuTemperature);

        try
        {
            _device.UpdateDisplay(status, useFahrenheit);

            // Only a successful write proves the device works; most devices open fine even if they don't respond
            _reconnectDelaySeconds = InitialReconnectDelaySeconds;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or ObjectDisposedException)
        {
            // The HID handle can become invalid, e.g. after sleep or a USB reset
            _device.Dispose();
            _device = null;
            ScheduleReconnect();
        }
    }

    // Failed attempts can block the UI thread, so wait longer after each one to keep the tray menu usable
    private void ScheduleReconnect()
    {
        _nextReconnectTime = Environment.TickCount64 + _reconnectDelaySeconds * 1000;
        _reconnectDelaySeconds = Math.Min(_reconnectDelaySeconds * 2, MaxReconnectDelaySeconds);
    }

    private static IDisplayDevice? TryReconnect()
    {
        try
        {
            return DeviceFactory.Create();
        }
        catch
        {
            // The device may not be back yet, so the caller schedules another attempt
            return null;
        }
    }

    private void TrayIconManager_TemperatureUnitToggled(object? sender, bool isFahrenheit)
    {
        _isFahrenheit = isFahrenheit;
    }

    private void TrayIconManager_DisplayModeToggled(object? sender, EventArgs e)
    {
        _showCpuUsage = !_showCpuUsage;
        _trayIconManager.SetDisplayModeText(_showCpuUsage ? CpuTemperatureOptionText : CpuUsageOptionText);
    }

    private void TrayIconManager_UpdateIntervalChanged(object? sender, int seconds)
    {
        _updateIntervalSeconds = seconds;
        _updateTimer.Interval = seconds * 1000;
        _trayIconManager.SetUpdateInterval(seconds);
    }

    private static void TrayIconManager_ExitClicked(object? sender, EventArgs e)
    {
        Application.Exit();
    }

    private void TrayIconManager_AutoStartToggled(object? sender, bool enabled)
    {
        try
        {
            AutoStartManager.SetAutoStart(enabled);
        }
        catch (Exception ex)
        {
            // CheckOnClick already flipped the item, so revert it to the unchanged state
            _trayIconManager.SetAutoStartMenuItemState(!enabled);
            MessageBox.Show($"Failed to update Auto-Start setting: {ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void InitializeMenuState(IDisplayDevice device)
    {
        // Repairs the task if the exe was moved or renamed since autostart was enabled.
        // A Task Scheduler failure must not prevent the app from starting.
        bool isAutoStartEnabled;
        try
        {
            isAutoStartEnabled = AutoStartManager.SyncTask();
        }
        catch
        {
            isAutoStartEnabled = false;
        }

        _trayIconManager.SetAutoStartMenuItemState(isAutoStartEnabled);

        _trayIconManager.SetTemperatureUnitState(_isFahrenheit);
        _trayIconManager.SetUpdateInterval(_updateIntervalSeconds);
        _trayIconManager.SetCoreAverageState(_useCoreAverage);
        _trayIconManager.SetCoreAverageVisible(_cpuMonitor.SupportsCoreAverage && _isPawnIoInstalled);

        _trayIconManager.SetDisplayModeText(_showCpuUsage ? CpuTemperatureOptionText : CpuUsageOptionText);
        _trayIconManager.SetDisplayModeVisible(device.SupportsDisplayModes && _isPawnIoInstalled);
        _trayIconManager.SetTemperatureUnitVisible(device.SupportsFahrenheit && _isPawnIoInstalled);
        _trayIconManager.SetPawnIoMissingVisible(!_isPawnIoInstalled);
        _trayIconManager.SetTooltipText($"DeepCool Display ({device.Name})");
    }

    private void SaveSettings()
    {
        Properties.Settings.Default.ShowCpuUsage = _showCpuUsage;
        Properties.Settings.Default.UseFahrenheit = _isFahrenheit;
        Properties.Settings.Default.UpdateIntervalSeconds = _updateIntervalSeconds;
        Properties.Settings.Default.UseCoreAverage = _useCoreAverage;

        Properties.Settings.Default.Save();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SaveSettings();

            _updateTimer.Stop();
            _trayIconManager.Dispose();
            _cpuMonitor.Dispose();
            _device?.Dispose();
        }

		base.Dispose(disposing);
	}
}
