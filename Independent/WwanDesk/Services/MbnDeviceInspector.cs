using System.Runtime.InteropServices;
using WwanDesk.Interop;
using WwanDesk.Models;

namespace WwanDesk.Services;

/// <summary>Read-only snapshot of Windows Mobile Broadband device, SIM, registration, radio and SMS configuration.</summary>
public sealed class MbnDeviceInspector
{
    private readonly DiagnosticLog _log;
    public MbnDeviceInspector(DiagnosticLog log) => _log = log;

    public DeviceSnapshot Read()
    {
        var details = new List<string>();
        var result = new DeviceSnapshot();
        object? managerObject = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("BDFEE05B-4418-11DD-90ED-001C257CCFF1"), true)!;
            managerObject = Activator.CreateInstance(type) ?? throw new InvalidOperationException("无法创建 MBN Interface Manager。");
            var manager = (IMbnInterfaceManager)managerObject;
            var hr = manager.GetInterfaces(out var interfaces);
            Check(hr, "枚举 WWAN 接口");
            if (interfaces is null || interfaces.Length == 0)
            {
                details.Add("MBN 接口枚举成功，但没有返回 WWAN 设备。");
                _log.Warn("没有枚举到 WWAN 接口。");
                return result with { Diagnostics = details };
            }

            foreach (var candidate in interfaces)
            {
                if (candidate is not IMbnInterface mbn) continue;
                try
                {
                    var snapshot = ReadInterface(mbn, details);
                    if (snapshot is not null) { result = snapshot; break; }
                }
                catch (Exception ex) { details.Add($"接口读取失败：{ex.Message}"); _log.Warn(ex.Message); }
            }
            _log.Info($"设备诊断采集完成：{result.InterfaceId}");
            return result with { Diagnostics = details };
        }
        catch (Exception ex)
        {
            details.Add($"MBN 初始化失败：{ex.Message} (HRESULT=0x{ex.HResult:X8})");
            _log.Error("MBN 设备诊断失败", ex);
            return result with { Diagnostics = details };
        }
        finally
        {
            if (managerObject is not null && Marshal.IsComObject(managerObject))
                try { Marshal.FinalReleaseComObject(managerObject); } catch { }
        }
    }

    private DeviceSnapshot? ReadInterface(IMbnInterface mbn, List<string> details)
    {
        var hr = mbn.GetInterfaceId(out var id);
        if (hr < 0) { details.Add($"GetInterfaceId 失败：0x{hr:X8}"); return null; }
        var stateHr = mbn.GetReadyState(out var ready);
        var capsHr = mbn.GetInterfaceCapability(out var caps);
        var snapshot = new DeviceSnapshot
        {
            InterfaceId = id,
            ReadyState = stateHr < 0 ? $"读取失败 0x{stateHr:X8}" : ready.ToString(),
            Manufacturer = capsHr < 0 ? "读取失败" : (caps.Manufacturer ?? "—"),
            Model = capsHr < 0 ? "读取失败" : (caps.Model ?? "—"),
            Firmware = capsHr < 0 ? "读取失败" : (caps.FirmwareInfo ?? "—"),
            DeviceId = capsHr < 0 ? "读取失败" : (caps.DeviceId ?? "—"),
            DataClass = capsHr < 0 ? "读取失败" : FormatDataClass(caps.DataClass)
        };
        if (capsHr < 0) details.Add($"GetInterfaceCapability 失败：0x{capsHr:X8}");

        if (mbn.GetSubscriberInformation(out var subscriber) >= 0 && subscriber is not null)
        {
            try
            {
                if (subscriber.GetSubscriberId(out var imsi) >= 0) snapshot = snapshot with { SubscriberId = EmptyAsDash(imsi) };
                if (subscriber.GetSimIccId(out var iccid) >= 0) snapshot = snapshot with { SimIccId = EmptyAsDash(iccid) };
                if (subscriber.GetTelephoneNumbers(out var numbers) >= 0 && numbers?.Length > 0)
                    snapshot = snapshot with { PhoneNumber = string.Join(", ", numbers.Where(x => !string.IsNullOrWhiteSpace(x))) };
            }
            catch (Exception ex) { details.Add($"SIM 信息读取失败：{ex.Message}"); }
        }
        else details.Add("SIM/订户信息接口不可用或 SIM 尚未就绪。");

        if (mbn.GetHomeProvider(out var provider) >= 0)
            snapshot = snapshot with { ProviderName = EmptyAsDash(provider.ProviderName), ProviderId = EmptyAsDash(provider.ProviderId) };
        else details.Add("GetHomeProvider 未能返回归属运营商。");

        var registration = mbn as IMbnRegistration;
        if (registration is not null)
        {
            if (registration.GetRegisterState(out var reg) >= 0) snapshot = snapshot with { RegistrationState = reg.ToString() };
            else details.Add("网络注册状态读取失败。");
            if (registration.GetProviderName(out var providerName) >= 0 && !string.IsNullOrWhiteSpace(providerName))
                snapshot = snapshot with { ProviderName = providerName };
            if (registration.GetProviderId(out var providerId) >= 0 && !string.IsNullOrWhiteSpace(providerId))
                snapshot = snapshot with { ProviderId = providerId };
            if (registration.GetCurrentDataClass(out var current) >= 0)
                snapshot = snapshot with { DataClass = FormatDataClass(current) };
            else details.Add("当前数据制式读取失败。");
        }
        else details.Add("当前接口未暴露 IMbnRegistration。");

        if (mbn is IMbnRadio radio)
        {
            if (radio.GetHardwareRadioState(out var hardware) >= 0) snapshot = snapshot with { HardwareRadio = hardware.ToString() };
            if (radio.GetSoftwareRadioState(out var software) >= 0) snapshot = snapshot with { SoftwareRadio = software.ToString() };
        }
        else details.Add("当前接口未暴露 IMbnRadio。");

        if (mbn is IMbnSignal signal)
        {
            if (signal.GetSignalStrength(out var strength) >= 0) snapshot = snapshot with { SignalStrength = $"{strength}%" };
            else details.Add("信号强度读取失败。");
            if (signal.GetSignalError(out var error) >= 0) snapshot = snapshot with { SignalError = error.ToString() };
        }
        else details.Add("当前接口未暴露 IMbnSignal。");

        if (mbn is IMbnSms sms)
        {
            var configHr = sms.GetSmsConfiguration(out var config);
            if (configHr >= 0 && config is not null)
            {
                if (config.GetSmsFormat(out var format) >= 0) snapshot = snapshot with { SmsFormat = format.ToString() };
                if (config.GetServiceCenterAddress(out var sca) >= 0) snapshot = snapshot with { SmsServiceCenter = EmptyAsDash(sca) };
                if (config.GetMaxMessageIndex(out var max) >= 0) snapshot = snapshot with { SmsCapacity = $"索引上限 {max}" };
            }
            else details.Add($"GetSmsConfiguration 失败：HRESULT=0x{configHr:X8}");
            var smsStatusHr = sms.GetSmsStatus(out var smsStatus);
            if (smsStatusHr >= 0)
                snapshot = snapshot with { SmsStatus = $"标志 {smsStatus.Flag}，索引 {smsStatus.MessageIndex}" };
            else details.Add($"GetSmsStatus 失败：HRESULT=0x{smsStatusHr:X8}");
        }
        else details.Add("当前接口未暴露 IMbnSms。");

        details.Insert(0, $"接口 {id}；MBN ReadyState HRESULT=0x{stateHr:X8}；Capability HRESULT=0x{capsHr:X8}");
        return snapshot;
    }

    private static void Check(int hr, string operation)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }
    private static string EmptyAsDash(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
    private static string FormatDataClass(uint value)
    {
        var flags = (MbnDataClass)value;
        var names = Enum.GetValues<MbnDataClass>().Where(x => x != MbnDataClass.None && (flags & x) == x).Select(x => x.ToString()).ToArray();
        return names.Length == 0 ? $"None (0x{value:X8})" : string.Join(" + ", names);
    }
}
