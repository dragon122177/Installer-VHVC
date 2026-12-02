# VCVH Installer

Collection packaging and deployment toolkit.

**Development preview · v0.4.6**

## Quick start

Clone the repository with Git and install the .NET 8 SDK.

- Windows: run `Start-VCVH.bat`.
- Linux: run `sh start-vcvh.sh`.
- Build a portable Creator: run `Build-VCVH.bat` (Windows).

The Creator is a visual collection authoring tool with branding, configurable components, a wizard preview and standalone preview publishing. Preview builds do not perform installation. A reusable thank-you message and optional locally saved profile link are embedded in the finish screen; imported notes are excluded by default.

## Updating

Click **Update from Git** inside the Creator. The explicit action fetches the official source, runs regression checks and publishes a separate application build before fast-forwarding a clean checkout and starts it with the current collection draft. The old window closes only after the replacement reports successful startup. The existing executable is not overwritten. Launch scripts reopen the last acknowledged build. Preview generation packages the current editor configuration directly. Git and the .NET 8 SDK are required; source ZIP downloads cannot self-update.

Keep your inputs and outputs outside the checkout. Local update artifacts are ignored by Git. No account credentials or collection data are uploaded by the updater.

The Creator includes a read-only deep bundle and serialized object inspection tool. Installation remains disabled.

## Development

    dotnet build src/VCVH.Creator
    dotnet run --project tests/VCVH.Tests

The project remains a development preview. Installation adapters, platform validation and release checks are incomplete. No production installation or compatibility guarantee is made.
