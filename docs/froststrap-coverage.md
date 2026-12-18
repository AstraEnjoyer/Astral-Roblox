# Astral feature guide

Astral is an independent Avalonia implementation. This guide compares its Windows features with the [Froststrap v2.0.11 release](https://github.com/Froststrap/Froststrap/releases/tag/v2.0.11), the [feature list](https://github.com/Froststrap/Froststrap/tree/v2.0.11#key-improvements-over-fishstrap), the [settings pages](https://github.com/Froststrap/Froststrap/tree/v2.0.11/Froststrap/UI/Elements/Settings/Pages) and [settings view models](https://github.com/Froststrap/Froststrap/tree/851cb8d158f3293ecf63c964b9712e40428d7bd1/Froststrap/UI/ViewModels/Settings). The implementations differ in scope. Astral uses Roblox’s own installation, authentication and game access controls.

## Getting started

- **Customize** has the cursor and Shift Lock designer, a Shift Lock preference for supported games and individual media pickers. A set creates the pointer, distant pointer, text caret and lock cursor together. Choose two hex colours or use a solid colour. Selecting a custom file adds it as an enabled pack.
- **Quick Play** accepts a game name, place ID or public Roblox game URL. Pin a result or save a Windows Internet Shortcut. **Last game** reopens a game. **Rejoin last server** requests the most recent instance if a valid ID is available. Roblox decides whether the server is still available to you.
- **Advanced** opens a second menu over the regular one. The back arrow or Esc returns to your previous page. Ctrl+K searches both menus, individual settings, flag names, shortcuts and games.
- **Home** shows an up arrow on the right after scrolling down. The return animation stops on manual input. Reduce motion jumps directly to the top.

![Cursor studio](customize.png)

## Coverage

| Area | Available in Astral | Limits and differences |
| --- | --- | --- |
| Bootstrapper | Official signed Player installer, install and process detection, launch confirmation, minimize, startup version check, profile and mod switches, manual apply and restore, Windows tray shortcuts, local preferences backup and restore | No driver or virtual display installation, input emulation, crash handler termination, background installer, automatic cache deletion or modification of Roblox background app behaviour |
| Deployment | Choose an installed Player or Studio build, launch Studio, compare Player with the latest public release, browse channel suggestions, look up a published channel version, open folders and logs, rerun official setup | The channel browser is informational. No forcing a channel, arbitrary version download, patching the updater, static install directories, blocked updates, or Astral self-updater |
| Mods | Multiple packs, ZIP and directory imports, names, enable switches, priority, Player / Studio / both targets, export, checksum-checked community catalog downloads, per-build recovery | Only compatible replacements for existing media files. Some catalog entries use extra formats or generators. No script mods, executable mods or bundled third-party asset presets. Pack removal retains the ZIP in the library |
| Customize | Original cursor styles, gradients and solid colours, switchable cursor packs, individual PNG files, Shift Lock, OGG death sound, Builder Sans Regular and emoji TTF replacements, tint for matching emote wheel PNGs | Each target must exist in the installed client. No stock avatar background, historical assets or system-wide font substitution. Some newer clients deliver assets remotely |
| Settings → Appearance | Six adaptive colour families, system mode, highlights, artwork, wallpaper, gradient, adjustable shade and acrylic strength, installed interface fonts, launcher title, title by page, cycling colours on startup, Mica / Acrylic / Blur requests | Backdrops depend on the Windows version and desktop effects. No arbitrary dialog markup, icon packs, separate splash editor, Player window manipulation or translation catalog |
| FastFlags | All 18 entries from the pinned Froststrap list, profile-specific overrides, graphics presets, filter, JSON import, optional filtered import, export, clear manual overrides | The client controls which values it honours. No unlisted flags, unrestricted editor, or changes to unrelated flags another tool has already written |
| Global settings | 26 controls covering 24 XML properties. FPS cap, quality level, fullscreen, max quality, vignette and its custom option, Player / Studio / party / voice volumes, Shift Lock, mouse sensitivity, independent first- and third-person X and Y sensitivity, inverted camera, haptics, transparency, reduced motion, text size, player list, performance stats, translation, translation introduction, VR | Requires an existing supported Player XML file. The editor manages recognised fields only. No unrestricted XML editing |
| Integrations | Session and total playtime while Astral monitors Player, local recent games, personalization switch, direct Roblox links, manual rejoin, tray shortcuts, optional Discord Rich Presence with page, last game and Studio options | Discord requires the Windows desktop app and your own application ID. No script inspection, script thumbnails, account badges, Discord join invites, automatic idle rejoin, screenshot or recording blocking, or custom executable hooks |
| Quick Play and shortcuts | Pin games, Windows game URL shortcuts, local and public search, public server pages sorted by reported ping, join by instance ID, manual rejoin, public places lookup, per-game web launch or global direct play preference | Server ping is reported by the API. No reliable region field was verified. No IP geolocation, region matchmaking, private server enumeration, desktop shell registration or managed shortcut icons. Public places lookup requests the first 100 entries and may require access |
| Accounts and friends | Open Roblox’s account and connections pages. Sign in and switch accounts on Roblox | No cookie access, stored credentials, in-app account manager or private social data |
| Migration and other platforms | Import allowlisted ClientAppSettings JSON, supported global XML, compatible content packs and Astral backups. Linux supports website mode and local editing | No full Fishstrap/Corestrap installation conversion, Sober management or native Linux Player installation |

![Global settings](advanced.png)

## Applying and restoring changes

1. Launch the official Windows desktop Player once to create its settings. Close Player and Studio.
2. Pick a profile. In Advanced → FastFlags or Global settings, check the box next to a value to manage it. Leaving a box unchecked delegates the value to Graphics or Roblox. FPS lives in the global XML file. The editor accepts 1–1000 or −1 for the client default. The actual frame rate depends on the client, game and hardware.
3. Use **Apply now** or **Launch Roblox**. Web, shortcut and direct game links use the registered Roblox app and do not run Astral’s apply step. Launch Studio through Deployment to apply enabled Studio packs.
4. Before removing Astral, close both apps and use **Restore settings** for each affected Player build and **Restore Studio assets** for each affected Studio build. Uncheck overrides and disable packs to avoid reapplying them on later launches. A restore leaves externally changed fields and assets in place.

Individual replacements use temporary files and recovery records. A failure halfway through applying multiple files can leave some changes in place. Keep the recovery directories and restore before retrying. Roblox updates can replace a complete version folder.

### Import and storage

- Strict JSON import rejects unknown or invalid flags. **Clean and import JSON** discards unsupported entries, reports the count and leaves the source untouched. Import replaces the manual overrides in the selected profile. Export includes the profile’s effective Graphics values. Adjusting a basic Graphics control takes ownership of its corresponding advanced values.
- Global JSON import and export use field names with scalar values. Import can also read a Roblox XML file. Only the selected global fields are merged into the client’s own file. A missing field stops application so a different client build is never silently given an invented schema.
- Imported ZIPs should start with `content/textures`, `content/sounds` or `content/fonts`. A single simple wrapper folder is accepted. The supported types are PNG, DDS, OGG and TTF respectively. Limits are 16 MiB per asset, 64 MiB uncompressed per pack and 128 MiB of active assets per target. The last enabled pack wins when multiple packs replace the same file. File signatures and path validation cannot establish that a media file is trustworthy.
- Astral keeps `preferences.json`, `wallpaper.png`, `packs`, `overrides` and `asset-backups` in `%LOCALAPPDATA%\Astral`. Keep recovery data on the same device. A preferences export excludes play history, activity, time totals, media packs and image data. It includes pinned places. Loading a backup first writes `before-restore.json`.
- Discord sharing is off by default and ends on disconnect or exit. Astral sends only the enabled status details to the local Discord desktop app. Never use a Discord token as an application ID.

### Data sources and verification

The allowlist matches the 18 names in [Froststrap’s pinned configuration](https://github.com/Froststrap/config/blob/8257f68ed23cf83862bce6a7586f87d2d1090577/Data.json). Astral checks that list in code, so a downloaded file cannot add flag names. The same configuration provides community download URLs and SHA-256 digests. Channel suggestions use [Channels.json](https://github.com/Froststrap/config/blob/8257f68ed23cf83862bce6a7586f87d2d1090577/Channels.json). These requests run on demand. The list can lag behind [Roblox’s allowlist](https://devforum.roblox.com/t/allowlist-for-local-client-configuration-via-fast-flags/3966569).

The Linux build check compared every flag name with the pinned data and round-tripped all 26 controls against the [reference XML template](https://github.com/Froststrap/Froststrap/blob/v2.0.11/Froststrap/Resources/GlobalBasicSettings_Template.xml). The two public GitHub endpoints returned 30 catalog listings and 136 channel suggestions. Those checks validate the file formats and catalog access. Live Windows Player, Studio, the tray, backdrops, Discord, community pack compatibility, deployment lookups, server and place joins still require Windows or live service testing. The test environment blocked Roblox’s forum and public server API requests.
