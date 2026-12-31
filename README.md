# azMUD

A cross-platform successor to the zMUD and cMUD MUD clients. It runs on macOS first, then Windows and Linux, and
possibly iPad later. The aim is that cMUD users can bring their existing packages, scripts and maps over unchanged:

- **Scripts** – the cMUD scripting language (cScript/zScript) and Lua, including cMUD's `zs` Lua API.
- **Maps** – cMUD `.dbm` map databases open directly and save back in cMUD's own schema. zMUD `.mdb` maps are converted
  to `.dbm` on import; the original is not changed.
- **Settings** – cMUD `.pkg` packages, XML and text exports, and session folders import without loss and go back to
  cMUD with File › Export Settings (`.pkg` or cMUD XML; an unchanged package is written back row for row).
- **Protocols** – telnet with MCCP v1/v2, GMCP, MSDP, MSSP, MXP, MSP, NAWS, TTYPE/MTTS, CHARSET, EOR/GA and TLS.

Built with C# / .NET 10, Avalonia 12 and Claude Opus 5.6.

## What this fork adds

This is a fork of [peter-dolkens/azMUD](https://github.com/peter-dolkens/azMUD). The `main` branch is the original; the
`improvements` branch adds:

- **Mapper**
  - The zone list shows sub-zones under their parent. Zone › Move Zone… changes a zone's parent, and New Zone asks for one.
  - The box of a link to another zone can be dragged further out, with its label.
  - Shift-drag draws a selection box anywhere on the map, and Shift-click adds or removes a room. In edit mode the selected
    rooms can be deleted, or moved to another level or zone, together.
  - Up, down, loop and "other" links can be selected, edited and deleted by clicking their arrows and circles.
  - A classic zMUD map style, in Map Preferences.
  - Find Location on MUD also uses the room's exits, the directions its text names and the rooms walked through before.
  - Look (Reload Room Info) leaves out lines that came before the room, and removes unexplored exits the MUD doesn't list.
  - `#WALK` in Fast mode keeps the position marker right when rooms on the way are recognised.
  - `#MOVE west` also follows a link to the west that has its own command (`knock` on a gate) when it is the only one that
    way, so the marker keeps up while you follow another player.
  - A refused step in a pasted or typed-ahead route ("You bump into the hedge") no longer makes a room, and more such
    messages are known.
  - `#REMAP zone` starts a zone again with one empty room, for places that are different on every visit.
  - `#FINDROOM pattern [variable]` finds the room the MUD shows you a picture of, such as in a crystal ball, from its
    description and exits. It says when it is only a guess.
  - `#REREAD [command]` takes over the text of the room you walk into, with Edit map off too, for places whose scenery
    changes. Every text seen is kept next to the map, and `#FINDROOM` compares with all of them.
  - A picture behind a zone, in Zone Properties: tiled or as one picture, with a slider for its strength and a live
    preview. There are 39 ready-made tiles in [extras/zone-backgrounds](extras/zone-backgrounds/README.md).
  - The # button in Room Properties › Exits sets an exit's destination by room number, in any zone, with a way back if
    wanted.
- **Countdown timers**: a Timers window with an editor, a toolbar button, `#COUNTDOWN` and `%countdown`. A timer runs for
  a length of time or until a time of day (`5:30pm`). See the [Timers guide](pages/docs/guides/timers.md).
- **zMUD import**: zMUD 7 maps (`.mdb`) are converted to `.dbm`, and `.mud` settings files keep more of their triggers,
  buttons, gauges and status lines.
- **Syntax and Compatibility Report**: no more false alarms for text between quotes, comparisons and button colours.
- **Windows and editing**
  - Button bars and the status strip are as high as their rows.
  - The main window opens maximised on the primary monitor.
  - A red strip beside the command line shows when triggers are off; clicking it turns them on.
  - The package editor sets the size of buttons and gauges.
  - Shortcuts are named Ctrl, Alt and Shift on Windows and Linux.
  - Off macOS, the spell checker uses a UK English dictionary (en_GB), and the menus say "Centre".

## Running

```sh
dotnet run --project src/AzMud.App                 # sessions list
dotnet run --project src/AzMud.App -- --demo       # built-in fake MUD, no network
dotnet run --project src/AzMud.App -- --loopback   # in-process MUD with GMCP, a map and the script engines
AZMUD_LOG=1 dotnet run --project src/AzMud.App -- --loopback   # also print Avalonia's warnings (binding errors) to stderr
dotnet test AzMud.slnx                             # all tests
```

Crash and error logs go to `~/.azMUD/crash`, and the next launch says when the previous run ended abnormally. See
*Crash reports and abnormal exits* in the [App README](src/AzMud.App/README.md), which also describes DevControl for
scripted, recorded demos.

## Where azMUD keeps your data

Everything azMUD saves is in `~/.azMUD` (`%USERPROFILE%\.azMUD` on Windows); set `AZMUD_HOME` to use another folder (a
portable install, tests):

| Path | What |
|------|------|
| `azMUD.json` | app preferences |
| `sessions/<session>/session.azmud.json` | the session: connection and settings |
| `sessions/<session>/map.dbm` | the session's map (New Map), or an imported copy |
| `sessions/<session>/scripts/`, `logs/`, `sounds/`, `data/` | Lua modules, logs, sounds, zScript's files and databases |
| `sessions/<session>/layout.json`, `history.txt` | window layout, command history |
| `sessions/<session>/timers.json` | the countdown timers, so a running one goes on after a restart |
| `dictionary.txt` | words added to the spell checker off macOS (macOS keeps them in the system's dictionary) |
| `sessions/<session>/layouts/`, `layouts/default.json` | layouts saved with Layout › Save Layout As…, and the default layout for all sessions |
| `packages/<package>/` | shared packages any session can use |
| `crash/` | crash and error logs |

Passwords are never in these files: they are in the macOS Keychain, the Windows Credential Manager or the Secret
Service. A session folder is self-contained (paths inside it are relative), so it can be backed up, copied or moved as
a unit. Imported cMUD maps are copied into the session folder by default, so azMUD never writes to your cMUD files;
Tools › Map › Open Map uses a map in place, for example one map shared by several sessions. The first launch of this version
copies the data of older versions from `~/Library/Application Support/azMUD` (`%APPDATA%\azMUD`, `~/.config/azMUD`) and
leaves a `README-MOVED.txt` there. Details: *Where azMUD keeps your data* in the [App README](src/AzMud.App/README.md).

## Building and packaging

The version is set once, as `<Version>` in [`Directory.Build.props`](Directory.Build.props). It ends up in the
assemblies, the About box (`0.1.0 (1a2b3c4)`: the version and the commit), the macOS `Info.plist`, the Windows file
version and the package names. Any build can override it with `-p:Version=1.2.3`, and CI does this for release tags
(`v1.2.3` → `1.2.3`).

The packages are self-contained: users don't need .NET. Everything goes to the git-ignored `artifacts/` folder.

| Script | Produces | Runs on |
|---|---|---|
| `build/macos-signing.sh` | a stable local code-signing identity (`create`, `show`, `delete`) that `package-macos.sh` uses | macOS |
| `build/package-macos.sh` | `azMUD.app` and `azMUD-<v>-macos-universal.dmg` (Apple Silicon + Intel); `--per-arch` builds `-arm64.dmg` and `-x64.dmg` instead, `--zip` adds a zip | macOS (needs `codesign`, `lipo`, `hdiutil`) |
| `pwsh build/package-windows.ps1` | `azMUD-<v>-win-x64.zip`, `azMUD-<v>-win-arm64.zip` (a folder with `azMUD.exe`) | Windows, or PowerShell 7 on macOS/Linux |
| `build/package-linux.sh` | `azMUD-<v>-linux-x64.tar.gz`, `azMUD-<v>-linux-arm64.tar.gz` (`app/azmud`, `azmud.desktop`, icons and `install.sh`); `--appimage` also builds an AppImage when `appimagetool` is installed | Linux or macOS |

Every script takes `--version`/`-Version`, `--no-r2r`/`-NoReadyToRun` and `--no-trim`/`-NoTrim`. Each checks that
the Lua, Skia, HarfBuzz, SQLite and .NET runtime native libraries are in the output for the right architecture. The macOS script also takes
`--smoke-test [seconds]`. It starts the finished app with `--loopback` (both slices of a universal app; the Intel
one under Rosetta) and checks three things: the app stays up, `liblua54`, `libSkiaSharp`, `libHarfBuzzSharp`,
`libAvaloniaNative` and `libcoreclr` are loaded from inside the bundle, and stderr has no exceptions.

Sizes for 0.1.0 (trimmed, with ReadyToRun; the default):

| Package | Download | Installed | Untrimmed download | Untrimmed installed |
|---|---|---|---|---|
| macOS universal `.dmg` | 79 MB | 177 MB | 118 MB | 271 MB |
| macOS arm64 / x64 `.dmg` | 39 / 41 MB | 91 / 86 MB | 57 / 63 MB | 139 / 132 MB |
| Windows x64 / arm64 `.zip` | 37 / 35 MB | 85 / 92 MB | 57 / 54 MB | 132 / 145 MB |
| Linux x64 / arm64 `.tar.gz` | 37 / 35 MB | 85 / 89 MB | 56 / 52 MB | 129 / 139 MB |

**The macOS universal app.** `lipo` only merges Mach-O binaries. A self-contained .NET app also has managed files
that are specific to one architecture: `System.Private.CoreLib.dll` and every ReadyToRun-compiled assembly. So
`azMUD.app` holds one complete app per architecture, in `Contents/MacOS/arm64/` and `Contents/MacOS/x64/`. The bundle's
executable `Contents/MacOS/azMUD` is a lipo'd .NET app host. Its arm64 slice starts `arm64/AzMud.App.dll` and its x86_64
slice starts `x64/AzMud.App.dll`, so macOS picks the architecture and the bundle identity (menu, Dock icon) stays
azMUD's. This doubles the size, so `--per-arch` is there for smaller downloads. `Info.plist` comes from
[`build/macos/Info.plist`](build/macos/Info.plist): bundle id `com.azmud.client`, category role-playing games,
`NSHighResolutionCapable`, and `LSMinimumSystemVersion` 15.0, because KeraLua 1.4.9's `liblua54.dylib` needs
macOS 15 (see [`src/AzMud.Lua/README.md`](src/AzMud.Lua/README.md)).

**Icons.** [`build/icon/IconRender`](build/icon/IconRender) draws every app icon with SkiaSharp
(`dotnet run --project build/icon/IconRender`; the letters are Manrope, in [`build/icon/fonts`](build/icon/fonts) with
its OFL licence). Each icon has a large drawing and, where that is too detailed below 64 px, a small one, and each size is
drawn for itself. It writes the choices of the app icon picker (`src/AzMud.App/Assets/AppIcons/<id>.ico` and `.png`) and,
for the installed icon (Soft Terminal), `png/` (the Linux sizes and the 1024 px master), `azMUD.ico` (embedded in
`azMUD.exe` via `ApplicationIcon`) and an iconset that `iconutil -c icns build/icon/azMUD.iconset -o build/icon/azMUD.icns`
turns into `azMUD.icns`. The generated files are checked in (not the iconset). To change an icon, edit
`IconRender/Designs.cs` and run it again. The installed icon cannot change after the build; the picked one is what the
running app shows (Dock, taskbar, windows).

### Signing and notarization (macOS)

**Local signing identity.** An ad-hoc signature (`codesign -s -`) is a new code identity for every build, so the
Keychain treats each build as a different app and asks (for the login keychain's password) before it may read a
password an earlier build saved. `build/macos-signing.sh create` makes a self-signed code-signing certificate once, in a
keychain of its own (`~/.azMUD-signing/`, with a random password next to it; not the login keychain, and not left on
the keychain search list). While it exists, `build/package-macos.sh` signs with it and gives the bundle the designated
requirement `identifier "com.azmud.client" and certificate leaf = H"…"`, which stays the same from build to build, so
the Keychain trusts each new build as it did the last. `--adhoc` signs ad hoc anyway; `build/macos-signing.sh delete`
removes the identity. It is not a Developer ID: Gatekeeper still treats a downloaded copy as unidentified.

Without it the app is signed ad hoc. That is enough to run it on the Mac that built it. A copy
downloaded from the internet is quarantined, and Gatekeeper refuses to open it. For testing, you can clear the
quarantine with `xattr -dr com.apple.quarantine /Applications/azMUD.app`. A public release needs a Developer ID
signature and notarization. These steps have not been run yet:

1. Join the Apple Developer Program. Create a **Developer ID Application** certificate and install it in the login
   keychain. In CI, import the `.p12` into a temporary keychain.
2. Sign with the hardened runtime:
   `build/package-macos.sh --sign "Developer ID Application: <Name> (<TEAMID>)"`. This signs every nested Mach-O file
   (dylibs, `createdump`, the app hosts) first, with `--options runtime --timestamp` and
   [`build/macos/azMUD.entitlements`](build/macos/azMUD.entitlements) (JIT, unsigned executable memory, library
   validation off). It then signs the bundle and the `.dmg`.
3. Store the notary credentials once, with an app-specific password or an App Store Connect API key:
   `xcrun notarytool store-credentials azmud-notary --apple-id <id> --team-id <TEAMID> --password <app-specific-password>`
4. Submit and wait: `xcrun notarytool submit artifacts/macos/azMUD-<v>-macos-universal.dmg --keychain-profile azmud-notary --wait`.
   If it fails, `xcrun notarytool log <submission-id> --keychain-profile azmud-notary` lists each file it rejected.
5. Staple the ticket: `xcrun stapler staple artifacts/macos/azMUD-<v>-macos-universal.dmg`. For a zip release, notarize
   the zip, run `stapler staple` on the `.app`, and zip it again.
6. Check: `spctl -a -vvv -t install <dmg>` and `spctl -a -vv /Applications/azMUD.app`.

### ReadyToRun and trimming

Both are on by default for `dotnet publish` (the Packaging group of `AzMud.App.csproj`) and in the package scripts.
Measured on an Apple Silicon Mac (osx-arm64) with `--loopback`. The time runs from launch until the window is on
screen, and is the median of 8 runs:

| Publish option | Size | Startup |
|---|---|---|
| JIT only, untrimmed | 115 MB | 2.65 s |
| ReadyToRun, untrimmed (`--no-trim`) | 139 MB | 1.42 s |
| **ReadyToRun, trimmed (default)** | 91 MB | 1.44 s |

- **ReadyToRun** (`PublishReadyToRun`) precompiles the assemblies. It roughly halves the startup time for about 20%
  more size.
- **Trimming** (`PublishTrimmed`, `TrimMode=full`) removes the unused parts of the framework and the libraries. It
  saves about a third of the size and costs no startup time. It is set only for `dotnet publish`, because
  `PublishTrimmed` also switches off runtime features such as hot reload (`MetadataUpdaterSupport`) in ordinary builds.
  `-p:PublishTrimmed=false`, `--no-trim` or `-NoTrim` turns it off.

Trimming is safe because nothing the app runs relies on reflection the trimmer cannot see:

- The libraries (Core, Client, ZScript, Lua, Mapper, Mapper.UI, Import) set `IsAotCompatible`, and the App sets
  `EnableTrimAnalyzer`. The trim and AOT analyzers run on every build, so a new reflection use is a warning, and CI
  builds with `-warnaserror`.
- System.Text.Json uses source-generated `JsonSerializerContext`s: `PreferencesJsonContext` for the preferences file,
  `ZScriptJsonContext` for zScript's strings and the record database's view columns, and `NativeJsonContext` for
  `.azmud.json` profiles. JSON of arbitrary shape (zScript `%json`, `#SENDGMCP`, the loopback MUD's GMCP) is written
  and read with `JsonNode`, `JsonDocument` and `Utf8JsonWriter`. `JsonSerializerIsReflectionEnabledByDefault` is
  false in the App (also for debug runs) and in the ZScript, Import and Mapper test projects, so reflection-based
  serialization fails there as it would in the trimmed app.
- The mapper's undoable `SetProperty` (`PropertyEdit`) goes through `MapRecordProperties`, a table of getter and
  setter delegates for every public settable record property, instead of `GetType().GetProperty`.
- Avalonia (compiled bindings), CommunityToolkit.Mvvm and KeraLua (one static `[MonoPInvokeCallback]` entry point)
  need nothing extra.
- Dock.Avalonia (the dockable panels) binds its splitters by name, so the splitter models' properties are kept with
  `DynamicDependency`; its theme's other reflection bindings (MDI windows, overlay layers) are not used. The publish
  reports IL2104 for `Dock.Avalonia` and `Dock.Avalonia.Themes.Fluent` because of them (see *Dock layout* in the App
  README). The layout files use a source-generated `LayoutJsonContext`.

Checked in the trimmed builds: the `--smoke-test` of the arm64, x64 and universal apps (both slices), the screenshot
tour (`AZMUD_SCREENSHOT_DIR=<dir> azMUD --demo`) on arm64 and on x64 under Rosetta, and `--loopback` for Linux x64 and
arm64 under Xvfb in Docker. They show the same output as the untrimmed builds. The trimmed Windows x64
build of this fork runs on Windows 11; the arm64 one has not been run.

The package scripts delete the App's intermediate folder for the runtime (`obj/Release/net10.0/<rid>`) before they
publish. The SDK's incremental ReadyToRun step keeps precompiled images that are newer than their inputs. So an
untrimmed publish that follows a trimmed one would ship the trimmed framework images, which fails at startup with
`MissingMethodException`. Clean that folder when you switch between trimmed and untrimmed with a plain `dotnet publish`.

### Continuous integration

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) builds the solution with warnings as errors and runs all tests
on macOS, Windows and Ubuntu. It uploads the `.trx` results. The Avalonia tests are headless, so Linux needs no
display or xvfb; `libSkiaSharp.so` needs only `libfontconfig1`. Tests that need `testData/` skip themselves. For a
`v*` tag, CI also runs the three package scripts with the tag's version and uploads the packages as artifacts.

`testData/` is a static, read-only snapshot of `references/` for the tests (`cp -cR references/ testData/`; a map that
a session has open is copied with `sqlite3 <map> ".backup <copy>"`). Like `references/`, it is local only and never
committed: the maps and packages are the user's and the MUD's. The tests never read `references/`, whose maps change
as the user plays.

## Layout

| Project | What it is |
|---|---|
| [`src/AzMud.Core`](src/AzMud.Core) | Shared contracts: settings model, profile, styled text, script host and map service interfaces |
| [`src/AzMud.Client`](src/AzMud.Client/README.md) | Session engine: connection (SOCKS4/5 and telnet proxies, connect timeout), telnet, ANSI, MXP, triggers, alarms, logging |
| [`src/AzMud.ZScript`](src/AzMud.ZScript/README.md) | cMUD scripting language: parser, interpreter, command processor, trigger patterns |
| [`src/AzMud.Lua`](src/AzMud.Lua/README.md) | Lua 5.4 engine with cMUD's `zs` API and the native `azmud` API |
| [`src/AzMud.Mapper`](src/AzMud.Mapper/README.md) | Map model, `.dbm` storage, pathfinding, speedwalks, room tracking and automapper |
| `src/AzMud.Mapper.UI` | Avalonia map view (described in the Mapper README) |
| [`src/AzMud.Import`](src/AzMud.Import/README.md) | cMUD package/XML/text import and export, and the native `.azmud.json` profile format |
| [`src/AzMud.App`](src/AzMud.App/README.md) | Desktop UI: several sessions as tabs, each a dock layout (the map, named windows, status strip, status window, four button bars and debugger dock, tab, float or pin around the output; saved per session), each with the zScript and Lua engines and their UI (`IClientUi`: named windows, dialogs, find, debugger, help, sounds, packages); cMUD's auto-reconnect, timestamps, #MENU and MXP link menus, the status bar (coloured items, clickable gauges, MXP gauges and stats, timers), the Timers window (countdown timers), button appearance, colour schemes; File › Export Settings, the syntax check and Compatibility Report, cMUD's command-line keys, proxies, map favourites and zone scripts; the package editor's code completion, hints, folding, brace matching, F1 and editor colours; cMUD's Script Debugger categories with the class tree; Load/Save Layout, #MAKEWINDOW's options and a capture window's own command line and status bar; a trigger or alias from the selection, Define Macro and Record Path; sessions opened offline, session icons and notes, composite sessions and the tabs and window reopened at the next start; the log viewer; MXP frames, RELOCATE, the MXP preferences and tag table, the MSP sound list; spell checking (the macOS checker, or Hunspell with a bundled UK English dictionary); passwords in the platform's credential store |
| `tests/*` | xUnit tests for each project |

Everything except `AzMud.App` and `AzMud.Mapper.UI` is UI-free and platform-neutral, so a future iPad front-end can
reuse it. Scripts, the mapper and the UI share one thread, as in cMUD. Network I/O runs in the background.

## Documentation

- [`docs/formats`](docs/formats) – cMUD file formats (`.dbm` maps, `.pkg` packages, session files), worked out
  from real files.
- [`docs/reference`](docs/reference) – cMUD language, commands, functions and mapper behaviour.
- [`docs/status/zscript-coverage.md`](docs/status/zscript-coverage.md) – which cMUD commands and functions are
  implemented.
- [`docs/status/cmud-features-gap.md`](docs/status/cmud-features-gap.md) – cMUD's features and preferences next to
  azMUD's (auto-reconnect, timestamps, menus, import, the mapper...), with the backlog.

`references/` is git-ignored. It holds local sample maps and packages and the extracted cMUD help. Integration
tests use these files when they are present and skip otherwise.
