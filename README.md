# Now Editing

[한국어](README.ko.md)

Editor-only Unity package that shows your current Unity Editor activity on Discord Rich Presence. No need to manually register Unity in Discord.

```
Unity
Editing · SampleScene
MyProject · Unity 6000.0.59f2
14:12
```

- States: Editing, Editing Prefab, Idle, Play Mode, Play Mode (Paused), Compiling Scripts, Building for (platform)
- Shows project folder name, active scene name, and elapsed editor session time
- Zero dependencies (no SDK or native DLLs; writes directly to `discord-ipc-0`..`9`)
- Editor-only assembly, excluded from builds
- Windows only

## Install

In the Unity Package Manager, click `+` and choose one of the following:

- **Add package from git URL:** `https://github.com/pm2start/now-editing.git`
- **Add package from disk:** select `package.json` from a downloaded copy

You can also drop the folder straight into your project's `Packages/` directory.

### Off by default

Installing the package doesn't send anything to Discord on its own. Turn it on via `Tools > Now Editing > Enabled`.

Because Rich Presence shows your project and scene names on your actual Discord account, it's opt-in. The toggle is stored in `EditorPrefs` (per user on the machine, never committed to the repo), so adding this package to a team project won't enable it for anyone else. Once enabled, it stays on across all your projects on that machine until you turn it off.

## Menu (`Tools > Now Editing`)

| Item | Stored in (`EditorPrefs`) | Scope / Notes |
|---|---|---|
| `Enabled` | `NowEditing.Enabled` | All your projects. **Off by default** |
| `Off for This Project` | `NowEditing.Off.<path hash>` | This project only. Shows nothing while it is open |
| `Hide Project and Scene Names (This Project)` | `NowEditing.HideNames.<path hash>` | This project only. Sends status & Unity version only |
| `Status Language > English / 한국어` | `NowEditing.Language` | All your projects. Default: English |
| `Log to Console` | `NowEditing.Log` | All your projects. Off by default |
| `Reconnect` | - | Reconnects and reloads the Application ID |
| `Show Status` | - | Logs connection state, ID source, and current payload |
| `Settings...` | - | Opens `Preferences > Now Editing` (idle time, connection state, preview) |

For unannounced projects, turn on `Hide Project and Scene Names (This Project)` so only `Editing` and `Unity 6000.0.59f2` are sent.

`Status Language` only changes the status text sent to Discord (`Editing · SampleScene` / `편집 중 · SampleScene`). Editor menus and console logs stay in English.

## Custom App Name & Icon (Application ID)

The activity name and icon in Discord come from the Discord application tied to the Application ID. The package checks for an ID in this order:

1. `ProjectSettings/NowEditingAppId.txt` (single line of digits, `#` comments ignored) for per-project overrides. Optional.
2. Built-in ID (`BuiltInId` in `EditorPresence.cs`), which displays as `Unity`.
3. `Assets/StreamingAssets/discord_appid.txt` (fallback if neither of the above is present).

To show a different name or icon, create an app in the [Discord Developer Portal](https://discord.com/developers/applications), put its Application ID in `ProjectSettings/NowEditingAppId.txt`, and run `Tools > Now Editing > Reconnect`. Application IDs aren't secret.

## Yielding to Your Game in Play Mode

Two IPC connections from the same process overwrite each other. If your game publishes its own Discord Rich Presence while running in Play Mode, set this session flag so the editor presence steps aside:

```csharp
#if UNITY_EDITOR
UnityEditor.SessionState.SetBool("NowEditing.Yield", true);
#endif
```

Your game code doesn't need to reference this package. While the flag is set in Play Mode, Now Editing disconnects and waits; when Play Mode ends, it clears the flag and reconnects.

## Notes & Limitations

- Starts automatically on editor load (`[InitializeOnLoad]`), skipped in batch mode and asset import worker processes.
- Script compilation and domain reloads briefly drop and restore the connection. Elapsed time is stored in `SessionState`, so the timer doesn't reset.
- Pipe I/O runs on a background thread, so Unity never stalls when Discord isn't running. Retries every 20s while disconnected, pings every 30s while connected, and reconnects after a 30s response timeout.
- Tested on Unity 6000.0.59f2, Windows 11, and the Discord desktop client.
- Windows only for now (uses Windows named pipes; macOS and Linux aren't supported yet).
- Reconnecting several times within a few seconds can delay Discord's first response by 10+ seconds. `Show Status` reports `Not connected` until Discord replies (or retries after 30s), without freezing the editor.

## Files

- `Editor/EditorPresence.cs`: polls editor state every second, handles settings and menus
- `Editor/SettingsPage.cs`: the `Preferences > Now Editing` settings page
- `Editor/DiscordIpc.cs`: background-thread Discord IPC client (no `UnityEngine` dependency)
- `Editor/NowEditing.Editor.asmdef`: Editor-only assembly definition

## License

MIT. See [LICENSE.md](LICENSE.md).

## Trademarks

Now Editing is not sponsored by or affiliated with Unity Technologies or its affiliates. Unity is a trademark or registered trademark of Unity Technologies or its affiliates in the U.S. and elsewhere.

Now Editing is not affiliated with or endorsed by Discord Inc. Discord is a trademark of Discord Inc.
