# Changelog

All notable user-facing changes to **ApiKeyVault** are documented in this file.

## [Unreleased]

## [0.1.3] - 2026-11-29

### Added
- **Vault Access Management UI:** Added a **Vault Access** modal in the desktop app to view vault credentials, rename the current device, remove other enrolled devices (with confirmation and automatic vault-key rotation), change the master passphrase, and replace the recovery code.

### Fixed
- **Edit Key Provider Segment:** Editing the provider portion of a key address in the Edit Key dialog now updates and persists the provider cleanly instead of keeping the original provider.
- **Current Device Recognition & Rename Safety:** Recognizes the current enrolled device even when unlocked via passphrase, prevents removing the active device, and rejects empty or duplicate device names.

### Changed
- **Documentation Preview:** Updated the desktop dashboard preview screenshot in `README.md`.

## [0.1.2] - 2026-11-28

### Added
- **Device Enrollment on Passphrase Unlock:** Added a *"Remember this device (unlock automatically next time)"* option (enabled by default) and enrollment status notices on the Lock Screen so synced or existing vaults unlocked with a passphrase auto-unlock on subsequent launches.

### Security
- **Clear Device Key on Explicit Lock:** Locking the vault now removes the local device credential from Windows Credential Manager so reopening requires your master passphrase (or recovery code), while closing without locking preserves automatic startup unlock.

### Fixed
- **Clean Re-enrollment & Startup Error Reporting:** Re-enrolling the same machine replaces its prior lockbox instead of creating duplicate device entries, and startup device-unlock errors (such as tampering or rollback) are surfaced on the Lock Screen instead of failing silently.

## [0.1.1] - 2026-11-27

### Added
- **Masked Secret Ends Preview:** Displays the first 2 and last 2 characters (`ab••••••••yz`) in the key inspector when a secret is at least 12 characters long (≥ 8 hidden characters in between), while fully masking shorter secrets.
- **Hold-to-Peek Control:** Added a `Peek` button next to the 10-second reveal toggle that shows the full secret only while held down and immediately obscures it on release.
- **Wide-View Secret Column:** Automatically shows a `SECRET` preview column in the key table when the list pane is wide enough (≥ 660 px).
- **App Version Badges:** Displays the build version (`vX.Y.Z`) on the Lock Screen and in the bottom Status Strip.

### Changed
- **Tag-Driven Versioning:** Standardized on tag-driven SemVer (`vX.Y.Z`) with a `-dev` local build suffix (`0.1.1-dev`) and shared version formatting across the CLI and desktop UI.

## [0.1.0] - 2026-11-10

### Added
- Initial release of ApiKeyVault desktop UI (Avalonia) and `akv` CLI (`Spectre.Console`)
- XChaCha20-Poly1305 encrypted vault format with Argon2id passphrase derivation, device-bound lockboxes, recovery codes, and conflict merging
- Automated cross-platform builds (`win-x64`, `win-arm64`, and `portable`)
