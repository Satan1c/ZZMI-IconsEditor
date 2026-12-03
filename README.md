# ZZMI Icons Editor

ZZMI Icons Editor is a desktop editor for Zenless Zone Zero character-select icons.
Run it from the folder that contains `Select.ini`; it stores its data and generated game textures there.

The app is built with Avalonia and compiled with Native AOT, so it needs no .NET runtime.
It runs on Windows x64, Linux x64 and macOS arm64.

## Screenshots

![Library](docs/screenshots/01-library.png)
Library with mixed ON/OFF/PART switches.

![Character editor](docs/screenshots/02-editor.png)
Character editor with per-skin switches and the icon strip.

![Crop dialog](docs/screenshots/03-crop.png)
Re-cropping an icon with the dimmed full-image preview.

![ZIP import review](docs/screenshots/04-zip-import.png)
ZIP import with selectable matches.

![Plain theme with the Japanese pack](docs/screenshots/05-plain-theme-language.png)
Plain theme with the Japanese pack.

## Features

- Search characters and skins in any language, filter by skin count or gender, and switch characters, the selection portraits and individual skins.
  Pyrois male and Pyrois female are mutually exclusive.
- Upload PNG, JPEG or WebP images as new icons for a skin, and crop them to the portrait mask.
  The uploaded original is kept, so the icon can be re-cropped later.
- Mass install from community zip icon mods with **Import ZIP…**.
  The app reads the zip's `.ini` files, matches textures to slots by hash (following the resource names they reference), and applies a shared hash to every slot that uses it.
  It skips unmatched textures, conflicting matches, and INI files inside folders whose names start with `DISABLED`.
  The review dialog lists every match with a checkbox; only the checked matches are imported, each as a new active custom icon named after the zip.
- Every write is journaled.
  If the app stops during a write, the next open or change rolls the mod back to its previous files.

## Interface

### Library

The first screen. Its top bar has **Import ZIP…**, **Refresh**, **Install language pack…**, **Restore all defaults** and **DDS: BC3**, with the language and theme menus on the right.
**Conversion problems** appears when older app data needs attention.

Below the top bar are the enabled portrait count, the search box, the filter (All agents, Multiple skins, Female, Male) and the **Enable selection portraits** switch.

Each character is a card showing its portrait, name, skin count and an ON/OFF/PART switch.
Clicking the card, or pressing Enter or Space on it, opens the character.
The switch changes the whole character.
PART means the character is on but one of its skins is off.
Clicking OFF or PART turns the switch on; clicking ON turns it off.

### Character editor

Opened from a card. The header has **← Back**, the character name, the character switch and **Restore this agent's defaults**, which restores every skin of the character after a confirmation.
Esc or Backspace also goes back, unless a text box has focus or an operation is running.

The left column lists the skins.
Each row has a thumbnail, the skin name, a ⚠ when the skin has a conversion problem (hover for details), and its own switch.
Clicking a row selects the skin.

The right column shows the current texture as a large preview with its size and file name, then the **Icons** strip:

- The bundled default comes first, then the custom icons, then a **+** tile.
- Clicking a tile makes it the active icon.
- Custom tiles have ✎ (rename) and ✕ (delete) buttons, and the same actions in their right-click menu.
- **+** opens a file picker for PNG, JPEG or WebP images, and an image dropped on the editor is handled the same way.
  The image goes through the crop dialog and is added as a new custom tile.

Below the strip, **Restore bundled image** makes the bundled icon active, and **Load full image** opens the crop dialog on a full source image in the app folder when one is available.
**Edit crop** re-crops the selected custom icon from its stored original.
It is disabled for bundled artwork and for icons with no stored original, such as icons from a zip import.

### Crop dialog

- The whole image is shown, dimmed outside the frame; the full-strength part is what gets saved.
- Zoom with the mouse wheel, the zoom slider, or the + and - keys.
  Drag to pan, or use the arrow keys (Shift for larger steps).
- **Allow partial overlap** lets a partial crop fit the whole image inside the frame.
- **Apply to all skins** saves the same framing for every skin of the character.
  It is enabled only when the character has more than one skin.
- Ctrl+C and Ctrl+V (Cmd on macOS) copy and paste the framing between slots when the source images have the same dimensions.
- **Reset image** restores the starting framing; Esc cancels.

## App folder

Launch the extracted editor with its `editor/defaults/` directory beside the executable or macOS `.app` bundle.
The editor reads and updates that app folder at startup. Use **Refresh** to reload its files.

Only one editor can update an app folder at a time.
The app takes `editor/.lock` while reading or writing app data, and reports the folder as locked if another editor still holds it after 30 seconds.

## Files in the app folder

The app folder contains the game files and editor data:

- `Select.ini`, the only ini. The game reads it, and disabled slots are left out.
- `icons/default/<gender>/<character>/<skin>/<skin>.dds`, the generated live icons. This path stays the same when you select a different image for a skin.
  The editor writes BC3 sRGB DDS by default. Use the **DDS** button to switch future saves to BC1 sRGB.
- `editor/defaults/<gender>/<character>/<skin>/<skin>.<hash>.png`, with one PNG per portrait.
  Use `female`, `male`, or `unknown` for gender. Use letters, digits, hyphens, or underscores in character and skin folders. The eight-digit hexadecimal hash identifies the game texture.
  An optional crop suffix contains four coordinates, as in `default.7bf57b2b.478_63_1270_848.png`.
- `editor/variants/`, `editor/sources/` (including uploaded image originals under `sources/custom/`) and `editor/state.json`, which store edits and preferences.

Add a character or skin by creating its folders and placing a matching PNG inside. The editor gets the roster from those files.
For example, `editor/defaults/female/alice/default/default.7bf57b2b.png` generates `[TextureOverride.Alice.Default]` and `icons/default/female/alice/default/default.dds`.
Folder names such as `skin1` and `summer-outfit` display as **Skin 1** and **Summer Outfit**. Release packages include 94 default portraits.
**Load full image** is available when a full source image is present under `editor/sources/`.

At startup, the editor generates `Select.ini` and DDS files in `icons/` from the available portraits and saved switches.
It imports numbered portraits from previous layouts, including the older Clean Icon Editor Lite layout.
The migration is one-way. Files it does not recognise are left untouched and listed in the status line.

If a DDS conversion fails, the app reports it under **Conversion problems**.
It keeps any previous DDS and omits the slot from `Select.ini` when no DDS is available.

BC1 can save faster and uses half the DDS texture data. It reduces alpha to fully transparent or fully opaque pixels and can reduce color quality.
Changing formats affects future DDS writes. The editor keeps source PNGs so BC3 can be regenerated.

## Download

Get the latest build from [GitHub Releases](https://github.com/Satan1c/ZZMI-IconsEditor/releases/latest).
Package names use the version from the release tag without the `v`.

- `ZZMI-IconsEditor-<version>-win-x64.zip`, `ZZMI-IconsEditor-<version>-linux-x64.zip` and `ZZMI-IconsEditor-<version>-osx-arm64.zip` contain the editor and its default portraits.
  Extract the package and launch the editor from the resulting `ZZMI-IconsEditor/` folder. To upgrade an existing installation, copy the contents of the extracted folder into your app folder.

## Portable use

- Run the editor from the app folder. There is no installer.
- Settings are stored in `settings/` and installed language packs in `languages/<id>/`, both next to the executable.
  On macOS they are next to the `.app` bundle, not inside it.
- Next to the executable are the native libraries: SkiaSharp (rendering), HarfBuzzSharp (text shaping), and AvaloniaNative on macOS or av_libglesv2 on Windows.
  Keep them beside the executable.
- Nothing is written to the user profile or to system folders.
- The editor writes `Select.ini`, game textures and editor data in the app folder, including `editor/.lock`.
- The app folder must be writable. If it is not, the app reports the folder.

## Languages

English is built in and supplies any missing translations, including character names and generic labels such as **Default** and **Skin 1**.
Other packs (Traditional Chinese `cht`, `de`, `es`, `fr`, `ja`, `ko`) are in this repository under [`Text`](https://github.com/Satan1c/ZZMI-IconsEditor/tree/main/Text), in `Text/<lang>/`.
Download the desired language's `manifest.json` and `messages.csv`, keeping them in the same folder, then select **Install language pack…** and choose `manifest.json`.
The pack is copied to `languages/<id>/` and becomes the current language.
The manifest provides the language id, display name and pack version.

Pack files are UTF-8 `key,text` CSV files.
Rows with unknown keys, or whose `{placeholders}` differ from English, are skipped and listed as load errors.

## Themes

Two themes are built in, selectable from the theme menu in the top bar:

- **Street** (default): ink outlines, hard shadows, pill-shaped controls, lime action buttons, yellow selection, Barlow Condensed headings and Rubik body text.
- **Plain**: the same layout with flat styling: thinner outlines, smaller corner radii, no shadows and the system font.

The palettes, shape and fonts are in `Themes/<id>/colors.json`, `shape.json` and `fonts.json`.
The chosen theme is saved in `settings/theme` and the chosen language in `settings/language.txt`.

The Street theme uses two fonts, both licensed under the SIL Open Font License 1.1:

- Barlow Condensed, for headings. Copyright 2017 The Barlow Project Authors.
- Rubik, for body text and buttons. Copyright 2015 The Rubik Project Authors.

The licences are in `Themes/street/fonts/licenses/` (`BarlowCondensed-OFL.txt` and `Rubik-OFL.txt`).

## Building from source

Open `ZZMI-IconsEditor.slnx` in your IDE. It contains the editor and test projects.
Install the .NET 11 SDK pinned in `global.json`.

For IDE runs, copy `editor/defaults/` from an extracted release into the repository root once.
Builds copy those PNGs beside the development executable.

```
dotnet build ZZMI-IconsEditor.slnx
dotnet test tests/ZZMI-IconsEditor.Tests
```

Publish a native build on the target OS:

| Target | Command |
| --- | --- |
| Linux x64 | `dotnet publish ZZMI-IconsEditor.csproj -c Release -r linux-x64 -o artifacts/linux-x64` |
| Windows x64 | `dotnet publish ZZMI-IconsEditor.csproj -c Release -r win-x64 -o artifacts/win-x64` |
| macOS arm64 | `./scripts/publish-macos.sh` |

Requirements:

- Linux: Clang and zlib development headers (`clang zlib1g-dev` on Ubuntu, as used in CI).
  Running the app needs a graphical session.
- Windows: Visual Studio Build Tools with the Desktop development with C++ workload.
- macOS: Xcode Command Line Tools (`xcode-select --install`).
  The script publishes `osx-arm64` by default and also accepts `osx-x64`.
  It creates an ad-hoc-signed `artifacts/<rid>/ZZMI Icons Editor.app`.

The **Build Native AOT** GitHub Actions workflow validates language packs, runs tests on Linux and builds Windows x64 and Linux x64 on pushes to `main`, version tags, pull requests and manual dispatch.
Build the macOS base ZIP locally with `scripts/release-macos.sh v1.0.0`.
Add the same default portrait tree to each platform ZIP before publishing.

```sh
python3 scripts/package-release.py <build.zip> <defaults-directory> <release.zip>
```

Pass the directory that contains the gender folders under `editor/defaults/`.

## Credits

Game characters and related textures are property of miHoYo.
The sticker art in the screenshots is from "Nub"'s game mod: https://gamebanana.com/mods/574763.

## Licence

ZZMI Icons Editor is licensed under the GNU General Public License v3.0; see [LICENSE](LICENSE).
