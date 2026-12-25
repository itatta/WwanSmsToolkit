using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WwanDesk.Interop;

namespace WwanDesk.Services;

public sealed record RawSmsRecord(uint Index, MbnMessageStatus Status, string Pdu);

/// <summary>Independent adapter over the Windows Mobile Broadband SMS COM contract.</summary>
public sealed class MbnSmsTransport : IDisposable
{
    private readonly ConcurrentDictionary<uint, ReadOperation> _reads = new();
    private readonly ConcurrentDictionary<uint, TaskCompletionSource> _sends = new();
    private readonly ConcurrentDictionary<uint, TaskCompletionSource> _deletes = new();
    // COM callbacks can arrive before the initiating method returns its request ID.
    private readonly object _requestGate = new();
    private readonly ConcurrentDictionary<uint, ConcurrentQueue<(object[] Messages, bool More, int Status)>> _earlyReads = new();
    private readonly ConcurrentDictionary<uint, int> _earlySends = new();
    private readonly ConcurrentDictionary<uint, int> _earlyDeletes = new();
    private IMbnInterfaceManager? _manager;
    private IMbnSms? _sms;
    private IConnectionPoint? _connectionPoint;
    private int _cookie;
    private SmsEventSink? _sink;

    public bool IsConnected => _sms is not null;
    public string? InterfaceId { get; private set; }
    public event Action? SmsStatusChanged;
    public event Action<string>? Trace;
    private void WriteTrace(string message) { try { Trace?.Invoke(message); } catch { } }
    private int RaiseSmsStatusChanged() { WriteTrace("MBN 收到短信状态变更事件。"); try { SmsStatusChanged?.Invoke(); } catch { } return 0; }

    public IReadOnlyList<string> Connect()
    {
        Disconnect();
        var classType = Type.GetTypeFromCLSID(new Guid("BDFEE05B-4418-11DD-90ED-001C257CCFF1"), throwOnError:true)!;
        var managerObject = Activator.CreateInstance(classType) ?? throw new InvalidOperationException("Windows WWAN interface manager could not be created.");
        _manager = (IMbnInterfaceManager)managerObject;
        var hr = _manager.GetInterfaces(out var interfaces);
        Marshal.ThrowExceptionForHR(hr);
        var found = new List<string>();

        foreach (var item in interfaces ?? Array.Empty<object>())
        {
            if (item is not IMbnInterface networkInterface) continue;
            if (networkInterface.GetInterfaceId(out var id) < 0) continue;
            found.Add(id);
            if (_sms is not null) continue;
            if (networkInterface.GetReadyState(out _) < 0) continue;
            _sms = networkInterface as IMbnSms;
            if (_sms is not null) InterfaceId = id;
        }

        if (_sms is null)
        {
            Disconnect();
            return found;
        }

        Subscribe(managerObject);
        return found;
    }

    private void Subscribe(object managerObject)
    {
        if (managerObject is not IConnectionPointContainer container)
            throw new InvalidOperationException("Windows WWAN manager does not expose SMS event notifications.");
        var iid = typeof(IMbnSmsEventSink).GUID;
        container.FindConnectionPoint(ref iid, out _connectionPoint);
        if (_connectionPoint is null)
            throw new InvalidOperationException("Windows WWAN SMS event connection point is unavailable.");
        _sink = new SmsEventSink(this);
        _connectionPoint.Advise(_sink, out _cookie);
        if (_cookie == 0)
            throw new InvalidOperationException("Windows WWAN SMS event subscription failed.");
    }

    public async Task<IReadOnlyList<RawSmsRecord>> ReadAllAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var sms = _sms ?? throw new InvalidOperationException("No WWAN SMS interface is connected.");
        var filter = new MbnSmsFilter { Flag = MbnSmsFlag.All, MessageIndex = 0 };
        var hr = sms.SmsRead(ref filter, MbnSmsFormat.Pdu, out var requestId);
        WriteTrace($"SmsRead 已提交：HRESULT=0x{hr:X8}，RequestId={requestId}，Filter={filter.Flag}，Format=PDU。");
        Marshal.ThrowExceptionForHR(hr);
        var operation = new ReadOperation();
        lock (_requestGate)
        {
            if (!_reads.TryAdd(requestId, operation)) throw new InvalidOperationException("Duplicate WWAN request identifier.");
            if (_earlyReads.TryRemove(requestId, out var early))
                while (early.TryDequeue(out var callback)) CompleteReadCore(requestId, operation, callback.Messages, callback.More, callback.Status);
        }
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout ?? TimeSpan.FromSeconds(45));
        using var registration = timeoutCts.Token.Register(() => { if (_reads.TryRemove(requestId, out var pending)) pending.Completion.TrySetCanceled(timeoutCts.Token); });
        return await operation.Completion.Task.ConfigureAwait(false);
    }

    public async Task SendPduAsync(string pduWithoutSmsc, byte tpduLength, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var sms = _sms ?? throw new InvalidOperationException("No WWAN SMS interface is connected.");
        // The original, device-validated WwanSmsToolkit sends an SMSC-length octet (00)
        // before the TPDU. MBN's size parameter remains TPDU length, excluding SMSC.
        var pduForMbn = "00" + pduWithoutSmsc;
        WriteTrace($"SmsSendPdu 提交：已附加空 SMSC 长度字段，PDU字符数={pduForMbn.Length}，TPDU长度={tpduLength}。");
        var hr = sms.SmsSendPdu(pduForMbn, tpduLength, out var requestId);
        WriteTrace($"SmsSendPdu 返回：HRESULT=0x{hr:X8}，RequestId={requestId}。");
        Marshal.ThrowExceptionForHR(hr);
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_requestGate)
        {
            if (!_sends.TryAdd(requestId, tcs)) throw new InvalidOperationException("Duplicate WWAN request identifier.");
            if (_earlySends.TryRemove(requestId, out var earlyStatus)) CompletePending(tcs, earlyStatus, "WWAN SMS send failed.");
        }
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout ?? TimeSpan.FromSeconds(45));
        using var registration = timeoutCts.Token.Register(() => { if (_sends.TryRemove(requestId, out var pending)) pending.TrySetCanceled(timeoutCts.Token); });
        await tcs.Task.ConfigureAwait(false);
    }

    private int CompleteRead(uint requestId, object[] messages, bool moreMessages, int status)
    {
        lock (_requestGate)
        {
            WriteTrace($"OnSmsReadComplete：RequestId={requestId}，Status=0x{status:X8}，Messages={messages?.Length ?? 0}，More={moreMessages}。");
            if (!_reads.TryGetValue(requestId, out var operation))
            {
                var queue = _earlyReads.GetOrAdd(requestId, _ => new ConcurrentQueue<(object[], bool, int)>());
                queue.Enqueue((messages ?? Array.Empty<object>(), moreMessages, status));
                return 0;
            }
            CompleteReadCore(requestId, operation, messages, moreMessages, status);
            return 0;
        }
    }

    private void CompleteReadCore(uint requestId, ReadOperation operation, object[] messages, bool moreMessages, int status)
    {
        if (status < 0)
        {
            if (_reads.TryRemove(requestId, out var failed))
                failed.Completion.TrySetException(Marshal.GetExceptionForHR(status) ?? new COMException("WWAN SMS read failed.", status));
            return;
        }
        foreach (var value in messages ?? Array.Empty<object>())
        {
            if (value is not IMbnSmsReadPdu message) { WriteTrace($"SmsRead 回调对象类型不匹配：{value?.GetType().FullName ?? "null"}"); continue; }
            var indexHr = message.GetIndex(out var index);
            var stateHr = message.GetStatus(out var state);
            var pduHr = message.GetPduData(out var pdu);
            if (indexHr < 0 || stateHr < 0 || pduHr < 0)
            {
                WriteTrace($"短信记录读取失败：Index=0x{indexHr:X8}，Status=0x{stateHr:X8}，PDU=0x{pduHr:X8}。");
                continue;
            }
            WriteTrace($"读取到设备短信：Index={index}，Status={state}，PDU字节数={(pdu?.Length ?? 0) / 2}。");
            lock (operation.Records) operation.Records.Add(new RawSmsRecord(index, state, pdu));
        }
        if (!moreMessages && _reads.TryRemove(requestId, out var completed))
        {
            IReadOnlyList<RawSmsRecord> snapshot;
            lock (completed.Records) snapshot = completed.Records.ToArray();
            completed.Completion.TrySetResult(snapshot);
        }
    }

    private int CompleteSend(uint requestId, int status)
    {
        lock (_requestGate)
        {
            WriteTrace($"OnSmsSendComplete：RequestId={requestId}，Status=0x{status:X8}。");
            if (!_sends.TryRemove(requestId, out var pending)) { _earlySends[requestId] = status; return 0; }
            CompletePending(pending, status, "WWAN SMS send failed.");
            return 0;
        }
    }

    private int CompleteDelete(uint requestId, int status)
    {
        lock (_requestGate)
        {
            if (!_deletes.TryRemove(requestId, out var pending)) { _earlyDeletes[requestId] = status; return 0; }
            CompletePending(pending, status, "WWAN SMS delete failed.");
            return 0;
        }
    }

    private static void CompletePending(TaskCompletionSource pending, int status, string message)
    {
        if (status < 0) pending.TrySetException(Marshal.GetExceptionForHR(status) ?? new COMException(message, status));
        else pending.TrySetResult();
    }

    public async Task DeleteAsync(uint messageIndex, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var sms = _sms ?? throw new InvalidOperationException("No WWAN SMS interface is connected.");
        var filter = new MbnSmsFilter { Flag = MbnSmsFlag.Index, MessageIndex = messageIndex };
        var hr = sms.SmsDelete(ref filter, out var requestId);
        Marshal.ThrowExceptionForHR(hr);
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_requestGate)
        {
            if (!_deletes.TryAdd(requestId, tcs)) throw new InvalidOperationException("Duplicate WWAN request identifier.");
            if (_earlyDeletes.TryRemove(requestId, out var earlyStatus)) CompletePending(tcs, earlyStatus, "WWAN SMS delete failed.");
        }
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout ?? TimeSpan.FromSeconds(45));
        using var registration = timeoutCts.Token.Register(() => { if (_deletes.TryRemove(requestId, out var pending)) pending.TrySetCanceled(timeoutCts.Token); });
        await tcs.Task.ConfigureAwait(false);
    }

    public void Disconnect()
    {
        try { if (_connectionPoint is not null && _cookie != 0) _connectionPoint.Unadvise(_cookie); } catch { }
        _connectionPoint = null; _cookie = 0; _sink = null; _sms = null; InterfaceId = null;
        if (_manager is not null) { try { Marshal.FinalReleaseComObject(_manager); } catch { } }
        _manager = null;
        foreach (var pending in _reads.Values) pending.Completion.TrySetCanceled();
        foreach (var pending in _sends.Values) pending.TrySetCanceled();
        foreach (var pending in _deletes.Values) pending.TrySetCanceled();
        _reads.Clear(); _sends.Clear(); _deletes.Clear(); _earlyReads.Clear(); _earlySends.Clear(); _earlyDeletes.Clear();
    }

    public void Dispose() => Disconnect();

    private sealed class ReadOperation
    {
        public TaskCompletionSource<IReadOnlyList<RawSmsRecord>> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<RawSmsRecord> Records { get; } = new();
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class SmsEventSink : IMbnSmsEventSink
    {
        private readonly MbnSmsTransport _owner;
        public SmsEventSink(MbnSmsTransport owner) => _owner = owner;
        public int OnSmsConfigurationChange(IntPtr sms) => 0;
        public int OnSetSmsConfigurationComplete(IntPtr sms, uint requestId, int status) => 0;
        public int OnSmsSendComplete(IntPtr sms, uint requestId, int status) => _owner.CompleteSend(requestId, status);
        public int OnSmsReadComplete(IntPtr sms, MbnSmsFormat format, object[] messages, bool moreMessages, uint requestId, int status) => _owner.CompleteRead(requestId, messages, moreMessages, status);
        public int OnSmsNewClass0Message(IntPtr sms, MbnSmsFormat format, object[] messages) => 0;
        public int OnSmsDeleteComplete(IntPtr sms, uint requestId, int status) => _owner.CompleteDelete(requestId, status);
        public int OnSmsStatusChange(IntPtr sms) => _owner.RaiseSmsStatusChanged();
    }
}
