# Creator updates v0.2.1

The Creator desktop preview (Avalonia 11.3.12) includes Check GitHub and Update from Git buttons. The CLI uses the same independent core. Requires a local clone, Git and .NET 8. Check reads the remote main SHA from the fixed repository; differing SHA does not mean the remote is necessarily ahead. Apply validates origin and branch, refuses local changes and in-progress operations, fetches only main, verifies ancestry, rechecks local HEAD and cleanliness, then fast-forwards without overwriting ignored files. No automatic build or execution. Git and the operating system remain responsible for working tree updates; this is not a transactional binary updater. Keep backups and do not run other Git operations concurrently.

A future binary updater will need published artifacts, integrity/signature verification, version comparison, atomic staging, external restart helper and rollback. Public collection installers are offline and have no Git updater. No installation writes enabled.

Desktop build added to Windows/Linux CI; no claim of actual OS execution until confirmed. Third-party UI dependency: Avalonia (MIT; see https://github.com/AvaloniaUI/Avalonia/blob/master/LICENSE.md and package notices before distribution).
