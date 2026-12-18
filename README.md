# Astral

Astral is an independent desktop launcher for Roblox Player, built with C#, .NET 10, Avalonia and CommunityToolkit.Mvvm. It keeps named graphics profiles, game shortcuts and reversible customizations on your computer.

![Astral running on Linux in website mode](docs/home.png)

## Use Astral

On Windows x64, extract the full release folder and open **Astral.exe**. A self-contained build includes the .NET runtime. The development build is unsigned.

1. If Player is missing, choose **Install Roblox**. Astral downloads the official installer over HTTPS, checks its Windows signature and Roblox Corporation publisher, then starts setup. If setup fails, **Settings → Get Roblox** opens Roblox’s download page.
2. Pick Balanced, Performance or Quality. **Profiles → New profile** copies the currently selected settings. The profile picker beside **Launch Roblox** saves the selected profile immediately. Reopen the picker to see the checkmark, or choose **Manage profiles** to edit it. Changes in **Graphics** save to the selected profile immediately.
3. Close any running Player and choose **Launch Roblox**. Astral applies your profile before starting the desktop app. Sign in through Roblox. Astral never needs account credentials or cookies.
4. **Settings → Check for updates** compares the installed folder with the public Windows release. Different channels may report a different build. **Run installer** invokes the official setup flow.

Astral looks for the newest Player executable under `%LOCALAPPDATA%\Roblox\Versions\version-*`. Microsoft Store installs and custom installation paths are outside this detection scope. On other operating systems, you can edit profiles and open Roblox in a browser. Website mode does not apply graphics overrides or run the native client.

## Customize, Quick Play and Advanced

**Customize** brings together a cursor and Shift Lock designer, custom sound and font files, and the Shift Lock preference. **Quick Play** finds games by name, place ID or URL. Pin your favourites, save a Windows shortcut, browse available servers or reopen a game.

**Advanced** slides a second menu over the main sidebar. Open Bootstrapper, Deployment, Mods, Appearance, FastFlags, Global settings or Integrations. Use the back arrow or Esc to return. To change the FPS limit, open **Advanced → Global settings**, check **FPS limit**, set the value, then choose **Apply now** with Roblox closed.

See the [feature guide and Froststrap comparison](docs/froststrap-coverage.md) for supported formats, recovery, privacy, and which features require Windows or unavailable APIs.

![Astral’s Quick Play page](docs/quick-play.png)

## Home and search

- **Discover** starts with 16 bundled games, eight at a time. Scroll down for more. Use the floating up arrow to animate back to the top. Scroll again to interrupt the animation. Astral rotates through public Roblox searches and follows page tokens, skipping duplicate games. It keeps up to 96 cards on screen and in scrollback. The feed pauses if the network fails or no new games are available. Use **Show more games** to retry.
- **For you** ranks results locally using genres from the last 16 game links you opened and recognized recent games. Half of each full batch is reserved for exploring other results. **Activity → Clear history** resets saved genre choices. Local Player logs are separate. Select a game to visit its official Roblox page. Use **Launch Roblox** separately to apply graphics settings.
- The app requests current game names, player counts and thumbnails from Roblox’s public games and thumbnail APIs. Requests use public search topics, an ephemeral session ID, page tokens and game universe IDs. Astral does not send its saved genre history or Player logs. The app verifies root place IDs before attaching metadata. When offline, it keeps bundled names, genres and original illustrations. Use the refresh icon to retry.
- **Recently played** links to Roblox’s signed-in home. On Windows, **Continue on this device** can also show up to eight places from join records in the latest 12 Player logs. Astral reads the last 512 KiB per log under `%LOCALAPPDATA%\Roblox\logs`. It keeps the place IDs in memory and never sends logs to the discovery API. Games outside the catalog appear by place ID. Logs may be incomplete and may cover multiple Roblox accounts on the same Windows user profile.
- **Friends** opens Roblox’s own connections page. Sign in on Roblox to see private activity. Astral has no authenticated access to your social graph.
- Press **Ctrl+K** or the search icon to find pages, profiles, settings, commands or games, including games not yet scrolled into view. Use **↑** and **↓** to select, **Enter** to open and **Esc** to dismiss.
- The title bar checks the standard Windows installation and running Player processes about every three seconds. Click its status to refresh immediately. Drag a blank area to move the window or double-click to maximize and restore.

## Appearance

Open **Settings → Appearance** and choose **Classic**, **Ocean**, **Forest**, **Dune**, **Iris** or **Bloom**. Each colour theme has Light and Dark variants. Choose **System** to follow your operating system. The title bar sun and moon switch modes without changing your colour theme or highlight. You can also press **Ctrl+K** and enter a theme name to apply it.

The three previews use your chosen colours and cycle through the sidebar pages together. Use the arrows to step through them manually. Astral saves changes immediately. Existing installations start with Classic and keep their saved mode and highlight.

**Advanced → Appearance** also supports an installed font, a custom title, a local image, a gradient and Windows backdrops. **Background artwork** uses dark colours for readability. Turning it off restores your previous mode. Selecting a colour theme or mode also turns off artwork.

When you navigate, the sidebar highlight moves to the new page. Lower pages enter from below and higher pages enter from above. **Reduce motion** makes navigation immediate and disables automatic preview rotation, slide, blur, search, hover and wheel animations.

[Watch page transitions and theme changes](docs/theme-tour.mp4)

![Astral's Appearance settings with the Ocean colour theme](docs/themes.png)

## Graphics and recovery

Astral writes a small set of graphics options to the selected version’s `ClientSettings\ClientAppSettings.json`. Roblox controls which options it accepts. Results vary by client version, game and hardware. Choosing Automatic leaves the corresponding settings to Roblox and any existing overrides.

Applied changes persist across launches, including launches outside Astral. To undo them, close Player and choose **Settings → Restore Roblox settings** before removing Astral. To keep them off, use Balanced and reset that profile to defaults. Restore applies to the detected version. For modded installations, restore each build and turn off any active packs and global overrides. It preserves unrelated JSON fields and skips overrides another tool changed after Astral wrote them. A malformed settings file stops the write.

Astral stores preferences, the last 50 activity entries and per-version recovery records under the current user’s local application data directory in `Astral`. On Windows this is `%LOCALAPPDATA%\Astral`. Keep the `overrides` and `asset-backups` directories until you have restored your settings. **Activity → Clear history** clears the local activity list.

## Develop

Install the .NET 10 SDK. Run these commands from the repository root.

```sh
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build
dotnet run --project src/Astral.Desktop
```

The UI tests use Avalonia Headless with Skia. To capture screenshots, set `ASTRAL_CAPTURE_DIR` to an existing directory before running tests. Tests use temporary files and a simulated Player service. They do not install Roblox or open a browser.

Publish a self-contained Windows x64 build with the following command.

```sh
dotnet publish src/Astral.Desktop -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

### UI performance

Home applies the first wheel movement immediately, then uses Avalonia frame callbacks and elapsed time for smooth scrolling. Windows uses Avalonia’s default hardware acceleration and composition options, with software rendering available as a fallback. The actual frame rate depends on the display and graphics driver. Theme previews reuse temporary images during a slide and return to vector rendering at rest.

### Project structure

- **Astral.Core** contains profile data, atomic JSON writes, version discovery, installer validation, process launch and per-version recovery, public game metadata and local join detection.
- **Astral.Desktop** contains the Avalonia application, themed views and MVVM commands. The application supplies a platform service through `IBootstrapper`. Window-specific behavior such as animations, sizing and title bar actions stays in the view.
- **Astral.Tests** exercises discovery, storage, recovery, launch decisions, error handling and rendered UI interactions.

### Adding a page

Register each internal sidebar page in `Section` and wire its view into `MainWindow`. The sidebar, search, page transitions and theme preview rotation use the same order defined by `NavigationItem.Pages`. Give the new entry an icon in `NavigationItem` and a text-free layout in `ThemePreview.DrawPage`. The preview uses a generic layout until the custom one is ready. External Roblox links open in a browser and stay outside the rotation.

### Windows verification checklist

Use a standard Windows account with the desktop Player. Confirm setup passes signature verification, refresh detects the installation, and Launch opens Player with the selected profile. Check the Windows tray, title, backdrops, custom artwork, Studio detection and Discord status if available. Test reversible global settings and media packs against a backup. Check that another launch while Player is open leaves the client settings untouched. After closing Player, restore the settings and compare with the original JSON. Also check the native window controls, scaling and minimize-on-launch behavior. Switch between a preset and a custom profile from Home, reopen the picker, then restart Astral and check the saved selection. On a high-refresh display, try rapid scroll reversals and sidebar navigation with artwork enabled and disabled.

## License

Apache 2.0. Astral is independent of Roblox Corporation. Roblox and its marks belong to their respective owners. The twilight landscape and offline thumbnail illustrations were generated for Astral. Offline illustrations are artistic representations. Live thumbnails come from Roblox.
