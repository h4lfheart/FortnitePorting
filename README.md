# Fortnite Locker Simulator

An offline locker and cosmetic loadout playground built on top of the FortnitePorting codebase.

The simulator reads the cosmetic catalog available in the user's own local Fortnite installation. Every cosmetic discovered by the local catalog is selectable inside the simulator; there is no Epic account or ownership check, and selections are never written back into Fortnite.

## Current development milestones

- Native Locker page with category navigation, catalog search, and local outfit/back-bling/pickaxe/glider/emote selections.
- Grouped local presets for full loadouts, character, emotes, lobby, instruments, and cars, with backward-compatible loading of earlier preset files.
- Favorite and archive filters, cosmetic metadata filters, A–Z/season/rarity/series sorting, and random selection.
- A six-entry emote wheel, per-category unequip action, and additional local car and Festival instrument categories.
- Local UI resource compiler: decodes up to 384 relevant UI textures, builds a metadata catalogue of up to 96 matching Widget Blueprints, records widget-tree information where CUE4Parse can deserialize it, and writes a versioned manifest into the private app-data folder. It never uploads or commits extracted game assets.
- Interactive 3D preview using FortnitePorting's existing skeletal-mesh renderer. Outfit previews resolve the first HeroDefinition specialization's CharacterParts and overlay their skeletal meshes; an available lobby idle montage is applied.


### Locker parity features

The Locker supports a local favorite list, an archive that hides items without deleting them, filters for favorites/archive/set/series, sorting by name/season/rarity/series, and random selection from the current filtered catalog. Presets can be saved as full or grouped character, emote, lobby, instrument, and car selections. The first emote wheel supports up to six locally assigned emotes.

The simulator exposes the existing local asset loaders for cars and Festival instruments. Wraps and Jam Tracks are not currently exposed as Locker categories because this codebase does not yet provide compatible Locker asset loaders for those content types. No online Epic Locker connection or account changes are performed.

## Important implementation boundary

Fortnite UI is stored as Unreal UMG/Widget Blueprint assets. Those widgets depend on Unreal Engine runtime classes, bindings, and game-specific behavior; they cannot simply be compiled into a standalone Avalonia window. The compiler prepares local texture resources and indexes Widget Blueprint metadata. It does not execute Unreal UMG graphs or game-specific bindings. The Locker layout and interaction behavior are implemented natively in Avalonia, with locally compiled visual resources used by the app.

The 3D preview supports assembled outfit skeletal meshes and emote montage playback when the required local assets are available. Cosmetic-specific socket attachment, all variant channels, and exact in-game lighting/camera matching remain follow-up work.

> This is an independent fan project and is not affiliated with or endorsed by Epic Games. Do not distribute extracted Fortnite game assets with source code or releases.

---

<div align="center">

# Fortnite Porting


[![Discord](https://img.shields.io/discord/866821077769781249?logo=discord&logoColor=white&label=Discord&color=7289da)](https://discord.gg/fortniteporting)
[![Blender](https://img.shields.io/badge/Blender-4.2+-blue?logo=blender&logoColor=white&color=orange)](https://www.blender.org/download/)
[![Unreal](https://img.shields.io/badge/Unreal-5.8-blue?logo=unreal-engine&logoColor=white&color=white)](https://www.unrealengine.com/en-US/download)
[![Release](https://img.shields.io/github/release/h4lfheart/FortnitePorting)](../../releases/latest)
[![Downloads](https://img.shields.io/github/downloads/h4lfheart/FortnitePorting/total?color=green)](../../releases)

<img alt="Fortnite Porting" src=".github/cover.png" />

</div>

## Requirements

- Windows x64
- A local Fortnite installation or wifi strong enough for On-Demand mode
- [Blender 4.2+](https://www.blender.org/download/) and/or [Unreal Engine 5.8+](https://www.unrealengine.com/en-US/download) for live import

Blender and Unreal Engine are only required when exporting directly to those applications. Assets can also be exported to a folder.

> [!NOTE]
> Community-maintained forks are available for other platforms: [FortnitePortingMac](https://github.com/skythumbnails/FortnitePortingMac) and [FortnitePorting-linux](https://github.com/fclivaz42/FortnitePorting-linux). These are not officially supported by this repository.


## Automated preview builds

Every pull request targeting `main` runs a Windows x64 restore/build/publish validation. Every successful push to `main` (and a manual run on `main`) produces a self-contained Windows x64 ZIP, a SHA-256 checksum, and a GitHub **Prerelease**.

- [Latest preview prerelease](../../releases)
- [Build history](../../actions/workflows/build-commit.yml)

The release contains the application only. Fortnite content is read from the user's configured local installation at runtime and is never bundled into CI artifacts or releases.

## Installation

Download the latest release from [GitHub Releases](../../releases/latest).

> [!IMPORTANT]
> Direct export to **Blender** and **Unreal Engine** requires their respective companion plugins. Install and manage them from the **Plugin** Tab inside Fortnite Porting.

## Quick Start

1. Download and launch `FortnitePorting.exe`.
2. Complete the initial setup using **Latest Installed**, **On-Demand**, or a **Custom** installation.
3. If exporting to Blender or Unreal Engine, install the appropriate companion plugin from the **Plugin** Tab.
4. Open the **Assets** Tab, select an item, choose an export target, and export.

## Export Targets

| Target | Details |
| --- | --- |
| **Blender** | Live import through the Fortnite Porting Blender extension |
| **Unreal Engine** | Live import through the Fortnite Porting and UEFormat plugins |
| **Assets Folder** | Offline export to the default Fortnite Porting assets directory while maintaining folder structure |
| **Custom Folder** | Offline export to a directory of your choice without maintaining folder structure |

---

## Building from Source

Fortnite Porting requires the [.NET SDK](https://dotnet.microsoft.com/download) and currently targets Windows x64.

Clone the repository with its submodules:

```sh
git clone https://github.com/h4lfheart/FortnitePorting --recursive
```

From the repository root, publish a self-contained build:

```sh
dotnet publish FortnitePorting -c Release --self-contained -r win-x64 -o "./Release" -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:IncludeNativeLibrariesForSelfExtract=true
```

## Links

- [Website](https://fortniteporting.app)
- [Discord](https://discord.gg/fortniteporting)
- [GitHub](https://github.com/h4lfheart/FortnitePorting)
- [X / Twitter](https://twitter.com/FortnitePorting)
- [Support on Ko-fi](https://ko-fi.com/h4lfheart)

## License

Fortnite Porting is distributed under the [GNU General Public License v3.0](LICENSE).

Fortnite Porting is an independent project and is not affiliated with, endorsed by, or sponsored by Epic Games. Fortnite and related marks are trademarks of Epic Games. You are responsible for ensuring that your use of exported assets complies with applicable licenses and terms.

---

## Contributors

- [Chippy](https://github.com/Bmarquez1997) - Material system and export feature development.
- [Ghost](https://github.com/GhostScissors) - RADA and BINKA audio decoders and asset deserialization fixes.
- [Asval](https://github.com/4sval) - Inspiration for Fortnite Porting and a primary contributor to [CUE4Parse](https://github.com/FabianFG/CUE4Parse).
- [GMatrix](https://github.com/GMatrixGames) - AES key and mapping infrastructure through UEDB.
- [Marcel](https://github.com/Ka1serM) - Unreal Engine and UEFormat plugins, world export features, and project inspiration.
- [MountainFlash](https://github.com/MinshuG) - Inspiration for the project's early automation.
- [RedHaze](https://github.com/RedHaze) - Pose Asset processing and UEFormat pose export groundwork.

Thank you to everyone who has contributed to Fortnite Porting throughout its development!!
