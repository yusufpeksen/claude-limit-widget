# Claude Limit Widget

[Türkçe](README.tr.md)

Shows your Claude 5-hour and weekly limits inside the Windows 11 taskbar, next to the clock, on every monitor.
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

You need Windows 11 and [Claude Code](https://claude.com/claude-code), signed in with a Claude subscription.
There is no SDK to install: the build uses the C# compiler that ships with Windows.

1. Download or clone this repository into a folder you will keep.
2. Run `build.cmd`.
3. Run `ClaudeLimitWidget.exe`.

To remove it, turn off "Start with Windows" in Settings, choose Quit and delete the folder.
Settings and the last known limits are in `%LOCALAPPDATA%\ClaudeLimitWidget`.

## Privacy and limitations

- The widget reads the token from `%USERPROFILE%\.claude\.credentials.json` (or `CLAUDE_CONFIG_DIR`).
  It never writes to that file or stores the token, and it sends the token only to `api.anthropic.com`.
- It does not renew an expired token, because that could sign Claude Code out. The widget fades until you use Claude Code again.
- It relies on an undocumented Anthropic endpoint (`/api/oauth/usage`), and Windows 11 has no official way to embed taskbar widgets.
  An update to either can break it.
- Windows does not reserve space for the widget. With many open windows, taskbar buttons can end up underneath it.

## Development

`build.cmd test` runs the tests. Quit the widget before rebuilding, because Windows locks a running exe.

This is an unofficial project, not affiliated with or endorsed by Anthropic.
