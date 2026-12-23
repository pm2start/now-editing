using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NowEditing
{
    /// <summary>
    /// Shows the Unity editor's state as a Discord activity while the editor is open
    /// ("Editing · GameScene", the project name, elapsed time).
    ///
    /// - Starts by itself when the editor opens a project (<see cref="InitializeOnLoadAttribute"/>). On a script
    ///   reload it disconnects and connects again. The start of the elapsed time is kept in SessionState, so the
    ///   timer does not restart.
    /// - <see cref="DiscordIpc"/> sends on a worker thread. The editor does not stall when Discord is not running;
    ///   the connection is retried every 20 seconds. Nothing is logged to the console by default.
    /// - Settings live in EditorPrefs: per user of the machine, never in the project repository. It is off until
    ///   the user turns it on. "Enabled", the status language and logging apply to all of that user's projects;
    ///   hiding names is per project. Menu: Tools/Now Editing
    /// - The name shown in Discord is the name of the application the Application ID belongs to.
    ///   See <see cref="LoadClientId"/> for where the ID is read from.
    /// - A game that publishes its own activity in play mode can ask this to step aside with
    ///   <see cref="YieldSessionKey"/>.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorPresence
    {
        /// <summary>
        /// Application ID to use for this project only, to appear under a different name. One line of digits;
        /// lines starting with '#' are comments. Relative to the project folder. Optional.
        /// </summary>
        public const string ProjectIdFile = "ProjectSettings/NowEditingAppId.txt";

        /// <summary>
        /// ID of the Discord application made for the editor, used when the file above is absent. Discord shows
        /// that application's name ("Unity") as the activity name. An Application ID is not a secret.
        /// </summary>
        private const string BuiltInId = "1585310971457572926";

        /// <summary>
        /// Used only when neither of the above exists: if the project keeps the ID its game uses for its own
        /// Discord activity in this file, connect with that ID (the editor then appears under the game's name).
        /// </summary>
        public const string GameIdFile = "Assets/StreamingAssets/discord_appid.txt";

        /// <summary>
        /// While the game publishes its own activity in play mode, <c>SessionState.SetBool(this key, true)</c>
        /// makes the editor presence disconnect and wait, so that two connections in one process do not overwrite
        /// each other. The game goes first because checking the text players will see matters more. This package
        /// erases the key when play mode ends. SessionState belongs to UnityEditor, so game code can set it
        /// without referencing this package.
        /// </summary>
        public const string YieldSessionKey = "NowEditing.Yield";

        /// <summary>
        /// Whether it is on for a user who has never touched the setting. Turning it on shows the activity on
        /// that user's real Discord account, so it stays off until they choose.
        /// </summary>
        private const bool DefaultEnabled = false;

        private const string MenuRoot = "Tools/Now Editing/";
        private const string MenuEnabled = MenuRoot + "Enabled";
        private const string MenuHideNames = MenuRoot + "Hide Project and Scene Names (This Project)";
        private const string MenuLanguageEnglish = MenuRoot + "Status Language/English";
        private const string MenuLanguageKorean = MenuRoot + "Status Language/한국어";
        private const string MenuLog = MenuRoot + "Log to Console";
        private const string MenuReconnect = MenuRoot + "Reconnect";
        private const string MenuStatus = MenuRoot + "Show Status";

        private const string PrefEnabled = "NowEditing.Enabled";
        private const string PrefHideNames = "NowEditing.HideNames."; // followed by a per-project hash
        private const string PrefLanguage = "NowEditing.Language";
        private const string PrefLog = "NowEditing.Log";
        private const string SessionStart = "NowEditing.Start";

        private const string LanguageEnglish = "en";
        private const string LanguageKorean = "ko";

        private const double CheckInterval = 1.0;
        private const int KeepAliveSeconds = 30;
        private const int MaxLine = 128; // longest line Discord accepts

        private static readonly int ProcessId = System.Diagnostics.Process.GetCurrentProcess().Id;
        private static readonly string ProjectRoot = Path.GetDirectoryName(Application.dataPath);
        private static readonly string ProjectName = Path.GetFileName(ProjectRoot);
        private static readonly string HideNamesKey = PrefHideNames + StableHash(Application.dataPath);

        private static bool enabled;
        private static bool hideNames;
        private static bool logToConsole;
        private static string language;   // language of the text sent to Discord

        private static DiscordIpc ipc;
        private static string idSource;   // where the ID was read from
        private static bool idMissing;    // idle because no ID was found; cleared by "Reconnect" or "Enabled"
        private static double nextCheck;
        private static string sentDetails, sentState;
        private static volatile string lastNote;

        static EditorPresence ()
        {
            // Does not run in command-line builds or in asset import worker processes.
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;

            enabled = EditorPrefs.GetBool(PrefEnabled, DefaultEnabled);
            hideNames = EditorPrefs.GetBool(HideNamesKey, false);
            logToConsole = EditorPrefs.GetBool(PrefLog, false);
            language = EditorPrefs.GetString(PrefLanguage, LanguageEnglish);

            // A script reload takes the worker thread and the pipe with it. Disconnect cleanly before it,
            // and connect again afterwards.
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
            EditorApplication.update += Tick;
        }

        /// <summary>Whether it is connected to Discord right now (for diagnostics).</summary>
        public static bool Connected { get { return ipc != null && ipc.Connected; } }

        /// <summary>The two lines last handed over for sending (for diagnostics). Null while not sending.</summary>
        public static string Current { get { return ipc == null ? null : sentDetails + " / " + sentState; } }

        // ------------------------------------------------------------------
        // Running
        // ------------------------------------------------------------------

        private static void Tick ()
        {
            var now = EditorApplication.timeSinceStartup;
            if (now < nextCheck) return;
            nextCheck = now + CheckInterval;
            Refresh();
        }

        private static void HandlePlayModeChanged (PlayModeStateChange change)
        {
            // Keeps the editor presence from staying idle if play mode ends before the game erases the key.
            if (change == PlayModeStateChange.EnteredEditMode) SessionState.EraseBool(YieldSessionKey);
            Refresh();
        }

        private static void Refresh ()
        {
            if (!enabled || YieldsToGame())
            {
                Stop();
                return;
            }
            if (ipc == null && !Connect()) return;

            var status = StatusText();
            var scene = SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(scene)) scene = Phrase("Untitled", "새 장면");
            var unity = "Unity " + Application.unityVersion;
            sentDetails = Clip(hideNames ? status : status + " · " + scene);
            sentState = Clip(hideNames ? unity : ProjectName + " · " + unity);
            ipc.Set(sentDetails, sentState, StartTime());
        }

        private static bool YieldsToGame ()
        {
            return EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetBool(YieldSessionKey, false);
        }

        private static bool Connect ()
        {
            if (idMissing) return false;
            var id = LoadClientId(out idSource);
            if (id == null)
            {
                idMissing = true;
                Note("[Discord] No Application ID found (" + ProjectIdFile + ", the built-in ID, " + GameIdFile + "). Editor presence is idle.");
                return false;
            }
            ipc = new DiscordIpc(id, ProcessId, Note, KeepAliveSeconds);
            return true;
        }

        private static void Stop ()
        {
            if (ipc == null) return;
            ipc.Dispose(); // Discord clears the activity when the connection closes
            ipc = null;
        }

        private static string StatusText ()
        {
            if (BuildPipeline.isBuildingPlayer) return Phrase("Building", "빌드 중");
            if (EditorApplication.isCompiling) return Phrase("Compiling Scripts", "스크립트 컴파일 중");
            if (EditorApplication.isPlaying)
                return EditorApplication.isPaused ? Phrase("Play Mode (Paused)", "플레이 모드 (일시 정지)") : Phrase("Play Mode", "플레이 모드");
            return Phrase("Editing", "편집 중");
        }

        /// <summary>Picks the text for the status language. Only text sent to Discord is translated.</summary>
        private static string Phrase (string english, string korean)
        {
            return language == LanguageKorean ? korean : english;
        }

        /// <summary>
        /// Start of the elapsed time = when the editor was opened (Unix seconds). Once decided it is kept in
        /// SessionState, so a script reload uses the same value (SessionState is cleared when the editor quits).
        /// </summary>
        private static long StartTime ()
        {
            long start;
            if (long.TryParse(SessionState.GetString(SessionStart, ""), out start) && start > 0) return start;
            start = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (long)EditorApplication.timeSinceStartup;
            SessionState.SetString(SessionStart, start.ToString());
            return start;
        }

        private static string Clip (string line)
        {
            return line.Length <= MaxLine ? line : line.Substring(0, MaxLine - 1) + "…";
        }

        /// <summary>
        /// The ID is read from, in order: this project's <see cref="ProjectIdFile"/>, <see cref="BuiltInId"/>,
        /// then the game's <see cref="GameIdFile"/>.
        /// </summary>
        private static string LoadClientId (out string source)
        {
            var id = ReadId(Path.Combine(ProjectRoot, ProjectIdFile));
            if (id != null)
            {
                source = ProjectIdFile;
                return id;
            }
            if (BuiltInId.Length > 0)
            {
                source = "built-in ID";
                return BuiltInId;
            }
            id = ReadId(Path.Combine(ProjectRoot, GameIdFile));
            source = id != null ? GameIdFile : null;
            return id;
        }

        private static string ReadId (string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim().Trim('\uFEFF');
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (line.Length < 10 || line.Length > 24) return null;
                    foreach (var c in line)
                        if (c < '0' || c > '9') return null;
                    return line;
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// A hash that gives the same value on every run (FNV-1a). Used to put the project path into an
        /// EditorPrefs key.
        /// </summary>
        private static string StableHash (string text)
        {
            var hash = 2166136261u;
            foreach (var c in text)
            {
                hash ^= c;
                hash *= 16777619u;
            }
            return hash.ToString("x8");
        }

        // Also called from the DiscordIpc worker thread.
        private static void Note (string message)
        {
            message = message.Replace("[Discord] ", "[Now Editing] ");
            lastNote = message;
            if (logToConsole) Debug.Log(message);
        }

        // ------------------------------------------------------------------
        // Menu
        // ------------------------------------------------------------------

        [MenuItem(MenuEnabled, false, 0)]
        private static void ToggleEnabled ()
        {
            enabled = !enabled;
            EditorPrefs.SetBool(PrefEnabled, enabled);
            idMissing = false;
            Refresh();
            Debug.Log("[Now Editing] " + (enabled ? "Enabled. The editor's state is now shown on your Discord account." : "Disabled."));
        }

        [MenuItem(MenuEnabled, true)]
        private static bool ValidateEnabled ()
        {
            Menu.SetChecked(MenuEnabled, enabled);
            return true;
        }

        [MenuItem(MenuHideNames, false, 1)]
        private static void ToggleHideNames ()
        {
            hideNames = !hideNames;
            EditorPrefs.SetBool(HideNamesKey, hideNames);
            Refresh();
            Debug.Log("[Now Editing] Project and scene names of this project: " + (hideNames ? "hidden" : "shown"));
        }

        [MenuItem(MenuHideNames, true)]
        private static bool ValidateHideNames ()
        {
            Menu.SetChecked(MenuHideNames, hideNames);
            return true;
        }

        [MenuItem(MenuLanguageEnglish, false, 20)]
        private static void UseEnglish ()
        {
            SetLanguage(LanguageEnglish);
        }

        [MenuItem(MenuLanguageEnglish, true)]
        private static bool ValidateEnglish ()
        {
            Menu.SetChecked(MenuLanguageEnglish, language != LanguageKorean);
            return true;
        }

        [MenuItem(MenuLanguageKorean, false, 21)]
        private static void UseKorean ()
        {
            SetLanguage(LanguageKorean);
        }

        [MenuItem(MenuLanguageKorean, true)]
        private static bool ValidateKorean ()
        {
            Menu.SetChecked(MenuLanguageKorean, language == LanguageKorean);
            return true;
        }

        private static void SetLanguage (string code)
        {
            language = code;
            EditorPrefs.SetString(PrefLanguage, code);
            Refresh();
        }

        [MenuItem(MenuLog, false, 40)]
        private static void ToggleLog ()
        {
            logToConsole = !logToConsole;
            EditorPrefs.SetBool(PrefLog, logToConsole);
            Debug.Log("[Now Editing] Console logging: " + (logToConsole ? "on" : "off"));
        }

        [MenuItem(MenuLog, true)]
        private static bool ValidateLog ()
        {
            Menu.SetChecked(MenuLog, logToConsole);
            return true;
        }

        [MenuItem(MenuReconnect, false, 41)]
        private static void Reconnect ()
        {
            Stop();
            idMissing = false;
            Refresh();
            Debug.Log("[Now Editing] " + Describe());
        }

        [MenuItem(MenuStatus, false, 42)]
        private static void ShowStatus ()
        {
            Debug.Log("[Now Editing] " + Describe());
        }

        /// <summary>The current state in one line (for the "Show Status" menu and diagnostics).</summary>
        public static string Describe ()
        {
            if (!enabled) return "Off. Turn it on with " + MenuEnabled.Replace("/", " > ") + ".";
            if (YieldsToGame()) return "Waiting while the game publishes its own activity in play mode.";
            if (ipc == null) return idMissing ? "Idle: no Application ID found." : "Not started yet.";
            return (ipc.Connected ? "Connected" : "Not connected to the Discord client (retried every 20 seconds while it is not running)") +
                   ". ID: " + idSource + ". Sending: " + Current + ". Last note: " + (lastNote ?? "(none)");
        }
    }
}
