# Developing Lumio

Install the .NET 10 SDK. Run these commands from the repository root.

```sh
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build
dotnet run --project src/Lumio.Desktop
```

Every pull request runs `dotnet test -c Release` on Windows. The UI tests use Avalonia Headless with Skia. To capture screenshots, set `LUMIO_CAPTURE_DIR` to an existing directory before running tests. Tests use temporary files and a simulated Player service. They do not install Roblox or open a browser.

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
