using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WwanDesk.Models;
using WwanDesk.Protocols;
using WwanDesk.Services;
using WwanDesk.Interop;

namespace WwanDesk;

public partial class MainWindow : Window
{
    private readonly MbnSmsTransport _transport = new();
    private readonly SmsLocalStore _store = new();
    private readonly SmsPartAssembler _assembler = new();
    private readonly DiagnosticLog _log = new();
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private List<SmsMessage> _allMessages = new();
    private SmsFolder _currentFolder = SmsFolder.Inbox;
    private SmsMessage? _selectedMessage;

    public MainWindow()
    {
        InitializeComponent();
        _transport.SmsStatusChanged += OnSmsStatusChanged;
        _transport.Trace += message => _log.Info(message);
        Loaded += async (_, _) => { _log.Info("WwanDesk 启动。"); await RefreshFromStoreAsync(); };
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _log.Info("开始连接 WWAN 短信接口。");
            ConnectionText.Text = "正在连接 WWAN…";
            ConnectionDot.Fill = Brushes.Goldenrod;
            var interfaces = _transport.Connect();
            if (!_transport.IsConnected)
            {
                ConnectionDot.Fill = Brushes.IndianRed;
                ConnectionText.Text = "未找到可用短信接口";
                _log.Warn(interfaces.Count == 0 ? "没有枚举到 WWAN 接口。" : $"枚举到 {interfaces.Count} 个 WWAN 接口，但未取得短信接口。");
                StatusLine.Text = interfaces.Count == 0
                    ? "Windows 未枚举到 WWAN 接口。"
                    : $"已枚举 {interfaces.Count} 个 WWAN 接口，但未取得短信接口。";
                return;
            }

            ConnectionDot.Fill = Brushes.SeaGreen;
            ConnectionText.Text = "WWAN 已连接";
            StatusLine.Text = $"接口：{_transport.InterfaceId}。正在读取设备短信…";
            _log.Info($"已连接短信接口：{_transport.InterfaceId}。");
            await SyncMessagesAsync();
        }
        catch (Exception ex)
        {
            ConnectionDot.Fill = Brushes.IndianRed;
            ConnectionText.Text = "连接或读取失败";
            StatusLine.Text = ex.Message;
            _log.Error("WWAN 连接失败", ex);
            MessageBox.Show(ex.Message, "WWAN 短信读取失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnSmsStatusChanged()
    {
        if (!Dispatcher.HasShutdownStarted)
            _ = Dispatcher.BeginInvoke(new Action(async () => await SyncMessagesAsync()));
    }

    private async Task SyncMessagesAsync()
    {
        if (!_transport.IsConnected || !await _syncGate.WaitAsync(0)) return;
        try
        {
            _log.Info($"读取 WWAN 短信存储：{_transport.InterfaceId}");
            var records = await _transport.ReadAllAsync();
            var saved = 0;
            var failed = 0;
            foreach (var record in records)
            {
                try
                {
                    var decoded = GsmPduDecoder.DecodeDeliver(record.Pdu);
                    var assembly = _assembler.AddWithMetadata(decoded, record.Index);
                    if (assembly is null) continue;
                    var folder = record.Status switch
                    {
                        MbnMessageStatus.Sent => SmsFolder.Sent,
                        MbnMessageStatus.Draft => SmsFolder.Drafts,
                        _ => SmsFolder.Inbox
                    };
                    var messageId = $"mbn:{_transport.InterfaceId}:{record.Index}";
                    var previous = _allMessages.FirstOrDefault(x => x.Id == messageId);
                    var readState = record.Status switch
                    {
                        MbnMessageStatus.New when previous?.State == SmsReadState.Read => SmsReadState.Read,
                        MbnMessageStatus.New => SmsReadState.Unread,
                        MbnMessageStatus.Sent => SmsReadState.Sent,
                        MbnMessageStatus.Draft => SmsReadState.Draft,
                        _ => SmsReadState.Read
                    };
                    await _store.SaveAsync(new SmsMessage
                    {
                        Id = messageId, Folder = folder, Address = decoded.Sender,
                        Body = assembly.Body, Timestamp = decoded.SentAt ?? DateTimeOffset.Now,
                        State = readState, RawPdu = record.Pdu, DeviceIndex = record.Index,
                        DeviceIndexes = assembly.DeviceIndexes.ToList()
                    });
                    saved++;
                }
                catch (Exception ex) { failed++; _log.Warn($"短信索引 {record.Index} 解码失败：{ex.Message}"); }
            }
            await RefreshFromStoreAsync();
            _log.Info($"短信同步完成：设备记录 {records.Count}，保存/更新 {saved}，解码失败 {failed}。");
            StatusLine.Text = $"设备返回 {records.Count} 条记录；保存/更新 {saved} 条。{(failed > 0 ? $" {failed} 条解码失败。" : string.Empty)}";
        }
        catch (Exception ex)
        {
            _log.Error("WWAN 短信同步失败", ex);
            StatusLine.Text = $"短信同步失败：{ex.Message}";
        }
        finally { _syncGate.Release(); }
    }

    private async Task RefreshFromStoreAsync()
    {
        _allMessages = (await _store.GetAllAsync()).ToList();
        ShowFolder(_currentFolder);
    }

    private void ShowFolder(SmsFolder folder)
    {
        _currentFolder = folder;
        _selectedMessage = null;
        PageTitle.Text = folder switch { SmsFolder.Inbox => "收件箱", SmsFolder.Sent => "已发送", _ => "草稿箱" };
        MessagesList.ItemsSource = new ObservableCollection<SmsMessage>(
            _allMessages.Where(x => x.Folder == folder).OrderByDescending(x => x.Timestamp));
        DetailAddress.Text = "选择一条短信以查看内容。";
        DetailTime.Text = string.Empty;
        DetailBody.Text = string.Empty;
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        ShowFolder(button.Content?.ToString() switch
        {
            "已发送" => SmsFolder.Sent,
            "草稿箱" => SmsFolder.Drafts,
            _ => SmsFolder.Inbox
        });
    }

    private async void MessagesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MessagesList.SelectedItem is not SmsMessage message) return;
        _selectedMessage = message;
        DetailAddress.Text = message.Address;
        DetailTime.Text = message.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        DetailBody.Text = message.Body;
        if (message.State == SmsReadState.Unread)
        {
            await _store.MarkReadAsync(message.Id);
            var index = _allMessages.FindIndex(x => x.Id == message.Id);
            if (index >= 0) _allMessages[index] = message with { State = SmsReadState.Read };
        }
    }

    private async void Compose_Click(object sender, RoutedEventArgs e)
    {
        if (!_transport.IsConnected)
        {
            MessageBox.Show("请先连接 WWAN 设备。", "WwanDesk", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dialog = new ComposeWindow { Owner = this };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _log.Info($"开始发送短信，收件人 {dialog.Recipient}。");
            var parts = GsmPduEncoder.EncodeSubmit(dialog.Recipient, dialog.MessageBody);
            foreach (var part in parts)
                await _transport.SendPduAsync(part.PduHex, part.TpduLength);
            var sent = new SmsMessage
            {
                Id = $"sent:{Guid.NewGuid():N}", Folder = SmsFolder.Sent,
                Address = dialog.Recipient, Body = dialog.MessageBody,
                Timestamp = DateTimeOffset.Now, State = SmsReadState.Sent
            };
            await _store.SaveAsync(sent);
            await RefreshFromStoreAsync();
            ShowFolder(SmsFolder.Sent);
            _log.Info($"短信发送完成：{parts.Count} 段已获 MBN 成功回调。");
            StatusLine.Text = $"短信已提交发送，共 {parts.Count} 段。";
            MessageBox.Show($"短信已提交发送（{parts.Count} 段）。", "发送完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            _log.Error("短信发送失败", ex);
            MessageBox.Show(ex.Message, "短信发送失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var message = _selectedMessage;
        if (message is null) return;
        try
        {
            var deviceIndexes = message.DeviceIndexes.Count > 0
                ? message.DeviceIndexes
                : message.DeviceIndex is uint singleIndex ? new List<uint> { singleIndex } : new List<uint>();
            if (deviceIndexes.Count > 0)
            {
                if (!_transport.IsConnected)
                {
                    MessageBox.Show("删除设备中的短信前，请先连接 WWAN。", "WwanDesk", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                foreach (var index in deviceIndexes) await _transport.DeleteAsync(index);
            }
            await _store.DeleteAsync(message.Id);
            await RefreshFromStoreAsync();
            _log.Info($"短信已删除：{message.Id}");
            StatusLine.Text = "短信已删除。";
        }
        catch (Exception ex)
        {
            _log.Error("删除短信失败", ex);
            MessageBox.Show(ex.Message, "删除短信失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        var window = new DiagnosticsWindow(_log) { Owner = this };
        window.ShowDialog();
    }

    protected override void OnClosed(EventArgs e)
    {
        _transport.SmsStatusChanged -= OnSmsStatusChanged;
        _transport.Trace = null;
        _transport.Dispose();
        _syncGate.Dispose();
        base.OnClosed(e);
    }
}
