**English** | [Русский](README.ru.md)

<p align="center"><img src="freedom_mc_launcher.svg" width="96" alt="FreeDom MC Launcher"></p>

# FreeDom MC Launcher

> **A console Minecraft launcher that downloads the game and Java by itself, installs mods from Modrinth and runs your instances.**

This is my very first C# project. It started as a tiny program for launching shortcuts from one place and has grown into a full console Minecraft launcher. Shortcuts are still supported, so it can also launch ordinary Windows applications.

------------------------------------------------------------------------

## Features

-   **Profiles** — several instances, each with its own version, mod loader, nickname, memory and Java settings.
-   **Automatic game installation** — the client, libraries and assets are downloaded from Mojang's servers with checksum verification. After the first install an instance launches offline.
-   **Automatic Java** — the launcher downloads the right Java version (Eclipse Temurin) for the selected Minecraft version.
-   **Mod loaders** — Fabric, Quilt, Forge and NeoForge.
-   **Modrinth** — search and install mods (with required dependencies), resource packs, shaders and whole `.mrpack` modpacks.
-   **Launch settings** — maximum and initial memory, custom Java flags, a ready-made G1GC flag preset, Java selection.
-   **Game log** — the `Log` command opens a new console window with the live game log.
-   **Personal skin** — a skin only you can see (via the CustomSkinLoader mod).
-   **Shortcuts** — launch any program or `.lnk` shortcut from the same list.

## Interface

The launcher starts with a large logo and a main menu. Use the arrow keys `↑` `↓`, `Enter` to open, `Esc` to go back and digits `1`–`9` for quick selection. Every section opens as a separate screen:

| Section | What it does |
|---|---|
| **Play** | Pick a profile and launch it. The game runs in the background and the launcher stays usable. |
| **Profiles** | The list of profiles. Open one to launch it, view the log, change settings, browse mods (name, description, file size and source: Modrinth or File), install mods, set a skin or delete it. |
| **Create profile** | Step-by-step creation: Minecraft from scratch (version, loader, nickname, memory, Java), **import of a `.mrpack` file** or a shortcut. |
| **Settings** | Two parts. *Profile settings*: memory (maximum and initial), Java flags (custom or a ready G1GC preset), Java selection, nickname. *Launcher settings*: accent color (16 console colors), applied immediately. |
| **Game log** | Opens a separate `cmd` window with the live log: time, thread, level, colored warnings and errors. |
| **Mods and modpacks (Modrinth)** | Search for mods, resource packs, shaders and whole `.mrpack` modpacks. Results are shown with descriptions; `Enter` opens a project window (author, publish date, project age, downloads, description) with "Download" and "Open in browser" actions. |
| **Minecraft versions** | The list of releases and snapshots. |

Downloading and preparing the game, Java, mods and modpacks is shown with progress bars and percentages.

Wherever a file is needed (a `.mrpack` modpack, a skin, Java, a shortcut), the usual file-open window appears, so you never have to type a path.

Deleting a profile asks whether to also delete the instance folder (worlds, mods) and the game files; for the last instance it offers to remove the shared files (libraries, assets, Java).

## Interface language

The launcher works in Russian and English. On the first launch, before choosing a drive, it asks for the language (the question is in English, and the system language is suggested by default). You can change the language in "Settings → Launcher settings → Language". The installer and uninstaller take the language from the system: Russian on a Russian Windows, English otherwise.

Languages live in the root folder, in the `lang` folder (`ru.json` and `en.json`). To add your own language, choose "Download a language template (.json)" in the launcher settings: the file `lang\template.json` contains every phrase of the launcher. Translate the values in `strings` (the keys, which are the original Russian phrases, must stay unchanged), change `code` and `name` in `meta`, save the file as `<code>.json` in the same folder and pick the language in the settings. Phrases left untranslated show in English. For translators: the environment variable `FREEDOM_LANG_DEBUG=1` writes untranslated phrases to `lang\_missing.log`.

## Smart search and icons

-   **Smart search.** If a Modrinth search finds nothing, the launcher checks the wrong keyboard layout (`ыщвшгь` → `sodium`), transliteration (`содиум` → `sodium`) and typos, then asks: "Did you mean "sodium"? 1 — yes, 2 — no". It never changes your query by itself.
-   **Project icons (experimental).** Search results show each project's icon. Off by default; turn it on in "Settings → Launcher settings". Requires a console with 24-bit color. PNG icons are read; for other formats a tile in the project's color is shown.

## Skin wardrobe

Profile settings → "Skin and wardrobe". Only you see the skin: it works through the CustomSkinLoader mod, which the launcher installs itself (the profile needs a mod loader).

-   **Upload a PNG.** Pick the file in the usual "Open" window. You can wear the skin right away or add it to the wardrobe.
-   **Find a skin.** Enter the name of a licensed account or a UUID, and the launcher fetches the skin from Mojang's servers. You can wear it (the previous skin is replaced) or add it to the wardrobe. If the console supports 24-bit colors, the skin is drawn right in it (front and back); otherwise a "View on NameMC" item appears.
-   **Wardrobe.** All skins live in the root folder, in the `Skins` folder, and their cards (name, source "Catalog" or "File", model) are stored in `Skins\skins.json`. A preview of the selected skin is shown to the right of the list (if the console and window allow it). `Enter` wears a skin in one click, `P` shows a preview, `Del` deletes. PNG files you simply drop into `Skins` show up in the wardrobe by themselves.

## Presets

A preset is a saved set of projects or settings that can be applied to any profile. All presets are stored in `Presets.json`.

-   **Mod presets and resource presets.** In the Modrinth catalog, mark projects with the spacebar. The selection is kept while you keep searching (`Tab` starts a new search). Then press `Ctrl+P` → confirm → enter a name and description.
-   **Applying.** Profile settings → Presets. Projects from a preset are downloaded at launch if they are missing. If a project does not support the profile's game version or loader, the launcher warns you. A mod preset can only be added to a profile with a mod loader.
-   **System preset** is the game settings file (`options.txt`). Profile settings → System preset → "Use this profile". Every new Minecraft profile will get these settings. If the new profile's game version does not support them, the launcher says so and keeps the default settings.

## Root folder

Profiles, presets, launcher settings, Minecraft files and the downloaded Java live in one root folder. By default it is `%APPDATA%\FreeDomMCLauncher\`. On the first launch (or during installation) you can choose a drive or any other folder. The choice is remembered in `%APPDATA%\FreeDomMCLauncher\location.json`. If data from earlier versions is found next to the launcher, the wizard offers to move it into the root folder.

```text
<root folder>\
  profiles.json  Presets.json  launcher_settings.json
  Skins\  (wardrobe: PNG skins and skins.json)
  minecraft\  versions  libraries  assets  runtime (Java)  instances (profiles)
```

## Installer and uninstaller

The separate `FreeDomMCSetup` project builds into a single `FreeDomMCInstaller.exe` (`dotnet publish -c Release`). It looks the same as the launcher.

-   **Install.** Downloads `FreeDomMCLauncher-win-x64.zip` from the chosen GitHub release, extracts it into the chosen folder, optionally adds shortcuts on the desktop and in the Start menu, and registers the launcher in Windows "Apps". An uninstaller, `FreeDomMCUninstaller.exe`, is placed next to the launcher.
-   **Update.** Run the installer again: it offers to update to the latest version or pick any other one (including a downgrade). Data in the root folder is untouched.
-   **Uninstall.** The uninstaller (or "Settings → Apps") offers three options: remove everything, only the launcher (data is kept), or only the root folder (the launcher stays). Removing data requires typing a confirmation word.

For a release to be found by the installer, attach an archive named `FreeDomMCLauncher-win-x64.zip` to it on GitHub.

## Requirements

-   .NET 9
-   Internet access for the first game installation (the launcher downloads Java itself)
-   Windows is the main platform. The log window is also implemented for Linux and macOS, but is less tested there.

## Getting started

1.  Download or clone this repository.
2.  Open a terminal in the project folder.
3.  Run the application:

``` powershell
dotnet run
```

Then choose "Create profile" and afterwards "Play".

The `profiles.json` file and the `minecraft` folder are created automatically.

## How it is organized

``` text
profiles.json                      the list of profiles
minecraft/
  versions/  libraries/  assets/   shared game files
  runtime/                         downloaded Java
  instances/<name>/                saves, mods and launcher.log of each instance
```

## Mods and Modrinth

Mods, resource packs and shaders are installed into a specific instance, and compatible versions are chosen for its Minecraft version and loader. `Search modpack ...` creates a new profile from a Modrinth modpack. Fabric and Quilt are the simplest to set up. Forge and NeoForge are installed with their official installer, and Forge older than 1.13 is not supported.

## Limitations

-   Offline mode only for now: there is no Microsoft account login.
-   A personal skin is visible only to you; other players on a server see the default skin.
-   No CurseForge support.

## Project status

**Version:** `0.13.0`\
**Status:** early development\
**Developer:** FreeDom Studio

## Roadmap

-   Microsoft account login.
-   CurseForge support.

------------------------------------------------------------------------

*Created by FreeDom Studio as a first step in learning C#.*
