using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class BackgroundArtSetup
{
    private const string ArtRoot = "ArtDirection/background-redesign-v01/";
    private const string NewAsset = "Assets/Textures/BackgroundVariants/Azure Sunken Garden.png";
    private const string OriginalAsset = "Assets/Textures/Level 1 Bg.png";
    private const string PixelProfileAsset = "Assets/Textures/BackgroundVariants/Azure Pixel Profile.asset";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static BackgroundVariant Current()
    {
        return Resources.FindObjectsOfTypeAll<BackgroundVariant>()
            .FirstOrDefault(v => v.gameObject.scene == SceneManager.GetActiveScene());
    }
    private static void RequireEditableScene()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play mode before switching saved backgrounds.");
        Require(SceneManager.GetActiveScene().path == "Assets/Scenes/Level 1.unity", "Open Level 1 before switching backgrounds.");
        Require(!SceneManager.GetActiveScene().isDirty, "Save your pending scene edits before switching backgrounds.");
    }

    [MenuItem("Tools/Codex/Background/Use Azure Sunken Garden")]
    public static void UseAzure()
    {
        RequireEditableScene();
        BackgroundVariant variant = Current();
        if (variant == null) variant = Install();
        ConfigurePixelRendering(variant);
        SelectAndSave(variant, true);
    }

    [MenuItem("Tools/Codex/Background/Use Original Background")]
    public static void UseOriginal()
    {
        RequireEditableScene();
        BackgroundVariant variant = Current();
        Require(variant != null, "The original is already in use; no replacement is installed.");
        SelectAndSave(variant, false);
    }

    private static BackgroundVariant Install()
    {
        Directory.CreateDirectory(ArtRoot);
        string sceneBackup = ArtRoot + "originals/scene-immediately-before-install.unity";
        Directory.CreateDirectory(Path.GetDirectoryName(sceneBackup));
        if (!File.Exists(sceneBackup)) File.Copy(SceneManager.GetActiveScene().path, sceneBackup);
        Camera camera = Camera.main;
        Require(camera != null && camera.orthographic, "An orthographic main camera is required.");
        SpriteRenderer[] originals = Resources.FindObjectsOfTypeAll<SpriteRenderer>()
            .Where(r => r.gameObject.scene == camera.gameObject.scene && r.sprite != null &&
                        AssetDatabase.GetAssetPath(r.sprite) == OriginalAsset).ToArray();
        Require(originals.Length > 0, "No original background renderers found.");
        Require(File.Exists(ArtRoot + "originals/" + OriginalAsset), "Original background backup is missing.");
        AssetDatabase.ImportAsset(NewAsset, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(NewAsset) as TextureImporter;
        Require(importer != null, "New background PNG could not be imported.");
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(NewAsset);
        Require(sprite != null, "New background sprite is missing.");

        var root = new GameObject("Background - Azure Sunken Garden (switchable)");
        Undo.RegisterCreatedObjectUndo(root, "Install switchable background");
        root.transform.SetParent(camera.transform, false);
        root.transform.localPosition = new Vector3(0, 0, Mathf.Max(1f, camera.nearClipPlane + 0.1f));
        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = originals[0].sharedMaterial;
        renderer.sortingLayerID = originals[0].sortingLayerID;
        renderer.sortingOrder = originals.Max(r => r.sortingOrder);
        var variant = root.AddComponent<BackgroundVariant>();
        variant.Configure(camera, renderer, originals);
        return variant;
    }

    private static void SelectAndSave(BackgroundVariant variant, bool useNew)
    {
        Undo.RecordObject(variant, "Switch background");
        foreach (SpriteRenderer original in variant.OriginalBackgrounds)
            if (original != null) Undo.RecordObject(original, "Switch background visibility");
        variant.Select(useNew);
        foreach (SpriteRenderer original in variant.OriginalBackgrounds)
        {
            if (original == null) continue;
            EditorUtility.SetDirty(original);
            PrefabUtility.RecordPrefabInstancePropertyModifications(original);
        }
        EditorUtility.SetDirty(variant);
        EditorSceneManager.MarkSceneDirty(variant.gameObject.scene);
        Require(EditorSceneManager.SaveScene(variant.gameObject.scene), "Could not save the background selection.");
        Inspect();
        SceneView.RepaintAll();
        Debug.Log(useNew ? "Azure background selected. Original retained under Tools/Codex/Background."
            : "Original background restored; other scene changes retained.");
    }

    private static void ConfigurePixelRendering(BackgroundVariant variant)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PixelProfileAsset);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, PixelProfileAsset);
        }
        DepthOfField focus;
        if (!profile.TryGet(out focus))
        {
            focus = profile.Add<DepthOfField>();
            AssetDatabase.AddObjectToAsset(focus, profile);
        }
        focus.mode.Override(DepthOfFieldMode.Off);
        Bloom bloom;
        if (!profile.TryGet(out bloom))
        {
            bloom = profile.Add<Bloom>();
            AssetDatabase.AddObjectToAsset(bloom, profile);
        }
        bloom.intensity.Override(0.35f);
        EditorUtility.SetDirty(focus);
        EditorUtility.SetDirty(bloom);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        var volume = variant.GetComponent<Volume>();
        if (volume == null) volume = Undo.AddComponent<Volume>(variant.gameObject);
        volume.isGlobal = true;
        volume.priority = 10f;
        volume.weight = 1f;
        volume.sharedProfile = profile;
        variant.ConfigurePixelRendering(volume);
        EditorUtility.SetDirty(volume);
    }

    public static void Inspect()
    {
        var report = new StringBuilder();
        BackgroundVariant variant = Current();
        report.AppendLine("UTC: " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Scene: " + SceneManager.GetActiveScene().path);
        report.AppendLine("Playing: " + EditorApplication.isPlaying + "; paused: " + EditorApplication.isPaused);
        report.AppendLine("Mode: " + (variant != null && variant.UsesNewBackground ? "Azure" : "Original"));
        Require(AssetDatabase.LoadAssetAtPath<Sprite>(OriginalAsset) != null, "Original sprite must remain available.");
        if (variant != null)
        {
            variant.Apply();
            report.AppendLine("Texture: " + AssetDatabase.GetAssetPath(variant.NewBackground.sprite));
            report.AppendLine("Background bounds: " + variant.NewBackground.bounds);
            report.AppendLine("Screen parallax: " + variant.ParallaxAmount);
            report.AppendLine("Pixel rendering override enabled: " + (variant.PixelRendering != null && variant.PixelRendering.enabled));
            Require(variant.GetComponentsInChildren<Collider2D>().Length == 0, "Background must not add collisions.");
            foreach (SpriteRenderer original in variant.OriginalBackgrounds)
            {
                Require(original != null, "An original background reference is missing.");
                Require(AssetDatabase.GetAssetPath(original.sprite) == OriginalAsset, "An original sprite was changed.");
                if (variant.UsesNewBackground) Require(!original.enabled, "Original and new backgrounds overlap.");
                report.AppendLine("Preserved: " + original.name + "; enabled=" + original.enabled);
            }
            if (variant.UsesNewBackground)
            {
                Camera camera = variant.TargetCamera;
                Bounds bounds = variant.NewBackground.bounds;
                float halfHeight = camera.orthographicSize;
                float halfWidth = halfHeight * camera.aspect;
                Require(bounds.min.x <= camera.transform.position.x - halfWidth &&
                        bounds.max.x >= camera.transform.position.x + halfWidth &&
                        bounds.min.y <= camera.transform.position.y - halfHeight &&
                        bounds.max.y >= camera.transform.position.y + halfHeight, "Background does not cover the viewport.");
                report.AppendLine("Viewport coverage: PASS; aspect=" + camera.aspect);
            }
        }
        report.AppendLine("Original sprite asset retained; no gameplay colliders added.");
        Directory.CreateDirectory(ArtRoot);
        File.WriteAllText(ArtRoot + "installation-report.txt", report.ToString());
    }

    public static void Capture()
    {
        Require(EditorApplication.isPlaying && !EditorApplication.isPaused, "Run the game unpaused before capture.");
        Directory.CreateDirectory(ArtRoot);
        BackgroundVariant variant = Current();
        string name = variant != null && variant.UsesNewBackground ? "gameplay-azure.png" : "gameplay-original.png";
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(ArtRoot + name));
    }

    public static void VerifyMotion()
    {
        Require(EditorApplication.isPlaying && EditorApplication.isPaused,
            "Pause the running game before checking background motion.");
        BackgroundVariant variant = Current();
        Require(variant != null && variant.UsesNewBackground, "Select the Azure background first.");
        Camera camera = variant.TargetCamera;
        PlayerCamera movement = camera.GetComponent<PlayerCamera>();
        Require(movement != null && movement.bounds, "Camera travel bounds are required for this check.");
        Vector3 savedPosition = camera.transform.position;
        Vector2 min = movement.minCameraPos;
        Vector2 max = movement.maxCameraPos;
        Vector2 center = (min + max) * 0.5f;
        Vector2[] points = { center, min, new Vector2(min.x, max.y), max, new Vector2(max.x, min.y) };
        var report = new StringBuilder("Background camera-motion verification\n");
        try
        {
            camera.transform.position = new Vector3(center.x, center.y, savedPosition.z);
            variant.Apply();
            Vector3 baseSize = variant.NewBackground.bounds.size;
            Vector3 baseScreen = camera.WorldToViewportPoint(variant.NewBackground.bounds.center);
            foreach (Vector2 point in points)
            {
                camera.transform.position = new Vector3(point.x, point.y, savedPosition.z);
                variant.Apply();
                Bounds bounds = variant.NewBackground.bounds;
                Vector3 screen = camera.WorldToViewportPoint(bounds.center);
                Vector3 lower = camera.WorldToViewportPoint(bounds.min);
                Vector3 upper = camera.WorldToViewportPoint(bounds.max);
                Require(lower.x <= 0 && lower.y <= 0 && upper.x >= 1 && upper.y >= 1,
                    "Background exposes an edge at camera " + point);
                Require(Vector3.Distance(bounds.size, baseSize) < 0.001f, "Background scale changes during movement.");
                if (Mathf.Abs(point.x - center.x) > 0.1f)
                    Require((screen.x - baseScreen.x) * (point.x - center.x) < -0.001f,
                        "Background must visibly scroll opposite horizontal camera travel.");
                if (Mathf.Abs(point.y - center.y) > 0.1f)
                    Require((screen.y - baseScreen.y) * (point.y - center.y) < -0.001f,
                        "Background must visibly scroll opposite vertical camera travel.");
                report.AppendLine("PASS camera=" + point + "; background viewport center=" + screen);
            }
            report.AppendLine("PASS: visible horizontal and vertical parallax; all four camera bounds covered; constant image scale.");
            var importer = (TextureImporter)AssetImporter.GetAtPath(NewAsset);
            Require(importer.filterMode == FilterMode.Point && !importer.mipmapEnabled &&
                    importer.textureCompression == TextureImporterCompression.Uncompressed,
                "Background import must retain crisp pixel edges.");
            Require(variant.PixelRendering != null && variant.PixelRendering.enabled, "Pixel rendering override is not enabled.");
            DepthOfField focus;
            Require(variant.PixelRendering.sharedProfile.TryGet(out focus) && focus.mode.overrideState &&
                    focus.mode.value == DepthOfFieldMode.Off, "Depth-of-field blur must be off for pixel art.");
            variant.Select(false);
            Require(!variant.NewBackground.enabled && !variant.PixelRendering.enabled,
                "Restoring the original must also restore its rendering effects.");
            report.AppendLine("PASS: point sampling, no mipmaps/compression, no depth-of-field blur; original mode disables new rendering overrides.");
        }
        finally
        {
            camera.transform.position = savedPosition;
            variant.Select(true);
            SceneView.RepaintAll();
        }
        report.AppendLine("Original camera position restored: " + savedPosition);
        File.WriteAllText(ArtRoot + "camera-motion-verification.txt", report.ToString());
    }

    public static void SnapshotScene()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop the game before snapshotting the editor scene.");
        Require(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),
            ArtRoot + "inspection-current-scene.unity", true), "Could not write the scene snapshot.");
        // Preserve pending editor changes before saving them; never reload an older whole-scene backup.
        Require(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()), "Could not save the inspected scene.");
    }
}
