# TermDeck

A Windows SSH / SFTP / Remote Desktop / TeamViewer client: tabbed sessions, a dual-pane
SFTP file manager and saved connections. Personal project, built in steps.

## Run it

- **Just run:** `app\TermDeck.exe` (self-contained, no .NET install needed).
- **Install:** run `app\TermDeck-Setup-<version>.exe`. It installs to `C:\Program Files\TermDeck`
  (asks for admin), adds a Start menu shortcut (desktop shortcut optional) and an *Apps & features*
  entry with an uninstaller. Running a newer setup updates in place. Your data in `%APPDATA%\TermDeck`
  is kept; the uninstaller asks before deleting it.
- **Build the installer:** publish the exe (below), then `makensis -DVERSION=0.5.0 -DEXE=app\TermDeck.exe installer\TermDeck.nsi`
  ([NSIS 3](https://nsis.sourceforge.io/), also available on Linux as `nsis`).
- **From source:** install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then
  `dotnet run --project src\TermDeck.App`, or open `TermDeck.sln` in Visual Studio / Rider.
- **Tests:** `dotnet test`. SSH integration tests run only when `TERMDECK_SSH_HOST`, `TERMDECK_SSH_PORT`,
  `TERMDECK_SSH_USER`, `TERMDECK_SSH_PASSWORD` (and optionally `TERMDECK_SSH_AUTHKEYS`) point at a test server.
- **Rebuild the exe:**
  `dotnet publish src\TermDeck.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o app`

## Where data lives

Connections are saved in `%APPDATA%\TermDeck\bookmarks.json`. Passwords are encrypted with
Windows DPAPI (current user), so the file is useless on another account or PC.
SSH keys (encrypted the same way) are in `keys.json`, trusted server keys in `known_hosts.json`.

## Layout

| Path | What |
|---|---|
| `src/TermDeck.Core` | Models, storage, encryption. No UI; unit-tested. |
| `src/TermDeck.App` | WPF app (MVVM with CommunityToolkit.Mvvm), dark theme in `Themes/Dark.xaml`. |
| `tests/TermDeck.Core.Tests` | xUnit tests for Core. |

## Shortcuts

| Keys | Action |
|---|---|
| Ctrl+N / Ctrl+Shift+N | New connection / new folder |
| Ctrl+B | Show / hide the connections sidebar |
| Ctrl+F | Search connections (Esc clears) |
| Enter / F2 / Del / Ctrl+D | Open / edit or rename / delete / duplicate selected item |
| Drag and drop | Move connections and folders between folders (drop on empty space = top level) |
| Ctrl+Tab, Ctrl+Shift+Tab | Next / previous tab |
| Ctrl+W (Ctrl+Shift+W inside a terminal) | Close tab |
| Ctrl+K | SSH keys and known hosts |
| Ctrl+, / Ctrl+L | Settings / saved credentials |
| Ctrl+Q | Quick connect without saving: `root@10.0.0.5`, `admin@host:2222`, `sftp://user@host`, `rdp://DOMAIN\user@pc` |
| In a terminal: Ctrl+C with selection / Ctrl+Shift+C | Copy |
| In a terminal: Ctrl+V, Ctrl+Shift+V, right-click | Paste (right-click copies when text is selected) |
| In a terminal: Ctrl+= / Ctrl+- / Ctrl+0, Ctrl+wheel | Font size |

## SFTP file browser

Local disk on the left, server on the right. Tab switches panes; the highlighted pane is the source.

| Keys | Action |
|---|---|
| Enter / double-click | Open folder; open file (server files are downloaded to a temp copy first) |
| Backspace | Up one folder |
| F5 / F6 | Copy / move selection to the other pane's folder |
| F7 / F8 or Del / F2 | New folder / delete / rename |
| Ctrl+R / Ctrl+H / Ctrl+T | Refresh / show hidden files / open an SSH terminal to the same server |
| Drag and drop | Between panes (hold Shift to move), or from Windows Explorer onto the server pane |

Right-click an SSH connection › *Open file browser (SFTP)* to browse files on it (and vice versa).

- **Filter:** Ctrl+F (or the box above each list) shows only matching names; `*` and `?` work; Esc clears.
- **Terminal panel:** Ctrl+` opens an SSH terminal under the panes, already in the server pane's folder
  (VS Code style). The panel's ↪ button cds to the folder shown in the server pane. Ctrl+` inside it hides it.
- **Drag and drop:** between panes (Shift = move), Explorer → server pane (upload), local pane → Explorer
  (copy), and server pane → Explorer (downloads when you drop).

## Settings (Ctrl+, or the gear at the bottom of the left rail)

- **Appearance:** dark, light or "same as Windows" theme (terminals follow), font size of the connections
  tree and file lists, default terminal font size.
- **Shortcuts:** every main-window and file-browser command can be rebound (click the box, press the keys).
  Stored in `settings.json` as overrides only. Ctrl+Shift+W always closes a terminal tab.
- **Window:** minimise and/or close to the notification area (tray). The tray menu has quick connect,
  recent connections and Exit.
- **Logging:** app log (connections, transfers, errors; never passwords) in `%LOCALAPPDATA%\TermDeck\logs`,
  kept 30 days. Optional terminal session logs (plain text, no colour codes) in `logs\sessions`.
- **Import / export:** all connections, folders and credentials as one XML file. Passwords are only exported
  if you choose a passphrase (AES-256-GCM, key from PBKDF2-SHA256). Import adds new connections and updates
  existing ones (same ID); it never deletes.

## Tabs

Drag tabs to reorder them. Right-click a tab to close others / to the right, duplicate it, or pick a
**tab colour** and **border colour** (also in the connection editor; saved per connection and shown in the tree).
Middle-click closes a tab.

## Saved credentials (Ctrl+L)

A credential is a reusable login: username plus password or SSH key (and a domain for RDP). Pick it in a
connection's editor under *Saved credential*; SSH, SFTP, RDP and TeamViewer use it. A password typed at
login with "save" ticked is stored on the credential. Credentials are DPAPI-encrypted in `credentials.json`.
All password fields show a strength meter.

## Remote Desktop and TeamViewer

- **Remote Desktop** opens inside a tab using the RDP control built into Windows. The remote screen
  resizes to fit the tab and your display scaling (servers older than Windows 8.1 / 2012 R2 get a
  stretched picture instead). The toolbar has full screen (Ctrl+Alt+Break to leave), reconnect,
  disconnect and *Open in Remote Desktop app* (mstsc) as a fallback. While the remote screen has focus,
  keys go to the remote PC; click the tab bar first to use TermDeck shortcuts like Ctrl+W.
- **TeamViewer** connections open the installed TeamViewer client with the saved ID and password.
  Right-click › *TeamViewer file transfer* starts a file transfer session instead.

## Roadmap

1. ✅ Skeleton: hideable bookmarks sidebar (folders, drag and drop, search), tabs, encrypted storage
2. ✅ SSH terminal tabs (SSH.NET + xterm.js in WebView2), key manager, known hosts
3. ✅ Dual-pane SFTP browser (local ⇄ remote), transfer queue, drag and drop
4. ✅ Embedded RDP, TeamViewer launch, quick connect, app icon, installer
5. ✅ Feedback round: tab reorder + colours, light theme, font size, custom shortcuts, credentials, password
   strength, XML import/export, file filter, terminal panel, drag out to Explorer, tray, logging
