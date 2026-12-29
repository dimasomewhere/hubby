# Hubby privacy policy

[Русский](PRIVACY.ru.md)

Updated 30 December 2026

**In short: we do not collect your data.** Hubby has no accounts, ads or statistics, and we do not run a server of our own.

**What is stored on your computer.** Settings, including the lists of pinned and hidden apps and the IDs of microphones that Hubby muted, information about updates, a note about the last battery check of a Logitech G435, when a Claude or Codex limit last reset, and a log. They are in the `%APPDATA%\EdgeMixer` folder and are never sent anywhere on their own. The folder stays when you uninstall Hubby. To erase the data, close Hubby and delete the folder.

**What the log can contain.** Errors, as well as the names and volume of microphones, the names and IDs of devices and their replies about battery level. A microphone name or a file path may include a name you gave it yourself. Hubby deliberately does not write songs, names of people from Discord or VPN server addresses there. The log stays on your computer and starts over once it exceeds 256 KB. If you send it to us, look through it first.

**What Hubby sees while it runs.** Which apps are making sound, which song is playing and how far it is, which devices are connected and their battery level. It needs this to show everything on the screen. Hubby does not record sound or the microphone.

**When Hubby goes online:**

- **GitHub.** Checks for updates when it starts, every four hours, after sleep and when you open the settings. Without an answer it asks again sooner. If there is a new version, it also loads the list of changes. The list for the version you have is loaded when you open "Updates" in the settings. It downloads an update only after you click "Update". You can turn the check off in the settings: "Check for updates". After that Hubby asks only when you click "Check".
- **Discord.** Only if you turned on "People in Discord" and gave permission. Hubby sees the names of the people in your voice channel and the volume and mute you set for them, and passes your changes on to Discord. It does not listen to conversations, read messages or learn your password. The names and the access key are not written to disk.
- **VPN servers.** If you use INCY, Hubby reads its list of servers and connection settings on your computer and checks their response time. It does not show the addresses and keys of the servers or keep them. When you pick a server, Hubby changes that selection in the INCY settings.
- **Claude and Codex.** If Claude Code or Codex is installed, Hubby asks these programs on your computer for your usage limits: Claude Code with its own `/usage` command, Codex through its `codex app-server`. The program itself then goes online with your account. Hubby asks while its panel is open and also in the background, to tell you when a limit has reset. It does not read your passwords or sign-in data, and it does not write the numbers to disk. To stop this, turn off "AI limits" in the settings. If you turn off only the notices, Hubby no longer asks in the background.

GitHub, Discord and the VPN servers see your IP address when this happens, as with any connection. Their own rules describe what they do with the data.

## Changes and questions

If the policy changes, we will update this text and the date. Found a mistake or have a question? Write in [Issues](https://github.com/dimasomewhere/hubby/issues) or email [dimaxwide@gmail.com](mailto:dimaxwide@gmail.com).

[Terms of use](TERMS.md)
