namespace TermDeck.Core.Models;

public enum ConnectionType
{
    Ssh,
    Sftp,
    Rdp,
    TeamViewer,
}

public enum AuthMethod
{
    Password,
    Key,
    Agent,
}

public static class ConnectionDefaults
{
    public static int DefaultPort(ConnectionType type) => type switch
    {
        ConnectionType.Ssh => 22,
        ConnectionType.Sftp => 22,
        ConnectionType.Rdp => 3389,
        _ => 0,
    };

    public static string DisplayName(ConnectionType type) => type switch
    {
        ConnectionType.Ssh => "SSH",
        ConnectionType.Sftp => "SFTP",
        ConnectionType.Rdp => "Remote Desktop",
        ConnectionType.TeamViewer => "TeamViewer",
        _ => type.ToString(),
    };

    public static bool UsesHost(ConnectionType type) => type != ConnectionType.TeamViewer;

    public static bool UsesKeyAuth(ConnectionType type) => type is ConnectionType.Ssh or ConnectionType.Sftp;
}
