using System.Diagnostics;
using System.Windows;
using WwanDesk.Models;
using WwanDesk.Services;

namespace WwanDesk;

public partial class DiagnosticsWindow : Window
{
    private readonly DiagnosticLog _log;
    private readonly MbnDeviceInspector _inspector;
    private DeviceSnapshot _snapshot = new();
    public DiagnosticsWindow(DiagnosticLog log)
    {
        InitializeComponent();
        _log = log;
        _inspector = new MbnDeviceInspector(log);
        LogPathText.Text = $"日志文件：{_log.PathName}";
        LogList.ItemsSource = _log.Snapshot();
        _log.EntryAdded += OnEntryAdded;
        Loaded += async (_, _) => await RefreshAsync();
    }
    private void OnEntryAdded(string line) => Dispatcher.Invoke(() => LogList.Items.Add(line));
    private async Task RefreshAsync()
    {
        RefreshButtonState(false);
        try
        {
            _snapshot = await Task.Run(_inspector.Read);
            Bind(_snapshot);
            _log.Info("设备信息页刷新完成。");
        }
        finally { RefreshButtonState(true); }
    }
    private void Bind(DeviceSnapshot s)
    {
        CapturedAtText.Text = $"采集时间：{s.CapturedAt}";
        InterfaceIdText.Text = s.InterfaceId; ReadyText.Text = s.ReadyState;
        ManufacturerText.Text = s.Manufacturer; ModelText.Text = s.Model; FirmwareText.Text = s.Firmware;
        ImsiText.Text = s.SubscriberId; IccidText.Text = s.SimIccId;
        ProviderText.Text = s.ProviderName; ProviderIdText.Text = s.ProviderId;
        RegistrationText.Text = s.RegistrationState; DataClassText.Text = s.DataClass;
        SignalText.Text = s.SignalStrength + (s.SignalError == "未知" ? "" : $"（误差 {s.SignalError}）");
        HardwareRadioText.Text = s.HardwareRadio; SoftwareRadioText.Text = s.SoftwareRadio;
        SmsFormatText.Text = s.SmsFormat; SmsCenterText.Text = s.SmsServiceCenter;
        SmsCapacityText.Text = s.SmsCapacity; SmsStatusText.Text = s.SmsStatus;
        NotesText.Text = string.Join(Environment.NewLine, s.Diagnostics);
    }
    private void RefreshButtonState(bool enabled)
    {
        if (IsLoaded) { }
        // Keep the page responsive; the COM query itself runs on a worker thread.
    }
    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();
    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_snapshot.ToReport() + Environment.NewLine + Environment.NewLine + "运行日志：" + Environment.NewLine + string.Join(Environment.NewLine, _log.Snapshot())); _log.Info("已复制完整诊断报告。"); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "复制失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_log.PathName)!); Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_log.PathName}\"") { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "无法打开日志目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    protected override void OnClosed(EventArgs e) { _log.EntryAdded -= OnEntryAdded; base.OnClosed(e); }
}
