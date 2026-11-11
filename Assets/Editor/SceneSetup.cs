using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using AncientWarfare.Presentation;

// Editor-only: authors the playable Battle scene and registers it in the build settings.
// Run via menu "AncientWarfare/Create Battle Scene" or batchmode -executeMethod SceneSetup.CreateBattleScene.
public static class SceneSetup
{
    private const string ScenePath = "Assets/Scenes/Battle.unity";

    [MenuItem("AncientWarfare/Create Battle Scene")]
    public static void Create() => CreateBattleScene();

    public static void CreateBattleScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Battle");
        go.AddComponent<BattleBootstrap>();
        EditorSceneManager.SaveScene(scene, ScenePath);

        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == ScenePath))
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Battle scene created at " + ScenePath);
    }
}