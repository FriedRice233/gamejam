using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Native camera previews of the installed fish shader, isolated from gameplay scenes.</summary>
public static class FishPixelArtPreview
{
    private const int Width = 2000;
    private const int Height = 1200;
    private const string Output = "ArtDirection/fish-pixel-v01/";

    private sealed class Sample
    {
        public string label;
        public string prefab;
        public string clip;
        public float phase = 0.5f;
    }

    private sealed class Source
    {
        public SpriteRenderer renderer;
        public FishPixelStyle style;
        public float scale;
        public float density;
        public string densitySource;
    }

    [MenuItem("Tools/Codex/Fish Art/Capture Shader Contact Sheets")]
    public static void Capture()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(FishPixelArtSetup.MaterialPath);
        if (material == null || material.shader == null || material.shader.name != "Fish/Consistent Pixel Art")
            throw new InvalidOperationException("Install the fish pixel material before capturing its preview.");

        Directory.CreateDirectory(Output);
        Scene active = SceneManager.GetActiveScene();
        Scene[] realScenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
        bool[] dirtyBefore = realScenes.Select(scene => scene.isDirty).ToArray();
        int[][] rootsBefore = realScenes.Select(scene => scene.GetRootGameObjects().Select(root => root.GetInstanceID()).OrderBy(id => id).ToArray()).ToArray();
        var report = new StringBuilder("Fish pixel shader preview - " + DateTime.UtcNow.ToString("o") + "\n");
        report.AppendLine("Material: " + FishPixelArtSetup.MaterialPath);
        report.AppendLine("Native Preview Scene camera renders. No prefab instantiation, Animator, movement, health or physics components.");
        report.AppendLine("Reference body widths come from prefab styles; grid density matches a current scene actor where available, otherwise its prefab.");
        report.AppendLine("Preview scaling compensates pixelsPerWorldUnit, enlarging the installed pixel cells instead of adding finer cells.");
        Scene preview = default(Scene);
        try
        {
            preview = EditorSceneManager.NewPreviewScene();
            var cameraObject = NewObject("Fish contact sheet camera", preview, typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.cameraType = CameraType.Preview;
            camera.scene = preview;
            camera.orthographic = true;
            camera.orthographicSize = 7.5f;
            camera.aspect = Width / (float)Height;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 30f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.035f, 0.095f, 0.14f, 1);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.enabled = false;
            Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            RenderSheet(preview, camera, material, font, "DIRECTIONS AND BITE FRAMES", Directions(), 6, 4,
                "contact-directions.png", report);
            RenderSheet(preview, camera, material, font, "TEN PREFAB SPECIES", Species(), 5, 2,
                "contact-species.png", report);
            RenderSheet(preview, camera, material, font, "POPPY TURNING - ORIGINAL ANIMATION FRAMES", Turning(), 5, 2,
                "contact-turning.png", report);
            report.AppendLine("RESULT: CAPTURED - inspect eyes, hat brim, tails, alpha edges and frame isolation in the rendered sheets.");
        }
        finally
        {
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
            bool untouched = SceneManager.GetActiveScene() == active;
            for (int i = 0; i < realScenes.Length; i++)
            {
                Scene scene = realScenes[i];
                untouched &= scene.IsValid() && scene.isLoaded && scene.isDirty == dirtyBefore[i] &&
                    scene.GetRootGameObjects().Select(root => root.GetInstanceID()).OrderBy(id => id).SequenceEqual(rootsBefore[i]);
            }
            report.AppendLine(untouched ? "PASS: Active gameplay scene, dirty flags and scene root identities remain unchanged."
                : "FAIL: A gameplay scene changed while the isolated preview was captured.");
            File.WriteAllText(Output + "preview-report.txt", report.ToString());
            if (!untouched) throw new InvalidOperationException("Gameplay scene state changed during preview; inspect " + Output + "preview-report.txt");
        }
        Debug.Log("Native fish shader contact sheets saved to " + Output);
    }

    private static Sample[] Directions()
    {
        var samples = new List<Sample>();
        string[] names = { "Right", "Left", "RightUp", "LeftUp", "RightDown", "LeftDown" };
        foreach (string name in names)
            samples.Add(new Sample { label = "Melvin / " + name, prefab = "Melvin", clip = "Melvin/Face/" + name + ".anim" });
        foreach (string name in names)
            samples.Add(new Sample { label = "Melvin bite / " + name, prefab = "Melvin", clip = "Melvin/Face/Bite/" +
                (name == "Right" ? "Bite Right" : "Bite" + name) + ".anim" });
        foreach (string name in new[] { "Right", "Left", "Right Up", "Left Up", "Right Down", "Left Down" })
            samples.Add(new Sample { label = "Phillip / " + name, prefab = "Phillip", clip = "Phillip/Move " + name + ".anim" });
        foreach (var item in new[]
        {
            new[] {"Right", "Move Right"}, new[] {"Left", "Move Left"},
            new[] {"Right Up", "MoveRightUp"}, new[] {"Left Up", "MoveLeftUp"},
            new[] {"Right Down", "Move Right Down"}, new[] {"Left Down", "Move Left Down"}
        }) samples.Add(new Sample { label = "Poppy / " + item[0], prefab = "Poppy", clip = "Poppy/" + item[1] + ".anim" });
        return samples.ToArray();
    }

    private static Sample[] Species()
    {
        return new[] { "Melvin", "Phillip", "Poppy", "Neel", "Pakora", "Big Al", "Burg", "2.0", "Shadow Poppy (Small Fish) (1)", "Crab" }
            .Select(name => new Sample { label = name == "Shadow Poppy (Small Fish) (1)" ? "Shadow Poppy" : name, prefab = name }).ToArray();
    }

    private static Sample[] Turning()
    {
        var samples = new List<Sample>();
        foreach (string direction in new[] { "SpawnLeft", "SpawnRight" })
            for (int i = 0; i < 5; i++)
                samples.Add(new Sample { label = direction + " / " + (i + 1), prefab = "Poppy", clip = "Poppy/" + direction + ".anim", phase = i / 4f });
        return samples.ToArray();
    }

    private static void RenderSheet(Scene preview, Camera camera, Material material, Font font, string title,
        Sample[] samples, int columns, int rows, string file, StringBuilder report)
    {
        GameObject sheet = NewObject(title, preview);
        try
        {
            Label(sheet.transform, preview, font, title, new Vector3(0, 6.8f, 0), 0.065f);
            Label(sheet.transform, preview, font, "Installed shader  |  Point sampling  |  Stable frame-local grid  |  Original sprite frames",
                new Vector3(0, 6.25f, 0), 0.032f);
            float spacingX = 23.5f / columns;
            float spacingY = 11.7f / rows;
            for (int index = 0; index < samples.Length; index++)
            {
                Sample sample = samples[index];
                Source source = ReadSource(sample.prefab);
                Sprite sprite = string.IsNullOrEmpty(sample.clip) ? source.renderer.sprite : Frame(sample.clip, sample.phase);
                Vector3 center = new Vector3((index % columns - (columns - 1) * 0.5f) * spacingX,
                    5.15f - (index / columns + 0.38f) * spacingY, 0);
                GameObject actor = NewObject(sample.label, preview, typeof(SpriteRenderer));
                actor.transform.SetParent(sheet.transform, false);
                SpriteRenderer renderer = actor.GetComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sharedMaterial = material;
                renderer.color = source.renderer.color;
                renderer.sortingLayerName = "Default";
                renderer.sortingOrder = 0;
                // Normalize apparent body width to 144px, retaining its original logical pixel count.
                float body = Mathf.Max(0.01f, source.style.referenceBodyWidth);
                float previewScale = 1.8f / body;
                actor.transform.localScale = new Vector3(previewScale, previewScale, 1);
                actor.transform.position = center - Vector3.Scale(sprite.bounds.center, actor.transform.lossyScale);
                FishPixelStyle style = actor.AddComponent<FishPixelStyle>();
                style.pixelMaterial = material;
                style.referenceBodyWidth = source.style.referenceBodyWidth;
                style.pixelsPerWorldUnit = source.density * source.scale / previewScale;
                style.Refresh(true);
                Label(sheet.transform, preview, font, sample.label, center + new Vector3(0, -1.12f, 0), 0.035f);
                report.AppendLine(file + " | " + sample.label + " | " + AssetDatabase.GetAssetPath(sprite) + " / " + sprite.name +
                    " | body=" + body.ToString("F3") + " | density source=" + source.densitySource +
                    " | native scale=" + source.scale.ToString("F3") + " | displayed body width~=144px");
            }
            Render(camera, Output + file);
            report.AppendLine("CAPTURE: " + Output + file + " (" + Width + " x " + Height + ")");
        }
        finally { UnityEngine.Object.DestroyImmediate(sheet); }
    }

    private static Source ReadSource(string name)
    {
        string path = "Assets/Prefabs/" + name + ".prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) throw new InvalidOperationException("Missing preview prefab: " + path);
        SpriteRenderer renderer = prefab.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(item => item.sprite != null && item.GetComponent<FishPixelStyle>() != null)
            .OrderByDescending(item => item.enabled)
            .ThenByDescending(item => AssetDatabase.GetAssetPath(item.sprite).Contains("/Whole/"))
            .FirstOrDefault();
        if (renderer == null) throw new InvalidOperationException("Prefab has no installed fish style: " + path);
        FishPixelStyle style = renderer.GetComponent<FishPixelStyle>();
        string atlas = AssetDatabase.GetAssetPath(renderer.sprite);
        FishPixelStyle sceneStyle = Resources.FindObjectsOfTypeAll<FishPixelStyle>().FirstOrDefault(item =>
            item != null && item.gameObject.scene.IsValid() && !EditorSceneManager.IsPreviewScene(item.gameObject.scene) &&
            item.gameObject.activeInHierarchy && item.GetComponent<SpriteRenderer>() != null &&
            item.GetComponent<SpriteRenderer>().enabled && item.GetComponent<SpriteRenderer>().sprite != null &&
            AssetDatabase.GetAssetPath(item.GetComponent<SpriteRenderer>().sprite) == atlas);
        Transform reference = sceneStyle != null ? sceneStyle.transform : renderer.transform;
        return new Source
        {
            renderer = renderer,
            style = style,
            scale = Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(reference.lossyScale.x), Mathf.Abs(reference.lossyScale.y))),
            density = sceneStyle != null ? sceneStyle.pixelsPerWorldUnit : style.pixelsPerWorldUnit,
            densitySource = sceneStyle != null ? "current scene" : path
        };
    }

    private static Sprite Frame(string relativePath, float phase)
    {
        string path = "Assets/Animations/" + relativePath;
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) throw new InvalidOperationException("Missing preview animation: " + path);
        foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
        {
            if (binding.type != typeof(SpriteRenderer) || binding.propertyName != "m_Sprite") continue;
            ObjectReferenceKeyframe[] frames = AnimationUtility.GetObjectReferenceCurve(clip, binding);
            var sprites = frames.Where(frame => frame.value is Sprite).Select(frame => (Sprite)frame.value).ToArray();
            if (sprites.Length > 0) return sprites[Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(phase) * (sprites.Length - 1)), 0, sprites.Length - 1)];
        }
        throw new InvalidOperationException("Animation has no sprite reference curve: " + path);
    }

    private static GameObject NewObject(string name, Scene scene, params Type[] components)
    {
        GameObject obj = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, components);
        SceneManager.MoveGameObjectToScene(obj, scene);
        return obj;
    }

    private static void Label(Transform parent, Scene scene, Font font, string text, Vector3 position, float size)
    {
        GameObject label = NewObject(text, scene, typeof(TextMesh));
        label.transform.SetParent(parent, false);
        label.transform.position = position;
        TextMesh mesh = label.GetComponent<TextMesh>();
        mesh.font = font;
        mesh.fontSize = 64;
        mesh.characterSize = size;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = new Color(0.76f, 0.86f, 0.91f, 1);
        mesh.text = text;
        font.RequestCharactersInTexture(text, mesh.fontSize, FontStyle.Normal);
        MeshRenderer renderer = label.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = font.material;
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 10;
    }

    private static void Render(Camera camera, string path)
    {
        RenderTexture oldTarget = camera.targetTexture;
        RenderTexture oldActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            target.filterMode = FilterMode.Point;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
