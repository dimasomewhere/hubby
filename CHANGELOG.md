# What's new

[Русский](CHANGELOG.ru.md)

## 0.1.9.3
### New
- "Show Discord" in the settings, under Discord and Panel: takes Discord off the column. Its volume and Solo stay as they were
- "Animations" in the settings, under Player: stops the moving gradient and the bars of the playing song

### Changed
- Hidden apps open on a screen of their own: Settings → Panel → "Hidden apps". The row shows how many there are
- The icons of muted apps are no longer crossed out, they just fade

## 0.1.9.2
### New
- Usage limits of Claude and Codex in a card of the column: how much is used and when it resets. The button appears if Claude Code or Codex is installed. Codex was tested with real data, Claude only on sample answers, so tell us if something is wrong
- Hubby tells you when a Claude or Codex limit has reset. You can turn this off under Notifications or AI limits
- The column can stay open all the time: Settings → Panel → "Always visible"
- "About" in the settings: the version, links, documents and details for a problem report
- Without a new version, "Updates" shows what the installed version brought
- Hubby now sees that INCY is on in its Server mode

### Changed
- The settings have a list of sections on the side, and each one opens with one click
- The Glass theme now blurs what is behind the panel, like on macOS. It needs Windows 11 with "Transparency effects" turned on; otherwise the theme looks as before

## 0.1.9.1
### New
- Before you update, Hubby shows what is new in every version you do not have yet
- You can check for a new version at any time: Settings → Check. It works even if "Check for updates" is off
- An update can be put off with "Later", and its download can be cancelled
- A click on the drop about a new version opens the list of changes

### Changed
- The settings are in a new order: updates, the player, Discord, appearance, then the rest
- "Hide player" is now called "Show player", and "Voices in Discord" is now "People in Discord". Your choice is kept
- Buttons with words look the same everywhere, and the switches of the dark theme are calmer and easier to read
- The names of the blocks in the settings are easier to see

### Fixed
- The settings no longer jump when a new version is found
- The handle no longer gets too thin for a moment when the drop folds

## 0.1.9
### New
- You can seek in the player: drag the line under the title or turn the mouse wheel over it. It appears if the app allows seeking
- Each person in a Discord voice channel has a mute button. It mutes them only for you
- A wave of light runs along the folded handle every 7 seconds. You can turn it off or pick its colour in Settings → Theme
- Battery level is shown for many more mice, keyboards, headphones and gamepads. We could not test these models on real devices, so tell us if something is wrong
- Battery level of the Logitech G435 through its receiver, not tested on a real headset. The newer receiver is read without firmware mode
- With the older G435 receiver Hubby has to switch it to firmware mode for about a second, and the sound stops for that time. It does this only when the headset has been silent for a while, at most once every 15 minutes. There is a small risk of a failure, and there is no separate switch for it
- If the app that is playing is hidden, its player has a menu with "Show in panel again"

### Changed
- New look: greyer dark theme, thinner sliders, new switches and arrows
- Shortcuts are drawn as keys. If another program already uses a shortcut, Hubby says so
- The open panel updates by itself when apps, players and devices change
- A paused app keeps its player, even next to another one that is playing
- Lists open downward, and hidden apps are shown right on the page of the buttons
- Hubby looks for a new version every four hours, when you open the settings and after sleep. It used to check once a day
- The program file is now called `Hubby.exe` instead of `EdgeMixer.exe`. Your settings, startup with Windows and shortcuts are kept

### Fixed
- If an update fails, the previous version is put back
- Razer mice and keyboards: the battery level no longer disappears at once when the mouse sleeps or misses a request, and more models are read. Not tested on real devices
- A device that was not ready right after you plugged it in now shows its battery level by itself, without restarting Hubby
- If you pair another device with a Logitech receiver, Hubby shows its name and battery level within about ten minutes
- A single wrong 0 % reading no longer causes a low battery notification

To go back to 0.1.8 or older, uninstall Hubby first. Your settings stay.

## 0.1.8
- The microphone button mutes all microphones at once, and the slider changes the volume of the ones in use
- You can pick a microphone in the microphone card
- Battery level is shown for many more mice, keyboards, headphones and gamepads
- When you uninstall Hubby, it asks you to close the program first
- The Hubby code is open under GPL-3.0

## 0.1.7.1
- The program, the installer and the release show the same version number
- Updates now come from the new Hubby page

## 0.1.7
- The player can be hidden
- The panel can open when you touch the edge of the screen. Off by default
- The installer finds an old version and updates it by itself

## 0.1.6.6
- Hubby tells you about new versions and updates from its settings
- A hint about Discord voices in the settings
- "Quiet start" is removed
