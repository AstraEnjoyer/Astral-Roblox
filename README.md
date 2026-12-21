# Lumio

Lumio is an independent desktop launcher for Roblox Player, built with C#, .NET 10, Avalonia and CommunityToolkit.Mvvm. It keeps named graphics profiles, game shortcuts and reversible customizations on your computer.

![Lumio Home with a sample game cover](docs/home.png)

## Use Lumio

[**Download the latest Windows x64 release**](https://github.com/AstraEnjoyer/Astral-Roblox/releases/latest) while signed in to GitHub with access to this repository. Choose the Lumio ZIP ending in **win-x64.zip**. Right-click the ZIP, choose **Extract All**, and open **Lumio.exe**. The unsigned build includes the .NET runtime.

To update Lumio, use **About Lumio → Latest release**. Close the old app and extract the new version into a fresh folder. The first launch moves the previous data folder to `%LOCALAPPDATA%\Lumio` if no Lumio folder exists. If the move fails, Lumio keeps using the previous folder. Profiles, custom titles, playtime and recovery files carry over. The update check in Settings is for Roblox Player.

1. If Player is missing, choose **Install Roblox**. Lumio downloads the official installer over HTTPS, checks its Windows signature and Roblox Corporation publisher, then starts setup. If setup fails, **Settings → Get Roblox** opens Roblox’s download page.
2. Pick Balanced, Performance or Quality. **Profiles → New profile** copies the currently selected settings. The profile picker beside **Play** or **Launch Roblox** saves the selected profile immediately. Reopen the picker to see the checkmark, or choose **Manage profiles** to edit it. Changes in **Graphics** save to the selected profile immediately.
3. Close any running Player and choose **Launch Roblox**. On a featured game, open the profile picker to find this action. Lumio applies your profile before starting the desktop app. Sign in through Roblox. Lumio never needs account credentials or cookies.
4. **Settings → Check for updates** compares the installed folder with the public Windows release. Different channels may report a different build. **Run installer** invokes the official setup flow.

Lumio looks for the newest Player executable under `%LOCALAPPDATA%\Roblox\Versions\version-*`. Microsoft Store installs and custom installation paths are outside this detection scope. On other operating systems, you can edit profiles and open Roblox in a browser. Website mode does not apply graphics overrides or run the native client.

## Customize, Quick Play and Advanced

**Customize** brings together a cursor and Shift Lock designer, custom sound and font files, and the Shift Lock preference. **Quick Play** finds games by name, place ID or URL. Pin your favourites, save a Windows shortcut, browse available servers or reopen a game.

**Advanced** slides a second menu over the main sidebar. The Roblox website and Server status links sit below Activity. Open Bootstrapper, Deployment, Mods, FastFlags, Global settings, Integrations or Activity. Use the back arrow or Esc to return. To change the FPS limit, open **Advanced → Global settings**, check **FPS limit**, drag the slider or use the arrow keys to set a value, then choose **Apply now** with Roblox closed.

**Statistics** is on the main sidebar. Turn on **Track playtime** to count time while Roblox Player and Lumio are both open. Current session updates every second while Statistics is visible. Hover a calendar square or bar for exact times. Click a day or use the arrows to review earlier weeks. Daily totals use local dates and remain on this device. Earlier versions recorded only a lifetime total, so those hours stay in Total recorded. Reset playtime clears both the total and daily records after confirmation.

**Advanced → Mods** loads community previews from the Froststrap CDN as they come into view. You can still browse and download packs when previews are unavailable.

See the [feature guide and Froststrap comparison](docs/froststrap-coverage.md) for supported formats, recovery, privacy, and which features require Windows or unavailable APIs.

![Lumio’s Quick Play page](docs/quick-play.png)

## Home and search

Home fills the window with a game cover when artwork is available. The slideshow alternates between **Recently played** and the discovery feed, skipping repeated games. Use the left and right arrows, swipe horizontally on a trackpad or use Shift + mouse wheel to change games. The arrows fade after launch and return when you move the pointer nearby. The bottom-right dots show your position. Click the progress pill to pause or resume the eight-second rotation. **Play** joins through the installed Windows Player with your selected profile. The info button opens the game page and servers.

Scroll down or select **Browse games** to reveal both grids. Cards ease in from left to right as each row enters view. The slideshow fades into your chosen background. Hover a card to preview its cover. Scroll up or use the up arrow to fade back into the slideshow. With **Reduce motion** enabled, use the arrows to change slides manually. Without game artwork, Home opens with the standalone launcher controls and game lists.

- **Search games** on Home or press **Ctrl+F**. Local matches appear immediately. Enter two or more characters to search Roblox by name, or paste a place ID or public game link. **More results** fetches another page when available. **Esc** or the clear button restores the current feed.
- In **Ctrl+K**, choose **Games** to search Roblox, or use **Ctrl+G** from any page. The shortcut always focuses game search. Select **Games** again to return to Lumio search. Under **Settings → Appearance → Spotlight game search**, choose Ctrl+G, Ctrl+Shift+G, Alt+G or Ctrl+J. Ordinary Spotlight queries stay local. Home and Spotlight have independent queries. Live game searches send the search text to Roblox after a short typing pause.
- **Discover** starts with a live page of up to 12 games. Lumio preloads more results near the bottom and decodes thumbnails roughly one screen ahead. Opening a game or another tab keeps visible Home covers and your scroll position. Use the floating up arrow to animate back to the top. Scroll again to interrupt the animation. Lumio rotates through public Roblox searches and follows page tokens, skipping duplicate games. It keeps up to 96 cards on screen and in scrollback. The feed pauses if the network fails or no new games are available. Use **Show more games** to retry.
- **For you** ranks games on your device, prioritizing genres and subgenres from recent games. More recent games count more. Shared title and description words, creators and genres from the last 16 game links you opened also influence recommendations. When available, up to nine of twelve slots favour matching topics. The remaining slots explore other games. Games from recently played universes are ranked lower to leave room for new discoveries. **Advanced → Activity → Clear history** resets saved genre choices. Local Player logs are separate. Select a game to open its experience page.
- Home skips a [small list of root place IDs](src/Lumio.Core/GameFilter.cs), brainrot keywords and short imperative titles like “Grow a Garden”. This heuristic can miss games or hide unrelated ones. It leaves your recent games and pinned shortcuts intact. Search responses must reach the device for classification. Home discards flagged candidates before adding them to the feed or fetching their details and images.
- When a search matches those rules, choose **Blur slop** (default), **Filter slop** or **Show slop**. The choice carries across Home search, Spotlight’s Games mode and Quick Play, and survives restarts. Opening a blurred result shows its full details. The preference only affects search.
- While Home is visible, Lumio refreshes recent games and up to 16 visible feed cards about every six seconds. Background refreshes update details in place and reuse unchanged images. They pause during search, on other pages and while minimized, and slow down after network failures.
- The app requests current game names, player counts and thumbnails from Roblox’s public games and thumbnail APIs. Requests use public search topics, an ephemeral session ID, page tokens and game universe IDs. Lumio does not send its saved genre history or Player logs. The app verifies root place IDs for catalog entries. If the first search fails, Home shows **You are offline** and retries while visible. Use the refresh icon to retry immediately. Local name matches remain available in search.
- On Windows, **Recently played** uses the latest 12 Player logs. If more than two rows are available, hover the stack for a peek or click **View all** to search recent games locally. **Ctrl+F** focuses the search field and **Esc** clears it or returns to Home. Lumio checks up to 16 distinct place IDs, newest first. After Roblox resolves their universe IDs, multiple places in the same game share one entry. Replaying the game moves it to the front and retains the latest place as the join destination. Both grids keep decoded thumbnails for 60 seconds after they leave the loading area. Returning within that minute resets the timer. Removing a game from the feed or clearing its history can release it sooner. The slideshow keeps its current cover and preloads neighbouring covers near the top of Home. Returning to a card can download its image again. Lumio reads the last 512 KiB per log under `%LOCALAPPDATA%\Roblox\logs`. Lumio sends place IDs to Roblox to resolve the experience, name and thumbnail. The log files stay on your PC. Unavailable places retain their ID. Disable this lookup in **Advanced → Integrations**. Logs may be incomplete and may cover multiple Roblox accounts on the same Windows user profile.
- Use **Ctrl+K** to find **Recently played** or **Friends on Roblox**. The latter opens Roblox’s own connections page. Sign in on Roblox to see private activity. Lumio has no authenticated access to your social graph.
- Press **Ctrl+K** or the search icon to find pages, profiles, settings, commands or games, including games not yet scrolled into view. Use **↑** and **↓** to select, **Enter** to open and **Esc** to dismiss.
- The title bar checks the standard Windows installation and running Player processes about every three seconds. Click its status to refresh immediately. The GitHub icon opens the Lumio repository. Drag a blank area to move the window or double-click to maximize and restore.

![Searching for games in Spotlight](docs/search.png)

## Experience pages

Open a card from Home, recent games or Spotlight, or select the name in Quick Play. The details panel shows the creator, description, playing count, visits, favourites, server size and dates when available. Use the gallery arrows to slide through up to five available images. The current cover also fills the window as a softly blurred backdrop until you leave the game page. **Pin** saves a Quick Play shortcut. **Back** or **Esc** restores your previous position.

**Servers** opens two rows of cards in game details and Quick Play. **Show All** enables smooth scrolling (instant with Reduce motion) and loads up to 50 servers at a time. Scroll near the end for another batch. **Show less** returns to the preview. Choose **Most players**, **Least players** or **Best ping**. Ping compares the values Roblox reports across loaded servers. Your own latency can differ. Clear **Exclude full servers** to see full servers with joining disabled.

Lumio requests up to five portraits per server using public player tokens or IDs provided by Roblox. Tokens stay in memory. When player data is unavailable, cards show open spots and capacity.

**Play** and public server **Join** on this page use the detected RobloxPlayerBeta.exe directly, even when Windows has no app assigned to roblox: links. Lumio applies enabled settings first when Player is closed. It keeps the original place ID for subplaces. Roblox controls authentication, access, updates, server availability and joining. The separate Quick Play shortcut buttons follow the direct link preference in Integrations.

## Statistics

Open **Statistics** to review your current session, daily playtime and activity calendar.

![Lumio Statistics with sample playtime data](docs/statistics.png)

## Appearance

Open **Settings** to reveal a second sidebar. Choose **Appearance** or **Roblox Player** to scroll to that section. The back arrow or Esc returns to your previous page. **Reduce motion** makes section changes immediate.

The navigation icons float in frosted groups. Select the Lumio logo in the top left to expand the labels. Select it again or use **Esc** to collapse them. The page stays in place.

![Expanded floating navigation with a sample game](docs/navigation.png)

In **Settings → Appearance**, choose **Classic**, **Ocean**, **Forest**, **Dune**, **Iris**, **Bloom** or **Mono**. Mono automatically uses dark highlights on light backgrounds and light highlights on dark backgrounds. Other themes remember your highlight colour. The Play button adapts to both preferences. Each colour theme has Light and Dark variants. Choose **System** to follow your operating system. You can also press **Ctrl+K** and enter a theme name to apply it.

The three previews use your chosen colours and cycle through the sidebar pages together. Use the arrows to step through them manually. Lumio saves changes immediately. New preferences use Blue. Existing installations keep their saved mode and highlight.

**Settings → Appearance** also includes the launcher font, custom title, automatic colour cycling and window backdrop. Choose Solid, Mica, Acrylic or Blur. Acrylic shows through the darker navigation pills and translucent controls. The Acrylic strength slider adjusts the window tint. Zero disables blur. Windows controls the native blur radius and requires compatible transparency settings.

**Motion blur** sets the strength of temporary blur on animated elements. Zero keeps movement sharp. Spotlight fades out on dismissal. The caret eases between nearby character positions over 96 milliseconds while native editing handles selection, composition and blinking. Windows controls system window animations.

When you navigate, the selected icon fills in and lifts briefly as the sidebar highlight moves to the new page. Lower pages enter from below and higher pages enter from above. **Reduce motion** makes navigation immediate and disables automatic preview rotation, slide transitions, icon motion, search, hover and wheel animations.

![The Appearance section of Settings](docs/themes.png)

## Graphics and recovery

**Profiles → Profile FFlags** opens a separate card and shares the same 18 allowed flags as **Advanced → FastFlags**. Checked values override the corresponding Graphics controls until you change those controls. Performance requests graphics quality level 1 and reduced grass motion. Quality requests level 21 and native resolution. The global FPS limit stays separate. Existing edited flags are preserved.

**Max Quality** controls Roblox’s separate Maximum quality setting on builds that provide it. Quality defaults to On, Performance to Off and Balanced to Use global setting. Older installations with a managed global Maximum quality value retain it until you select an override. **Reset to defaults** in the Profile FFlags card restores the selected preset’s flags and Max Quality without changing the basic graphics controls. For custom profiles, reset clears manual flags and follows the global setting.

Lumio writes a small set of graphics options to the selected version’s `ClientSettings\ClientAppSettings.json`. Roblox controls which options it accepts. Results vary by client version, game and hardware. Choosing Automatic leaves the corresponding settings to Roblox and any existing overrides.

Applied changes persist across launches, including launches outside Lumio. To undo them, close Player and choose **Settings → Restore Roblox settings** before removing Lumio. To keep them off, use Balanced and reset that profile to defaults. Restore applies to the detected version. For modded installations, restore each build and turn off any active packs and global overrides. It preserves unrelated JSON fields and skips overrides another tool changed after Lumio wrote them. A malformed settings file stops the write.

Lumio stores preferences, the last 50 activity entries and per-version recovery records under the current user’s local application data directory in `Lumio`. On Windows this is `%LOCALAPPDATA%\Lumio`. Keep the `overrides` and `asset-backups` directories until you have restored your settings. **Advanced → Activity → Clear history** clears the local activity list.

## Develop

Install the .NET 10 SDK. Run these commands from the repository root.

```sh
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build
dotnet run --project src/Lumio.Desktop
```

The UI tests use Avalonia Headless with Skia. To capture screenshots, set `LUMIO_CAPTURE_DIR` to an existing directory before running tests. Tests use temporary files and a simulated Player service. They do not install Roblox or open a browser.

Publish a self-contained Windows x64 build with the following command.

```sh
dotnet publish src/Lumio.Desktop -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

### Codex attribution

Run `sh scripts/setup-codex-attribution.sh` once from the repository root in Git Bash or a Unix shell to enable the optional commit hook for your clone. It preserves the primary author and adds `Co-authored-by: codex <codex@openai.com>` to commits made in a Codex session. Ordinary terminal commits stay unchanged.

For a manual commit that includes Codex work, use `LUMIO_CODEX_COAUTHOR=1 git commit`. Use `LUMIO_CODEX_COAUTHOR=0 git commit` to opt out for one commit. GitHub web edits and squash merges run outside this hook. Keep the trailer in the final commit message when squashing.

### Milestone releases

Set the desktop project version and add release notes in `docs/releases/vX.Y.Z.md` for the milestone. Push the matching `vX.Y.Z` tag to run the Windows milestone workflow. It tests the app, builds the ZIP and publishes it to GitHub Releases with a SHA-256 checksum. A regular branch push does not publish a release.

For manual publishing from the tested commit on Linux, run `scripts/package-windows.sh vX.Y.Z` to create a clean ZIP and SHA-256 checksum under `artifacts`. The script requires `zip` and `unzip`. After pushing the matching Git tag to GitHub, an authenticated maintainer can run `scripts/publish-release.sh vX.Y.Z` with GitHub CLI to attach and publish the package. The publisher works with a new or draft release and refuses to replace a published version.

### UI performance

All pages apply the first wheel movement immediately, then use Avalonia frame callbacks and elapsed time for smooth scrolling. Vertical scroll edges fade only where content continues. Skia adds a light blur in the edge strips when the drawing surface is available. Windows uses Avalonia’s default hardware acceleration and composition options, with software rendering available as a fallback. The actual frame rate depends on the display and graphics driver. Theme previews reuse temporary images during a slide and return to vector rendering at rest.

### Project structure

- **Lumio.Core** contains profile data, atomic JSON writes, version discovery, installer validation, process launch and per-version recovery, public game metadata and local join detection.
- **Lumio.Desktop** contains the Avalonia application, themed views and MVVM commands. The application supplies a platform service through `IBootstrapper`. Window-specific behavior such as animations, sizing and title bar actions stays in the view.
- **Lumio.Tests** exercises discovery, storage, recovery, launch decisions, error handling and rendered UI interactions.

### Adding a page

Register each internal sidebar page in `Section` and wire its view into `MainWindow`. The sidebar, search, page transitions and theme preview rotation use the same order defined by `NavigationItem.Pages`. Give the new entry an icon in `NavigationItem` with both outlined and filled paths in `Glyph` and a text-free layout in `ThemePreview.DrawPage`. The preview uses a generic layout until the custom one is ready. External Roblox links open in a browser and stay outside the rotation.

### Nested corners

Use `Views/SurfaceGeometry.cs` for rounded cards containing another rounded surface. The outer radius equals the inner radius plus the distance between the outer edges, including the border stroke. The `group inset`, `group roomy` and `group panel` styles provide 8, 12 and 16 units of inset around a 10-unit inner radius. Put gaps between siblings on their panel so the first and last items keep the same edge spacing. Check the hover and expanded states at compact and full widths.

### Windows verification checklist

Use a standard Windows account with the desktop Player. Confirm setup passes signature verification, refresh detects the installation, and Launch opens Player with the selected profile. Check the Windows tray, title, backdrops, Studio detection and Discord status if available. Test reversible global settings and media packs against a backup. Check that another launch while Player is open leaves the client settings untouched. After closing Player, restore the settings and compare with the original JSON. Also check the native window controls, scaling and minimize-on-launch behavior. Switch between a preset and a custom profile from Home, reopen the picker, then restart Lumio and check the saved selection. On a high-refresh display, try rapid scroll reversals and sidebar navigation with different window backdrops.

## License

Apache 2.0. Lumio is independent of Roblox Corporation. Roblox and its marks belong to their respective owners. Live thumbnails come from Roblox.
