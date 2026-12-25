namespace WwanDesk.Models;

public sealed record DeviceSnapshot
{
    public string InterfaceId { get; init; } = "未检测";
    public string ReadyState { get; init; } = "未知";
    public string Manufacturer { get; init; } = "—";
    public string Model { get; init; } = "—";
    public string Firmware { get; init; } = "—";
    public string DeviceId { get; init; } = "—";
    public string SubscriberId { get; init; } = "—";
    public string SimIccId { get; init; } = "—";
    public string PhoneNumber { get; init; } = "—";
    public string ProviderName { get; init; } = "—";
    public string ProviderId { get; init; } = "—";
    public string RegistrationState { get; init; } = "未知";
    public string DataClass { get; init; } = "未知";
    public string HardwareRadio { get; init; } = "未知";
    public string SoftwareRadio { get; init; } = "未知";
    public string SignalStrength { get; init; } = "未知";
    public string SignalError { get; init; } = "未知";
    public string SmsFormat { get; init; } = "未知";
    public string SmsServiceCenter { get; init; } = "—";
    public string SmsCapacity { get; init; } = "—";
    public string SmsStatus { get; init; } = "—";
    public string CapturedAt { get; init; } = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz");
    public IReadOnlyList<string> Diagnostics { get; init; } = Array.Empty<string>();
    public string ToReport() => string.Join(Environment.NewLine, new[]
    {
        "WwanDesk 设备诊断报告", $"采集时间：{CapturedAt}", $"接口 ID：{InterfaceId}",
        $"设备状态：{ReadyState}", $"厂商：{Manufacturer}", $"型号：{Model}", $"固件：{Firmware}",
        $"设备 ID：{DeviceId}", $"IMSI：{SubscriberId}", $"ICCID：{SimIccId}", $"本机号码：{PhoneNumber}",
        $"运营商：{ProviderName}", $"运营商代码：{ProviderId}", $"注册状态：{RegistrationState}",
        $"数据制式：{DataClass}", $"硬件射频：{HardwareRadio}", $"软件射频：{SoftwareRadio}",
        $"信号强度：{SignalStrength}", $"信号误差：{SignalError}", $"短信格式：{SmsFormat}",
        $"短信中心：{SmsServiceCenter}", $"短信容量：{SmsCapacity}", $"短信状态：{SmsStatus}",
        "", "诊断明细：", string.Join(Environment.NewLine, Diagnostics)
    });
}
