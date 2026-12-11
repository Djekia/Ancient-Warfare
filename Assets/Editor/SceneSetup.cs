using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Presentation;

// Editor-only: authors the playable Battle scene and registers it in the build settings.
// Run via menu "AncientWarfare/Create Battle Scene" or batchmode -executeMethod SceneSetup.CreateBattleScene.
public static class SceneSetup
{
    private const string ScenePath = "Assets/Scenes/Battle.unity";

    [MenuItem("AncientWarfare/Build Windows Player")]
    public static void BuildWindows()
    {
        System.IO.Directory.CreateDirectory("Build");
        var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, "Build/AncientWarfare.exe",
            BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new System.InvalidOperationException("Windows build failed: " + report.summary.result);
        Debug.Log("Windows player built: " + report.summary.totalSize + " bytes");
    }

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

public sealed class InstancedShaderBuildGuard : UnityEditor.Build.IPreprocessShaders
{
    public int callbackOrder => 0;

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (shader.name != "AncientWarfare/InstancedSoldier" && shader.name != "AncientWarfare/SoldierBlobShadow") return;
        var keyword = new ShaderKeyword("INSTANCING_ON");
        foreach (var variant in data)
            if (variant.shaderKeywordSet.IsEnabled(keyword)) return;
        throw new UnityEditor.Build.BuildFailedException("Instanced soldier shader was stripped; set Instancing Variants to Keep All in Graphics Settings.");
    }
}