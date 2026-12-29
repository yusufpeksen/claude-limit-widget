# Claude Limit Widget

[Türkçe](README.tr.md)

Shows your Claude 5-hour and weekly limits inside the Windows taskbar, next to the clock, on every monitor.
It uses the sign-in Claude Code already has on your PC, so there is nothing to log in to.

![Widget styles, limits panel and settings](docs/preview.png)

- **Left click** opens the details: reset times and weekly usage by product.
- **Right click** opens the menu: Refresh, Settings, Quit.
- The colour turns yellow, then red, as you get close to a limit.
- If another program sits next to the clock, the widget moves to its left.

## Settings

- **Theme:** Claude, Ocean, Forest, Violet, Rose, Mono or your own colour
- **Widget style:** bars, rings or text
- **Panel:** automatic, dark or light
- **Percent:** used or left
- **Refresh:** every 2, 5 or 10 minutes
- **Language:** automatic, Turkish or English
- **On/off:** logo, time until reset, all monitors, start with Windows

## Install

1. **[Download ClaudeLimitWidget.exe](https://github.com/yusufpeksen/claude-limit-widget/releases/latest/download/ClaudeLimitWidget.exe)** and put it in a folder you will keep.
2. Run it. There is nothing to install.
3. To start it with Windows, right-click the widget, open Settings and turn on "Start with Windows".

The exe is not code-signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.

You need Windows 10 (1809 or later) or Windows 11, x64 or ARM64, and [Claude Code](https://claude.com/claude-code) signed in with a Claude subscription.
Older Windows versions are not supported because Claude Code does not run on them.
On a vertical taskbar the widget switches to a compact ring layout.

To remove it, turn off "Start with Windows" in Settings, choose Quit and delete the exe.
Settings and the last known limits are in `%LOCALAPPDATA%\ClaudeLimitWidget`.

## Privacy and limitations

- The widget reads the token from `%USERPROFILE%\.claude\.credentials.json` (or `CLAUDE_CONFIG_DIR`).
  It never writes to that file or stores the token, and it sends the token only to `api.anthropic.com`.
- It does not renew an expired token, because that could sign Claude Code out. The widget fades until you use Claude Code again.
- It relies on an undocumented Anthropic endpoint (`/api/oauth/usage`), and Windows has no official way to embed taskbar widgets.
  An update to either can break it.
- Windows does not reserve space for the widget. When the taskbar gets crowded the widget shrinks, but on a completely full taskbar it can still cover a button.

## Development

`build.cmd` builds the exe with the C# compiler that ships with Windows, so no SDK is needed. `build.cmd test` runs the tests. Quit the widget before rebuilding, because Windows locks a running exe.
Pushing a `v*` tag builds the exe, tries it on Windows 10-style and Windows 11 desktops and publishes a release.

This is an unofficial project, not affiliated with or endorsed by Anthropic.
