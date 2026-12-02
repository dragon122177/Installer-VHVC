# VCVH Installer

Independent collection packaging and installation project for VCVH mods for Yu-Gi-Oh! Master Duel.

**Status: v0.4.0 Visual Creator Builder — not a game installer yet.** The current milestone is deliberately read-only with respect to the game.

## Product architecture

- **Creator Builder:** import public .overframes and animation ZIP exports, set collection title, version, SFW/NSFW, TCG/OCG targeting, optional animation defaults, cover, icon and README; generate one self-contained installer per collection.
- **Collection Installer:** a disposable, offline wizard (Next / Next / Install / Finish), not a mod editor or a resident manager. Windows x64 and Linux x64 / Steam Deck are target platforms; platform support is not yet verified.
- **Shared core:** archive validation, content manifest, game-path discovery, preflight, transactional writes, backups and independent receipts.

The current implementation is a .NET 8 command-line package builder, archive validator, Steam discovery and read-only preflight tool. The Avalonia Creator window now provides visual collection authoring, file selection, artwork/animation/cosmetic categories, per-component defaults, cover preview, icon import, README editing, and dynamic public wizard preview. It generates an intermediate collection package without hand-editing JSON. Cosmetic ZIPs require the 0000 UnityFS layout; actual mappings remain unverified. Languages are metadata (translations are not yet implemented). The Creator can publish an embedded, standalone development preview for selected Windows/Linux platforms from its source checkout with the .NET SDK. It does not install any files. No artwork, third-party editor code, databases or game assets are included in this repository. The project is not affiliated with Konami or AmidoriA.

After generating a collection package, use Generate preview executable to create a standalone wizard preview. It embeds that package, has no Git updater, shows only populated categories, and cannot install. Windows ICO can be embedded; PNG icon remains package branding. The Linux output is a native executable, not an AppImage. Keep the source checkout for local publishing.

See [visual Builder documentation](docs/visual-builder.md).

## Windows quick start

Double-click [Start-VCVH.bat](Start-VCVH.bat) in a cloned or downloaded source checkout (.NET 8 SDK required).
[Build-VCVH.bat](Build-VCVH.bat) runs the checks and publishes a self-contained Windows x64 Creator executable to artifacts/creator-win-x64/VCVH.Creator.exe. Linux source launcher: sh start-vcvh.sh.
The CI workflow publishes Windows/Linux Creator artifacts only after builds and tests succeed. Check [Actions](https://github.com/dragon122177/Installer-VHVC/actions) for actual results. No compiled executable is committed.

The transaction engine is enabled only in newly created synthetic test workspaces. It stages files and verifies hashes, backs up prior bytes, journals changes, conditionally rolls back and refuses conflicting later edits. A logical additive registration merge is available, but it is not a game binary codec. Live game writes remain blocked until the UnityFS and registration adapters are validated. See [safe engine notes](docs/safe-installation.md).

## Development

Requires the .NET 8 SDK. From the repository root:

    dotnet build src/VCVH.Builder
    dotnet run --project tests/VCVH.Tests
    dotnet run --project src/VCVH.Builder -- inspect overframes ./collection.overframes
    dotnet run --project src/VCVH.Builder -- inspect animations ./animations.zip
    dotnet run --project src/VCVH.Builder -- build ./collection.json ./collection.vcvh.zip

    dotnet run --project src/VCVH.Builder -- discover
    dotnet run --project src/VCVH.Builder -- preflight ./collection.vcvh.zip "<LocalData player folder>"
    
Preflight checks payload hashes (including unchecked animations), reports destination availability and identical animation bytes, and refuses to claim install readiness. Discovery targets standard Steam paths and secondary libraries via appmanifest 1449850. Multiple profiles are listed, never selected automatically. No live game writes are implemented. Existing different bytes are not proof of a mod.

See [configuration example](examples/collection.json) and [design and release gates](docs/architecture.md).

The builder's output is an intermediate collection archive, **not an executable installer**. It never writes to Master Duel. It does not edit images, use private authoring files or copy old READMEs into game directories.

## Creator desktop and source updates

Clone this repository using Git, install the .NET 8 SDK, and run from its root:

    dotnet run --project src/VCVH.Creator

Use the refresh icon / Check GitHub button, then Update from Git if offered. Alternatively:

    dotnet run --project src/VCVH.Builder -- git-update check
    dotnet run --project src/VCVH.Builder -- git-update apply

The updater operates on a clean main source checkout of this exact repository. It only fast-forwards, refuses local edits or divergent history, and protects ignored files from being overwritten by merge. It never force-resets, changes the game, replaces a running binary or executes newly downloaded code automatically. After updating, close and relaunch via dotnet run to rebuild. Downloaded ZIP copies and standalone binaries are not currently supported by the updater. No update networking will be included in the public collection installer.

Keep collection inputs, custom settings and outputs outside the Git checkout as an additional safeguard. See [update notes](docs/git-updates.md).

## Compatibility

The planned installer must resolve and merge the current game's overframe registration data without deleting unrelated entries, and identify targets using actual card/art identifiers. External overframe detection in AmidoriA's tool is a compatibility goal, not a guarantee of its internal history, editable layers or post-patch recovery. No writes to its user.db are planned.

Master Duel is a third-party game; use of mods is subject to its applicable rules. Test only on backed-up local files.
