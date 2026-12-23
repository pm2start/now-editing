# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0] - 2026-12-24

### Added

- Shows the editor's state (editing, play mode, paused, compiling scripts, building), the project and scene names, and elapsed time as a Discord activity.
- Menu under `Tools > Now Editing`: Enabled, Hide Project and Scene Names (This Project), Status Language, Log to Console, Reconnect, Show Status.
- Status text in English or Korean.
- A per-project Application ID file (`ProjectSettings/NowEditingAppId.txt`) to appear under a different name.
- A `SessionState` key (`NowEditing.Yield`) that lets a game publish its own activity in play mode.
- Reconnects by itself when Discord restarts or stops answering.
