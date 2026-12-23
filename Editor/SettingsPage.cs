using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace NowEditing
{
    /// <summary>
    /// The Preferences > Now Editing page: the same settings as the Tools > Now Editing menu, plus the idle
    /// time, the connection state and a preview of the two lines shown in Discord.
    /// Everything here is stored per user in EditorPrefs, so the page is under Preferences, not Project Settings.
    /// </summary>
    internal static class SettingsPage
    {
        public const string Path = "Preferences/Now Editing";

        private const float LabelWidth = 250f;

        private static readonly string[] Languages = { "English", "한국어" };

        private static readonly GUIContent EnabledLabel = new GUIContent(
            "Show Activity on Discord",
            "While this is on, your Discord account shows what you are doing in the Unity editor. Applies to all your projects.");
        private static readonly GUIContent LanguageLabel = new GUIContent(
            "Status Language",
            "Language of the text shown in Discord.");
        private static readonly GUIContent IdleLabel = new GUIContent(
            "Show Idle",
            "Show \"Idle\" in place of \"Editing\" when there has been no keyboard or mouse input for a while. Windows only.");
        private static readonly GUIContent IdleMinutesLabel = new GUIContent(
            "Idle After (Minutes)",
            "Minutes without keyboard or mouse input before \"Idle\" is shown.");
        private static readonly GUIContent LogLabel = new GUIContent(
            "Log to Console",
            "Write connection notes and sent states to the Console.");
        private static readonly GUIContent OffHereLabel = new GUIContent(
            "Off for This Project",
            "Show nothing while this project is open, whatever the setting above.");
        private static readonly GUIContent HideNamesLabel = new GUIContent(
            "Hide Project and Scene Names",
            "Show only the state and the Unity version for this project.");

        [SettingsProvider]
        private static SettingsProvider Create ()
        {
            var provider = new SettingsProvider(Path, SettingsScope.User)
            {
                label = "Now Editing",
                guiHandler = Draw,
                keywords = new HashSet<string>(new[] { "Discord", "Activity", "Presence", "Status", "Idle", "Language" })
            };
            provider.inspectorUpdateHandler = provider.Repaint; // keeps the state and the preview current
            return provider;
        }

        private static void Draw (string search)
        {
            var labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = LabelWidth;
            EditorGUILayout.Space();

            EditorPresence.Enabled = EditorGUILayout.Toggle(EnabledLabel, EditorPresence.Enabled);
            EditorPresence.Korean = EditorGUILayout.Popup(LanguageLabel, EditorPresence.Korean ? 1 : 0, Languages) == 1;
            EditorPresence.IdleEnabled = EditorGUILayout.Toggle(IdleLabel, EditorPresence.IdleEnabled);
            using (new EditorGUI.DisabledScope(!EditorPresence.IdleEnabled))
            {
                EditorGUI.indentLevel++;
                EditorPresence.IdleMinutes = EditorGUILayout.IntSlider(
                    IdleMinutesLabel, EditorPresence.IdleMinutes, EditorPresence.MinIdleMinutes, EditorPresence.MaxIdleMinutes);
                EditorGUI.indentLevel--;
            }
            EditorPresence.LogToConsole = EditorGUILayout.Toggle(LogLabel, EditorPresence.LogToConsole);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("This Project", EditorStyles.boldLabel);
            EditorPresence.OffForThisProject = EditorGUILayout.Toggle(OffHereLabel, EditorPresence.OffForThisProject);
            EditorPresence.HideNames = EditorGUILayout.Toggle(HideNamesLabel, EditorPresence.HideNames);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Connection", EditorPresence.ConnectionText());
            EditorGUILayout.LabelField("Application ID", EditorPresence.IdSourceText());

            string details, state;
            EditorPresence.Preview(out details, out state);
            var sending = EditorPresence.Connected;
            EditorGUILayout.LabelField(sending ? "Shown in Discord" : "Preview (not shown now)", details);
            EditorGUILayout.LabelField(" ", state);

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth + 2f);
                if (GUILayout.Button("Reconnect", GUILayout.Width(120f))) EditorPresence.ReconnectNow();
                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "To appear under your own application name and icon, put its Application ID in " +
                EditorPresence.ProjectIdFile + " and press Reconnect.",
                MessageType.None);

            EditorGUIUtility.labelWidth = labelWidth;
        }
    }
}
