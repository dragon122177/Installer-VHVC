# v0.2.0 preflight

Read-only. Discover standard Windows and Linux Steam roots (including Flatpak), secondary libraries, installed app manifest and non-default LocalData profiles. Linux / Steam Deck support is a target, not yet hardware-tested. Missing manifests and unusual library layouts require a manually selected player path.

Verify all package payload sizes and hashes, including optional animations even when unselected. Report expected target, missing file, shipped-only asset, existing asset requiring inspection, and byte-identical animations. Different existing bytes are not necessarily modified by a third party. Region remains informational; process detection is preliminary and not a sufficient concurrency guard for future writes.

CanInstall is always false. No game files, shared registrations or external tool databases are written. Future versions require Unity object inspection, correct gate merge, transactional backups and a tested concurrency guard. Synthetic fixtures contain no actual game files.
