using System.Runtime.InteropServices;

namespace WwanDesk.Interop;

internal enum MbnReadyState : uint { Off=0, Initialized=1, SimNotInserted=2, BadSim=3, Failure=4, NotActivated=5, DeviceLocked=6, NoEsimProfile=7 }
internal enum MbnSmsFormat : uint { None=0, Pdu=1, Text=2 }
internal enum MbnSmsFlag : uint { All=0, Index=1, New=2, Old=3, Sent=4, Draft=5 }
internal enum MbnMessageStatus : uint { New=0, Old=1, Draft=2, Sent=3 }

[StructLayout(LayoutKind.Sequential)]
internal struct MbnSmsFilter { public MbnSmsFlag Flag; public uint MessageIndex; }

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
    [PreserveSig] int GetInterfaceCapability(out IntPtr capability);
    [PreserveSig] int GetSubscriberInformation(out IntPtr subscriberInformation);
    [PreserveSig] int GetReadyState(out MbnReadyState readyState);
    [PreserveSig] int InEmergencyMode([MarshalAs(UnmanagedType.VariantBool)] out bool emergencyMode);
    [PreserveSig] int GetHomeProvider(out IntPtr provider);
    [PreserveSig] int GetPreferredProviders(out IntPtr providers);
    [PreserveSig] int SetPreferredProviders(IntPtr providers, out uint requestId);
    [PreserveSig] int GetVisibleProviders(out uint age, out IntPtr providers);
    [PreserveSig] int ScanNetwork(out uint requestId);
    [PreserveSig] int GetConnection(out IntPtr connection);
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
    [PreserveSig] int GetSmsStatus(out IntPtr status);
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

// Connection-point callback contract. This interface is deliberately implemented by our own sink class.
[Guid("DCBBBAB6-2016-4BBB-AAEE-338E368AF6FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[ComVisible(true)]
internal interface IMbnSmsEventSink
{
    [PreserveSig] int OnSmsConfigurationChange(IMbnSms sms);
    [PreserveSig] int OnSetSmsConfigurationComplete(IMbnSms sms, uint requestId, int status);
    [PreserveSig] int OnSmsSendComplete(IMbnSms sms, uint requestId, int status);
    [PreserveSig] int OnSmsReadComplete(IMbnSms sms, MbnSmsFormat format, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UNKNOWN)] object[] messages, [MarshalAs(UnmanagedType.VariantBool)] bool moreMessages, uint requestId, int status);
    [PreserveSig] int OnSmsNewClass0Message(IMbnSms sms, MbnSmsFormat format, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_UNKNOWN)] object[] messages);
    [PreserveSig] int OnSmsDeleteComplete(IMbnSms sms, uint requestId, int status);
    [PreserveSig] int OnSmsStatusChange(IMbnSms sms);
}
