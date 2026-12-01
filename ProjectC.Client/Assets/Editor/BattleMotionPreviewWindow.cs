using ProjectC.Client;
using UnityEditor;
using UnityEngine;

public sealed class BattleMotionPreviewWindow : EditorWindow
{
    private static readonly (string Label, string Cue)[] Motions =
    {
        ("Own draw", "Draw"), ("Opponent draw", "OpponentDraw"), ("Summon", "Summon"),
        ("Discard", "Discard"), ("Necromancy", "Necromancy"), ("Devour and summon", "Devour"),
        ("Manifest", "Manifest"), ("Direct raid", "DirectRaid"), ("Blocked raid", "BlockedRaid"),
        ("Spell activation", "Spell"), ("Triggered effect", "Effect"), ("Healing", "Heal"),
        ("Destruction", "Destroy"), ("Resource crest", "Resource"),
    };

    [MenuItem("ProjectC/UI/Battle Motion Preview")]
    private static void Open()
    {
        GetWindow<BattleMotionPreviewWindow>("Battle Motion");
    }

    private void OnGUI()
    {
        var battle = EditorApplication.isPlaying ? FindAnyObjectByType<YakouBattlePresenter>() : null;
        if (battle == null)
        {
            EditorGUILayout.HelpBox("Enter a local Yakou battle in Play Mode, then choose a motion.", MessageType.Info);
            return;
        }
        foreach (var motion in Motions)
        {
            if (GUILayout.Button(motion.Label))
            {
                battle.PreviewBattleMotion(motion.Cue);
            }
        }
    }

    private void OnInspectorUpdate()
    {
        Repaint();
    }
}
