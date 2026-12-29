<p align="center">
  <img src="docs/images/animated/hero.webp" alt="Hubby" width="100%">
</p>

<div align="center">
  
[![Download](https://img.shields.io/github/v/release/dimasomewhere/hubby?label=Download&color=2ea44f&style=flat)](https://github.com/dimasomewhere/hubby/releases/latest)&nbsp;
![Windows only](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?style=flat)&nbsp;
[![License](https://img.shields.io/github/license/dimasomewhere/hubby?style=flat&label=)](https://github.com/dimasomewhere/hubby/blob/main/LICENSE)&nbsp;
[![Sponsor](https://img.shields.io/badge/Sponsor-%E2%9D%A4-DB61A2?style=flat)](https://github.com/sponsors/dimasomewhere)

</div>

<p align="center"><b>A compact hub for your apps and devices</b></p>

<p align="center">
  <a href="CHANGELOG.md">What's new</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/dimasomewhere/hubby/issues">Report a problem</a>
  &nbsp;·&nbsp;
  <a href="README.ru.md">Русский</a>
</p>

Hubby lives at the edge of your screen. At rest you only see a thin handle. Point at it and it opens into a column with the volume of every app, a player, Discord voices, VPN and your devices.

## What it does

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/animated/rings.webp" alt="A volume for every app" width="100%">
      <h3>A volume for every app</h3>
      <p>The mouse wheel changes it by 1%, or by 5% with Shift. A left click toggles mute. A middle click turns on Solo: only one app stays audible</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/animated/mixer-en.webp" alt="Mixer" width="100%">
      <h3>Mixer</h3>
      <p>All apps and the microphone in one window. Each app can have its own output device</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/animated/discord-en.webp" alt="Voices in Discord" width="100%">
      <h3>Voices in Discord</h3>
      <p>A separate volume and a mute button for everyone in your voice channel. To get started, authorize the app in the Discord window that opens automatically. For now this works only for invited testers</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/animated/vpn-en.webp" alt="VPN" width="100%">
      <h3>VPN</h3>
      <p>Turn INCY and Happ on and off from the column and pick an INCY server by its latency. The button appears if one of them is installed</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/animated/player.webp" alt="Player" width="100%">
      <h3>Player</h3>
      <p>Title, cover, pause and skip for whatever is playing. Drag the line to seek. The background follows the colours of the cover</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/animated/devices-en.webp" alt="Devices" width="100%">
      <h3>Devices</h3>
      <p>Battery level of mice, keyboards, headphones and gamepads. Hubby knows over 500 models, though not every one is supported</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/animated/limits-en.webp" alt="AI limits" width="100%">
      <h3>AI limits</h3>
      <p>See how much of your Claude and Codex limits is used and when they reset. Point at the button in the column to open the card. You need Claude Code or Codex installed and signed in</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/animated/keys-en.webp" alt="Shortcuts" width="100%">
      <h3>Shortcuts</h3>
      <p>Open the panel, mute the microphone or change the volume of the active window without the mouse. You can change every shortcut</p>
    </td>
  </tr>
</table>

Hubby also has:

- notices when a device connects, disconnects or runs low
- glass, dark and light themes; on Windows 11 the glass blurs what is behind the panel
- a wave of light on the handle, in one of eight colours or the gradient of the player
- left or right edge of the screen, multiple monitors
- ten languages: Russian, English, German, Spanish, French, Italian, Portuguese, Arabic, Chinese and Japanese

## On your screen

<p align="center">
  <img src="docs/images/animated/screen-mixer-en.webp" alt="The mixer with all apps" width="31%">
  &nbsp;
  <img src="docs/images/animated/screen-player-en.webp" alt="The player in the Hubby column" width="31%">
  &nbsp;
  <img src="docs/images/animated/screen-discord-en.webp" alt="Volumes of people in a Discord voice channel" width="31%">
</p>

## Installation

1. Open the [latest release](https://github.com/dimasomewhere/hubby/releases/latest) and download `Hubby-…-x64-setup.exe`.
2. Run it. It does not need administrator rights.

The installer is not signed yet, so Windows may show a warning. Download Hubby only from this page.

**Requires** 64-bit Windows 10 version 2004 or later.

## Your data

Hubby collects nothing: no accounts, ads or statistics. Your settings stay on your computer. The [privacy policy](PRIVACY.md) has the details.

## Updates

Since version 0.1.6.6 Hubby tells you about new versions itself. Open the Updates section of its settings, read what has changed and click Update: your settings are kept. Check looks for a new version right away. You can turn the automatic check off there too.

On an older version, download the new installer and run it. It finds the old version and updates it, your settings are kept.

<p align="center">
  <img src="docs/images/animated/settings-en.webp" alt="Updating Hubby in its settings" width="70%">
</p>

## Keyboard shortcuts

| Keys | Action |
|---|---|
| `Win` `Alt` `V` | Open the panel |
| `Win` `Alt` `N` | Turn the microphone on or off |
| `Win` `Alt` `PageUp` / `PageDown` | Active window louder or quieter |
| `Win` `Alt` `End` | Mute or unmute the active window |
| `Win` `Alt` `O` | Next output device |

You can change every shortcut in the settings.

## Questions and bugs

Open an [issue](https://github.com/dimasomewhere/hubby/issues): what happened, your Hubby version and your Windows version.

## Source code

Hubby is open source under [GPL-3.0](LICENSE). You can study, change and share the code. If you distribute a modified copy, its code must be open under GPL-3.0 too.
Third-party parts and their licences are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
The Hubby name and logo are not covered by the licence: give your copy another name.

[Terms of use](TERMS.md) · [Privacy policy](PRIVACY.md)
