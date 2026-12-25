using System.Runtime.InteropServices;

namespace WwanDesk.Interop;

internal enum MbnReadyState : uint { Off=0, Initialized=1, SimNotInserted=2, BadSim=3, Failure=4, NotActivated=5, DeviceLocked=6, NoEsimProfile=7 }
public enum MbnSmsFormat : uint { None=0, Pdu=1, Text=2 }
internal enum MbnSmsFlag : uint { All=0, Index=1, New=2, Old=3, Sent=4, Draft=5 }
public enum MbnMessageStatus : uint { New=0, Old=1, Draft=2, Sent=3 }
internal enum MbnRegisterState : uint { None=0, Deregistered=1, Searching=2, Home=3, Roaming=4, Partner=5, Denied=6 }
internal enum MbnRadioState : uint { Off=0, On=1 }
[Flags] internal enum MbnDataClass : uint { None=0, Gprs=1, Edge=2, Umts=4, Hsdpa=8, Hsupa=16, Lte=32, FiveGNsa=64, FiveGSa=128, Cdma1x=0x10000, Evdo=0x20000, EvdoRevA=0x40000, EvdoRevB=0x200000, Custom=0x80000000 }

[StructLayout(LayoutKind.Sequential)]
internal struct MbnSmsFilter { public MbnSmsFlag Flag; public uint MessageIndex; }
[StructLayout(LayoutKind.Sequential)]
internal struct MbnInterfaceCapability
{
    public uint CellularClass; public uint VoiceClass; public uint DataClass;
    [MarshalAs(UnmanagedType.BStr)] public string CustomDataClass;
    public uint GsmBandClass; public uint CdmaBandClass;
    [MarshalAs(UnmanagedType.BStr)] public string CustomBandClass;
    public uint SmsCaps; public uint ControlCaps;
    [MarshalAs(UnmanagedType.BStr)] public string DeviceId;
    [MarshalAs(UnmanagedType.BStr)] public string Manufacturer;
    [MarshalAs(UnmanagedType.BStr)] public string Model;
    [MarshalAs(UnmanagedType.BStr)] public string FirmwareInfo;
}
[StructLayout(LayoutKind.Sequential)]
internal struct MbnProvider
{
    [MarshalAs(UnmanagedType.BStr)] public string ProviderId;
    public uint ProviderState;
    [MarshalAs(UnmanagedType.BStr)] public string ProviderName;
    public uint DataClass;
}
[StructLayout(LayoutKind.Sequential)]
internal struct MbnSmsStatusInfo { public uint Flag; public uint MessageIndex; }

[ComImport, Guid("BDFEE05B-4418-11DD-90ED-001C257CCFF1")]
internal class MbnInterfaceManagerComClass { }

[ComImport, Guid("DCBBBAB6-201B-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnInterfaceManager
{
    [PreserveSig] int GetInterface([MarshalAs(UnmanagedType.LPWStr)] string interfaceId, out IMbnInterface mbnInterface);
    [PreserveSig] int GetInterfaces([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UNKNOWN)] out object[] interfaces);
}

[ComImport, Guid("DCBBBAB6-2001-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnInterface
{
    [PreserveSig] int GetInterfaceId([MarshalAs(UnmanagedType.BStr)] out string interfaceId);
    [PreserveSig] int GetInterfaceCapability(out MbnInterfaceCapability capability);
    [PreserveSig] int GetSubscriberInformation(out IMbnSubscriberInformation subscriberInformation);
    [PreserveSig] int GetReadyState(out MbnReadyState readyState);
    [PreserveSig] int InEmergencyMode([MarshalAs(UnmanagedType.VariantBool)] out bool emergencyMode);
    [PreserveSig] int GetHomeProvider(out MbnProvider provider);
    [PreserveSig] int GetPreferredProviders([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_RECORD)] out MbnProvider[] providers);
    [PreserveSig] int SetPreferredProviders([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_RECORD)] MbnProvider[] providers, out uint requestId);
    [PreserveSig] int GetVisibleProviders(out uint age, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_RECORD)] out MbnProvider[] providers);
    [PreserveSig] int ScanNetwork(out uint requestId);
    [PreserveSig] int GetConnection(out IntPtr connection);
}

[ComImport, Guid("459ECC43-BCF5-11DC-A8A8-001321F1405F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnSubscriberInformation
{
    [PreserveSig] int GetSubscriberId([MarshalAs(UnmanagedType.BStr)] out string subscriberId);
    [PreserveSig] int GetSimIccId([MarshalAs(UnmanagedType.BStr)] out string simIccId);
    [PreserveSig] int GetTelephoneNumbers([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_BSTR)] out string[] telephoneNumbers);
}
[ComImport, Guid("DCBBBAB6-2003-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnSignal
{
    [PreserveSig] int GetSignalStrength(out uint signalStrength);
    [PreserveSig] int GetSignalError(out uint signalError);
}
[ComImport, Guid("DCBBBAB6-2009-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnRegistration
{
    [PreserveSig] int GetRegisterState(out MbnRegisterState registerState);
    [PreserveSig] int GetRegisterMode(out uint registerMode);
    [PreserveSig] int GetProviderId([MarshalAs(UnmanagedType.BStr)] out string providerId);
    [PreserveSig] int GetProviderName([MarshalAs(UnmanagedType.BStr)] out string providerName);
    [PreserveSig] int GetRoamingText([MarshalAs(UnmanagedType.BStr)] out string roamingText);
    [PreserveSig] int GetAvailableDataClasses(out uint availableDataClasses);
    [PreserveSig] int GetCurrentDataClass(out uint currentDataClass);
    [PreserveSig] int GetRegistrationNetworkError(out uint registrationNetworkError);
    [PreserveSig] int GetPacketAttachNetworkError(out uint packetAttachNetworkError);
    [PreserveSig] int SetRegisterMode(uint registerMode, [MarshalAs(UnmanagedType.LPWStr)] string providerId, uint dataClass, out uint requestId);
}
[ComImport, Guid("DCCCCAB6-201F-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnRadio
{
    [PreserveSig] int GetSoftwareRadioState(out MbnRadioState softwareRadioState);
    [PreserveSig] int GetHardwareRadioState(out MbnRadioState hardwareRadioState);
    [PreserveSig] int SetSoftwareRadioState(MbnRadioState radioState, out uint requestId);
}

[ComImport, Guid("DCBBBAB6-2015-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnSms
{
    [PreserveSig] int GetSmsConfiguration(out IMbnSmsConfiguration configuration);
    [PreserveSig] int SetSmsConfiguration(IMbnSmsConfiguration configuration, out uint requestId);
    [PreserveSig] int SmsSendPdu([MarshalAs(UnmanagedType.LPWStr)] string pduData, byte size, out uint requestId);
    [PreserveSig] int SmsSendCdma([MarshalAs(UnmanagedType.LPWStr)] string address, uint encoding, uint language, uint sizeInCharacters, [MarshalAs(UnmanagedType.LPWStr)] string message, out uint requestId);
    [PreserveSig] int SmsSendCdmaPdu([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UI1)] byte[] message, out uint requestId);
    [PreserveSig] int SmsRead(ref MbnSmsFilter filter, MbnSmsFormat format, out uint requestId);
    [PreserveSig] int SmsDelete(ref MbnSmsFilter filter, out uint requestId);
    [PreserveSig] int GetSmsStatus(out MbnSmsStatusInfo status);
}
[ComImport, Guid("DCBBBAB6-2013-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnSmsReadPdu
{
    [PreserveSig] int GetIndex(out uint index);
    [PreserveSig] int GetStatus(out MbnMessageStatus status);
    [PreserveSig] int GetPduData([MarshalAs(UnmanagedType.BStr)] out string pduData);
    [PreserveSig] int GetMessage([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UI1)] out byte[] message);
}
[ComImport, Guid("DCBBBAB6-2012-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMbnSmsConfiguration
{
    [PreserveSig] int GetServiceCenterAddress([MarshalAs(UnmanagedType.BStr)] out string address);
    [PreserveSig] int SetServiceCenterAddress([MarshalAs(UnmanagedType.LPWStr)] string address);
    [PreserveSig] int GetMaxMessageIndex(out uint index);
    [PreserveSig] int GetCdmaShortMessageSize(out uint size);
    [PreserveSig] int GetSmsFormat(out MbnSmsFormat format);
    [PreserveSig] int SetSmsFormat(MbnSmsFormat format);
}
[Guid("DCBBBAB6-2016-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), ComVisible(true)]
public interface IMbnSmsEventSink
{
    [PreserveSig] int OnSmsConfigurationChange(IntPtr sms);
    [PreserveSig] int OnSetSmsConfigurationComplete(IntPtr sms, uint requestId, int status);
    [PreserveSig] int OnSmsSendComplete(IntPtr sms, uint requestId, int status);
    [PreserveSig] int OnSmsReadComplete(IntPtr sms, MbnSmsFormat format, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UNKNOWN)] object[] messages, [MarshalAs(UnmanagedType.VariantBool)] bool moreMessages, uint requestId, int status);
    [PreserveSig] int OnSmsNewClass0Message(IntPtr sms, MbnSmsFormat format, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UNKNOWN)] object[] messages);
    [PreserveSig] int OnSmsDeleteComplete(IntPtr sms, uint requestId, int status);
    [PreserveSig] int OnSmsStatusChange(IntPtr sms);
}
