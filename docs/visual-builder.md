# Visual Builder v0.4.0

Use Start-VCVH.bat or the Creator project. Enter collection name, version, edition and region. Choose a cover, icon, optional README and any nonempty category. Each selected category can be required, optional-on or optional-off. Empty categories never appear in preview or exported component list.

Build outputs a formatVersion 2 intermediate ZIP with component modes, original payload hashes, cosmetics, branding, languages and platforms. Legacy CLI configuration fields still work; preflight reads v1 and v2. Cosmetic ZIPs must use 0000/<prefix>/<bundle> UnityFS layout; actual game mappings remain unverified. Duplicate bundle IDs across categories are rejected.

After packaging, Generate preview executable calls the local .NET SDK to publish a new standalone preview per target with an embedded collection archive, custom ICO on Windows when provided, and no Git updater. It has Welcome / Select components (only when optional) / Review / Finish, required/default choices, cover and README. It never writes to the game and explicitly says DEVELOPMENT PREVIEW. No install button. Linux is a native binary, not AppImage. PNG icon is stored but not converted to ICO. Language choices are metadata only. The current source checkout is required for publication; output is in a unique directory with build logs. No binaries are committed. Use the latest generated package; edits in the Builder do not alter previously generated packages.

Preflight remains read-only and optional card/cosmetic selections are preview-only. Actual live AssetBundle modifications, gate codec, region mapping, translations, real cosmetic fixtures and OS validation remain release blockers. No compilation or publish success is asserted until tested.
