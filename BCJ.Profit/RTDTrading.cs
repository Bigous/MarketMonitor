using System.Runtime.InteropServices;

namespace RTDTrading;

// COM interfaces from the Profit RTDTrading 1.0 type library.
[ComImport]
[Guid("EC0E6191-DB51-11D3-8F3E-00C04F3651B8")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IRtdServer
{
    [DispId(10)]
    int ServerStart([In, MarshalAs(UnmanagedType.Interface)] IRTDUpdateEvent callbackObject);

    [DispId(11)]
    [return: MarshalAs(UnmanagedType.Struct)]
    object ConnectData(
        [In] int topicId,
        [In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array strings,
        [In, Out] ref bool getNewValues);

    [DispId(12)]
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)]
    Array RefreshData([In, Out] ref int topicCount);

    [DispId(13)]
    void DisconnectData([In] int topicId);

    [DispId(14)]
    int Heartbeat();

    [DispId(15)]
    void ServerTerminate();
}

[ComImport]
[Guid("A43788C1-D91B-11D3-8F39-00C04F3651B8")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IRTDUpdateEvent
{
    [DispId(10)]
    void UpdateNotify();

    [DispId(11)]
    int HeartbeatInterval { get; [param: In] set; }

    [DispId(12)]
    void Disconnect();
}
