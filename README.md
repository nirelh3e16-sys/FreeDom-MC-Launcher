**English** | [Русский](README.ru.md)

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
| **Profiles** | The list of profiles. Open one to launch it, view the log, change settings, install mods, set a skin or delete it. |
| **Create profile** | Step-by-step creation: Minecraft (version, loader, nickname, memory, Java) or a shortcut. |
| **Settings** | Memory (maximum and initial), Java flags (custom or a ready G1GC preset), Java selection, nickname. |
| **Game log** | Opens a separate `cmd` window with the live log: time, thread, level, colored warnings and errors. |
| **Mods and modpacks (Modrinth)** | Search and install mods (with dependencies), resource packs, shaders and whole `.mrpack` modpacks. |
| **Minecraft versions** | The list of releases and snapshots. |

Deleting a profile asks whether to also delete the instance folder (worlds, mods) and the game files; for the last instance it offers to remove the shared files (libraries, assets, Java).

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

**Version:** `0.6.0`\
**Status:** early development\
**Developer:** FreeDom Studio

## Roadmap

-   Microsoft account login.
-   CurseForge support.

------------------------------------------------------------------------

*Created by FreeDom Studio as a first step in learning C#.*
