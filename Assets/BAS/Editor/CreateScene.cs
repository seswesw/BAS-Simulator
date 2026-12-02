using BAS.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using System.IO;

public static class CreateScene
{
    public const string Path = "Assets/BAS/Scenes/ScenarioEditor.unity";
    [MenuItem("BAS/Открыть редактор сценариев")]
    public static void Open()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if(File.Exists(Path)) EditorSceneManager.OpenScene(Path);
        else Build();
    }
    public static void Build()
    {
        Directory.CreateDirectory("Assets/BAS/Scenes");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var obj=new GameObject("Редактор сценариев"); var doc=obj.AddComponent<UIDocument>();
        const string panelPath="Assets/BAS/UI/ScenarioPanel.asset";
        var panel=AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
        if(panel==null) { panel=ScriptableObject.CreateInstance<PanelSettings>(); AssetDatabase.CreateAsset(panel,panelPath); }
        panel.themeStyleSheet=AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/BAS/UI/RuntimeTheme.tss");
        panel.scaleMode=PanelScaleMode.ScaleWithScreenSize; panel.referenceResolution=new Vector2Int(1440,810);
        panel.screenMatchMode=PanelScreenMatchMode.MatchWidthOrHeight; panel.match=0.75f;
        EditorUtility.SetDirty(panel); doc.panelSettings=panel;
        obj.AddComponent<ScenarioEditorUI>().stylesheet=AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/BAS/UI/Editor.uss");
        var camera=new GameObject("Камера").AddComponent<Camera>(); camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color32(17,23,29,255); camera.cullingMask=0;
        EditorSceneManager.SaveScene(scene,Path);
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(Path,true)};
        PlayerSettings.companyName="BAS"; PlayerSettings.productName="Редактор сценариев БАС";
        AssetDatabase.SaveAssets();
    }
}
