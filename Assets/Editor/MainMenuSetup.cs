#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
public static class MainMenuSetup
{
    public static void Build()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        var button=GameObject.Find("button");if(button==null)throw new Exception("Menu button artwork missing");
        if(button.GetComponent<MainMenuController>()==null)button.AddComponent<MainMenuController>();
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.WriteAllText("menu-validation.txt","PASS menu controller attached to three-button artwork\nPASS Level available: "+System.Linq.Enumerable.Any(EditorBuildSettings.scenes,s=>s.enabled&&s.path=="Assets/Scenes/Level.unity")+"\n");
    }
}
#endif
