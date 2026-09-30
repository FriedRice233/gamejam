using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SelectedLevelArtSetup
{
    private const string Output = "ArtDirection/selected-sprites-v03/";
    public static void Inspect()
    {
        Directory.CreateDirectory(Output);
        var text = new StringBuilder();
        text.AppendLine("Scene: " + SceneManager.GetActiveScene().path);
        text.AppendLine("Playing: " + EditorApplication.isPlaying + "; paused: " + EditorApplication.isPaused);
        foreach (Camera camera in UnityEngine.Object.FindObjectsOfType<Camera>())
            text.AppendLine("Camera " + camera.name + " position=" + camera.transform.position + " size=" + camera.orthographicSize + " aspect=" + camera.aspect);
        foreach (Spawn spawn in UnityEngine.Object.FindObjectsOfType<Spawn>())
            text.AppendLine("Spawn " + spawn.name + " position=" + spawn.transform.position + " player=" + spawn.player.name);
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name.Contains("Melvin") || root.name.Contains("Phillip") || root.name.Contains("Crab") || root.name == "Opening Characters")
            {
                text.AppendLine(root.name + " position=" + root.transform.position + " scale=" + root.transform.localScale + " active=" + root.activeInHierarchy);
                foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
                    text.AppendLine("  " + renderer.name + " enabled=" + renderer.enabled + " sprite=" + (renderer.sprite == null ? "null" : renderer.sprite.name) + " bounds=" + renderer.bounds + " layer=" + renderer.sortingLayerName);
            }
        }
        Physics2D.SyncTransforms();
        for (int x = -8; x <= 8; x += 2)
        {
            var hits = Physics2D.RaycastAll(new Vector2(x, 2), Vector2.down, 20);
            foreach (var hit in hits.Where(h => h.collider.name.Contains("Tile") || h.collider.name.Contains("Bound")))
                text.AppendLine("Ground x=" + x + " " + hit.collider.name + " point=" + hit.point);
        }
        File.WriteAllText(Output + "scene-inspection.txt", text.ToString());
    }
    private static void Backup(string path)
    {
        foreach (string item in new[] { path, path + ".meta" })
        {
            if (!File.Exists(item)) continue;
            string destination = Output + "originals/" + item;
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (!File.Exists(destination)) File.Copy(item, destination);
        }
    }
    [MenuItem("Tools/Codex/Place Selected Characters In Level 1")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.isDirty || scene.path != "Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Open the saved Level 1 scene outside play mode first.");
        Backup(scene.path);
        Backup("Assets/Graphics/Whole/Crab.png");
        SelectedSpriteInstaller.UpdateCrabArt();

        GameObject player = scene.GetRootGameObjects().First(g => g.name == "Melvin");
        var playerSprite = player.transform.Find("Melvin Head").GetComponent<SpriteRenderer>();
        if (playerSprite.sprite == null || !playerSprite.sprite.name.StartsWith("Melvin Orange_"))
            throw new InvalidOperationException("Melvin has not been connected to the replacement art.");

        GameObject crab = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Crab Art Preview.prefab");
        try
        {
            crab.name = "Crab";
            crab.transform.localScale = new Vector3(0.65f, 0.65f, 1);
            var renderer = crab.GetComponent<SpriteRenderer>();
            renderer.sortingLayerID = playerSprite.sortingLayerID;
            renderer.sortingOrder = playerSprite.sortingOrder;
            if (crab.GetComponent<CrabPatrol>() == null) crab.AddComponent<CrabPatrol>();
            PrefabUtility.SaveAsPrefabAsset(crab, "Assets/Prefabs/Crab.prefab");
        }
        finally { PrefabUtility.UnloadPrefabContents(crab); }

        GameObject group = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Opening Characters");
        if (group == null) { group = new GameObject("Opening Characters"); Undo.RegisterCreatedObjectUndo(group, "Add opening characters"); }
        AddPhillip(group.transform, "Phillip - Start Left", new Vector3(-3.8f, 2.1f, 1));
        AddPhillip(group.transform, "Phillip - Start Right", new Vector3(3.8f, 2.3f, 1));
        AddCrab(group.transform, "Crab - Start Left", -3.5f, true);
        AddCrab(group.transform, "Crab - Start Right", 3.5f, false);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Level 1 placements.");
        AssetDatabase.SaveAssets();
        Inspect();
        Debug.Log("Level 1 saved: new Melvin, two Phillip fish and two red/gold crabs in the opening area.");
    }
    private static void AddPhillip(Transform parent, string name, Vector3 position)
    {
        if (parent.Find(name) != null) return;
        var fish = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Phillip.prefab"), parent);
        Undo.RegisterCreatedObjectUndo(fish, "Place Phillip");
        fish.name = name;
        EatableMovement movement = fish.GetComponentInChildren<EatableMovement>();
        fish.transform.position += position - movement.transform.position;
        // Keep the first pair close enough to see in the opening tank. Other Phillip instances retain their settings.
        movement.movementX = 4;
        movement.movementY = 1;
        movement.boundX = 5;
        movement.boundY = 3;
        PrefabUtility.RecordPrefabInstancePropertyModifications(fish.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(movement);
    }
    private static void AddCrab(Transform parent, string name, float x, bool left)
    {
        if (parent.Find(name) != null) return;
        var crab = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Crab.prefab"), parent);
        Undo.RegisterCreatedObjectUndo(crab, "Place crab");
        crab.name = name;
        Physics2D.SyncTransforms();
        var ground = Physics2D.RaycastAll(new Vector2(x, 2), Vector2.down, 10)
            .First(h => h.collider.name == "Floor - Bounds");
        SpriteRenderer renderer = crab.GetComponent<SpriteRenderer>();
        crab.transform.position = new Vector3(x, ground.point.y + renderer.bounds.extents.y - 0.06f, 1);
        crab.GetComponent<CrabPatrol>().startLeft = left;
        PrefabUtility.RecordPrefabInstancePropertyModifications(crab.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(crab.GetComponent<CrabPatrol>());
    }
    public static void CaptureGame()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) throw new InvalidOperationException("Capture requires an unpaused game.");
        Directory.CreateDirectory(Output);
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "gameplay.png"));
    }
    public static void ShowGame()
    {
        Type gameView = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        EditorWindow window = EditorWindow.GetWindow(gameView);
        window.maximized = true;
        window.Focus();
    }
}
