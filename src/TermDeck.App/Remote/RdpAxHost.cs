using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TermDeck.App.Remote;

/// <summary>
/// Hosts the Remote Desktop ActiveX control that ships with Windows (mstscax.dll).
/// Talks to it late-bound so no interop assemblies are needed.
/// </summary>
public sealed class RdpAxHost : AxHost
{
    /// <summary>Newest first. Windows 10/11 have all of them.</summary>
    public static readonly string[] ClassIds =
    {
        "8B918B82-7985-4C24-89DF-C33AD2BBFBCD", // MsRdpClient9NotSafeForScripting
        "54D38BF7-B1EF-4479-9674-1BD6EA465258", // MsRdpClient8NotSafeForScripting
        "A9D7038D-B5ED-472E-9C47-94BEA90A5910", // MsRdpClient7NotSafeForScripting
        "A41A4187-5A86-4E26-B40A-856F9035D9CB", // MsTscAx (oldest)
    };

    public RdpAxHost(string clsid) : base(clsid) { }

    /// <summary>The control's IDispatch, for late-bound calls.</summary>
    public dynamic Ocx => GetOcx() ?? throw new InvalidOperationException("The Remote Desktop control did not start.");

    public object? RawOcx => GetOcx();

    /// <summary>Creates the first control class that is registered on this PC.</summary>
    public static RdpAxHost Create(Control parent, out string? error)
    {
        error = null;
        foreach (var id in ClassIds)
        {
            RdpAxHost? host = null;
            try
            {
                host = new RdpAxHost(id) { Dock = DockStyle.Fill };
                ((System.ComponentModel.ISupportInitialize)host).BeginInit();
                parent.Controls.Add(host);
                ((System.ComponentModel.ISupportInitialize)host).EndInit();
                host.CreateControl();
                if (host.GetOcx() is not null) return host;
                throw new COMException("No control object.");
            }
            catch (Exception ex)
            {
                error = ex.Message;
                if (host is not null)
                {
                    parent.Controls.Remove(host);
                    try { host.Dispose(); } catch { /* ignore */ }
                }
            }
        }
        throw new InvalidOperationException("The Windows Remote Desktop control isn't available: " + error);
    }
}

/// <summary>Lets us hand the control a password without exposing it to scripts.</summary>
[ComImport, Guid("C1E6743A-41C1-4A74-832A-0DD06C1C7A0E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMsTscNonScriptable
{
    void SetClearTextPassword([In, MarshalAs(UnmanagedType.BStr)] string password);
}

/// <summary>DISPIDs of the control's event interface (IMsTscAxEvents).</summary>
internal static class RdpEvents
{
    public static readonly Guid Iid = new("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6");
    public const int OnConnecting = 1;
    public const int OnConnected = 2;
    public const int OnLoginComplete = 3;
    public const int OnDisconnected = 4;
    public const int OnEnterFullScreenMode = 5;
    public const int OnLeaveFullScreenMode = 6;
}
