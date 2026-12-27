# KnobTarget

**Make your keyboard's volume knob control one app instead of your whole PC.**

Turn down Spotify without touching your game. Mute YouTube without leaving fullscreen. Pick the app in a small window, and the volume knob, volume wheel and mute key of your keyboard control only that app.

[**Download for Windows**](../../releases/latest) · free · open source · no installation · [Deutsch](README.de.md)

<img src="docs/screenshot.png" width="310" alt="KnobTarget window with a list of apps, their volume and the app that the keyboard volume knob controls">

## Features

- **Per-app volume from your keyboard knob:** the knob and the mute key act on the selected app only.
- **Switch apps without Alt+Tab:** hold <kbd>Ctrl</kbd> and turn the knob. Alt or Shift work too.
- **Never steals focus:** clicking the window leaves your game or video active.
- **Clear overview:** the volume of every app at a glance, with a green dot for apps that are playing sound.
- **Tidy list:** move apps you do not need to the *Hidden* tab.
- **Small and private:** one small file, no account, no network access, no telemetry.
- English and German.

## Which keyboards work?

Any keyboard whose knob, wheel or keys send the standard Windows volume signals, whatever the brand. If your knob is set to zoom, scroll or lighting, switch it back to volume in the keyboard's own software.

| Keyboard | Status |
|---|---|
| Logitech G PRO X TKL Rapid | works |

Does it work with yours? [Tell us](../../issues/new/choose) and it will be added to the list.

## Getting started

1. Download `KnobTarget.exe` from the [latest release](../../releases/latest) and put it in a folder of your choice.
2. Start it. Windows may warn about an unknown publisher because the file is not code-signed. If you prefer, read the source and [build it yourself](#build-it-yourself).
3. Click an app in the list and turn the knob.

Requires Windows 10 or 11. The .NET Framework 4.8 it uses is normally already installed.

| Action | Result |
|---|---|
| Click an app | The knob and mute key now control this app |
| Turn the knob / press mute | Changes only the selected app |
| <kbd>Ctrl</kbd> + knob | Selects the next app |
| Drag a slider, click a speaker | Changes any other app directly |
| Click the eye | Moves an app to *Hidden* and back |

Step size, language, always on top and start with Windows are in the ☰ menu.

## FAQ

**The knob still changes the master volume.** Turn on ☰ → *Alternative knob detection*.

**YouTube and Netflix show up as one entry.** Windows treats all tabs of a browser as one app. Use two different browsers to control them separately.

**I cannot see the window over my game.** Games in exclusive fullscreen cover other windows. Use borderless mode or put the window on a second monitor.

**Is it safe with anti-cheat?** KnobTarget does not touch game processes. By default it uses ordinary Windows hotkeys. The alternative detection uses a keyboard hook that only reacts to the three volume keys, which some anti-cheat systems may view more critically. There is no guarantee for any particular game.

**How do I remove it?** Turn off *Start with Windows*, quit, then delete the file and the folder `%AppData%\KnobTarget`.

## Build it yourself

Run `build.cmd`. It uses the C# compiler included in Windows, so there is nothing to install. The result is `dist\KnobTarget.exe`.

## Contributing

Bug reports, keyboard reports and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). KnobTarget is an independent project and is not affiliated with Logitech, Spotify, Google, Netflix or any other company mentioned here.
