# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Prefab mode is shown as its own state, with the prefab's name ("Editing Prefab · Enemy").
- "Idle" after five minutes without keyboard or mouse input while editing.
- The platform of a player build ("Building for Windows").
- A settings page under `Preferences > Now Editing`, with the connection state and a preview of the two lines shown in Discord. `Tools > Now Editing > Settings...` opens it.
- "Off for This Project", to show nothing while a particular project is open.
- "Show Idle" and the idle time (1 to 120 minutes) can be set on the settings page.

### Fixed

- The building state was never sent, because the editor does not update while it builds. It is now sent when the build starts.

## [0.1.0] - 2026-12-24

### Added

- Shows the editor's state (editing, play mode, paused, compiling scripts, building), the project and scene names, and elapsed time as a Discord activity.
- Menu under `Tools > Now Editing`: Enabled, Hide Project and Scene Names (This Project), Status Language, Log to Console, Reconnect, Show Status.
- Status text in English or Korean.
- A per-project Application ID file (`ProjectSettings/NowEditingAppId.txt`) to appear under a different name.
- A `SessionState` key (`NowEditing.Yield`) that lets a game publish its own activity in play mode.
- Reconnects by itself when Discord restarts or stops answering.
