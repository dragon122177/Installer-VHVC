# VCVH Installer

Independent collection packaging and installation project for VCVH mods for Yu-Gi-Oh! Master Duel.

**Status: v0.1.0 development foundation — not a game installer yet.** The current milestone is deliberately read-only with respect to the game.

## Product architecture

- **Creator Builder:** import public .overframes and animation ZIP exports, set collection title, version, SFW/NSFW, TCG/OCG targeting, optional animation defaults, cover, icon and README; generate one self-contained installer per collection.
- **Collection Installer:** a disposable, offline wizard (Next / Next / Install / Finish), not a mod editor or a resident manager. Windows x64 and Linux x64 / Steam Deck are target platforms; platform support is not yet verified.
- **Shared core:** archive validation, content manifest, game-path discovery, preflight, transactional writes, backups and independent receipts.

The first implementation is a .NET 8 command-line package builder and archive validator. GUI and executable generation are future milestones. No artwork, third-party editor code, databases or game assets are included in this repository. The project is not affiliated with Konami or AmidoriA.

## Development

Requires the .NET 8 SDK. From the repository root:

    dotnet build src/VCVH.Builder
    dotnet run --project tests/VCVH.Tests
    dotnet run --project src/VCVH.Builder -- inspect overframes ./collection.overframes
    dotnet run --project src/VCVH.Builder -- inspect animations ./animations.zip
    dotnet run --project src/VCVH.Builder -- build ./collection.json ./collection.vcvh.zip

See [configuration example](examples/collection.json) and [design and release gates](docs/architecture.md).

The builder's output is an intermediate collection archive, **not an executable installer**. It never writes to Master Duel. It does not edit images, use private authoring files or copy old READMEs into game directories.

## Compatibility

The planned installer must resolve and merge the current game's overframe registration data without deleting unrelated entries, and identify targets using actual card/art identifiers. External overframe detection in AmidoriA's tool is a compatibility goal, not a guarantee of its internal history, editable layers or post-patch recovery. No writes to its user.db are planned.

Master Duel is a third-party game; use of mods is subject to its applicable rules. Test only on backed-up local files.
