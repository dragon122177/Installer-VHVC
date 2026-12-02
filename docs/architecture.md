# Architecture and release gates

## Independent distribution

Brand: VCVH. Repository: Installer-VHVC. The Creator Builder is a local authoring utility; its inputs are public exports, not private editing projects. The public installer is collection-specific, offline, disposable and does not launch or modify a running game process. The user can delete the installer after use. Local backups and receipts remain independently.

A single shared installer runtime should be packaged separately for Windows x64 and Linux x64 / Steam Deck. The planned GUI is Avalonia; no GUI dependency has been selected or added yet. Target Windows 10/11 and modern Linux first, with older Windows explicitly unsupported until tested. Do not ship third-party editor code, databases or assets. Keep dependency notices separate from collection credits.

## Package format v1

ZIP with root manifest.json, final overframes/{cardId}.png, animations/{prefix}/{bundleId}, optional branding/cover, branding/icon and README. Manifest stores identifiers, payload sizes and SHA-256 hashes. It describes one collection and its component defaults. It is not an installer, a signed package or a substitute for validation. Source files are copied unchanged. The original archive README and edit layers are not copied. A new README is optional and should be viewable at completion; critical warnings appear before install.

Only the known .overframes v1 final-canvas layout and a candidate animation ZIP layout are implemented. Actual public animation exports must be checked; raw overframe ZIPs without the manifest are not yet supported. Unknown layouts, layer-only imports and overlapping bundle IDs fail rather than guessing. PNG header checks are not a substitute for full image decoding. No executable output or live asset writes yet.

## Live installation release blockers

1. Obtain representative public exports and synthetic/authorized game fixtures. Verify all art IDs, alternate artworks and bundle mappings. Region is metadata only until TCG/OCG behavior is empirically verified.
2. Implement independent Steam library and player folder discovery, Windows and Proton/Linux paths; require an explicit selection for ambiguous accounts. Validate game path; refuse live writes while game is open.
3. Select and review licensed Unity AssetBundle read/write dependencies. Find the live registration asset dynamically. Parse and merge only selected entries. Never replace a shared gate with a packaged copy; preserve unrelated and official registrations and verify the result.
4. Classify animation bundle changes: separate dedicated assets from shared or overlapping records. Refuse unverified shared replacements. Never modify animations if unchecked.
5. Preflight conflicts with existing art/animation assets, ask before replacement, snapshot immediate previous bytes, stage updates, validate outputs, journal and rollback on failure. Refuse concurrent changes. Store receipts outside game data and use conditional, per-asset restoration to avoid deleting someone else's newer mod.
6. Do not directly edit AmidoriA user.db. Confirm its current version can discover installed gate entries on scan, including when installed after VCVH. Internal editor layers, history and repair after patch are distinct from detection; test them separately. See upstream public reference: https://github.com/AmidoriA/master-duel-modding
7. Create Builder GUI with public archive import, region and variant, cover/icon, README editor, component options and reusable branding profile. Public wizard shows Welcome / Components (only if optional) / Preflight / Install / Finish. No unrelated mod manager.
8. Generate platform-specific self-contained packages, run test matrix, and document exact supported OS versions. Verify the source and dependency licenses, and game/platform policies before release.

## Test matrix (required before release)

Clean game; existing unrelated overframes; same-card conflict; install A then B; inverse order; skip animations; shared animation conflict; interruption and recovery; game patch; reinstall; future installation of third-party editor; subsequent third-party mod install; conditional uninstall; TCG/OCG; Windows; Linux/Proton; Steam Deck; paths with Unicode and spaces; multiple Steam libraries and accounts.

No private art, game resources or real player data in repository fixtures.
