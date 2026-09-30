using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Sprites;

public static class FishPixelArtValidation
{
    private const float Epsilon = 0.00002f;

    [MenuItem("Tools/Codex/Fish Art/Verify Pixel Style Coverage")]
    public static void Verify()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Pixel art validation requires Edit Mode.");
        var report = new StringBuilder("Fish pixel art validation - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        var clips = new HashSet<AnimationClip>();
        var widths = new Dictionary<string, float>();
        int prefabCount = 0, rendererCount = 0, atlasCount = 0, frameCount = 0, keyCount = 0;
        Material material = AssetDatabase.LoadAssetAtPath<Material>(FishPixelArtSetup.MaterialPath);
        Check(material != null && material.shader != null && material.shader.name == "Fish/Consistent Pixel Art",
            "Shared material uses the fish pixel shader", report, failures);
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                SpriteRenderer[] renderers = prefab.GetComponentsInChildren<SpriteRenderer>(true)
                    .Where(FishPixelArtSetup.Qualifies).ToArray();
                if (renderers.Length == 0) continue;
                prefabCount++;
                rendererCount += renderers.Length;
                bool covered = true;
                foreach (SpriteRenderer renderer in renderers)
                {
                    FishPixelStyle style = renderer.GetComponent<FishPixelStyle>();
                    bool valid = style != null && style.pixelMaterial == material && renderer.sharedMaterial == material &&
                        style.pixelsPerWorldUnit > 0 && style.referenceBodyWidth > 0;
                    covered &= valid;
                    if (!valid) failures.Add(path + " / " + renderer.name + " lacks configured pixel style/material");
                    if (style != null) widths[AssetDatabase.GetAssetPath(renderer.sprite)] = style.referenceBodyWidth;
                }
                report.AppendLine((covered ? "PASS: " : "FAIL: ") + path + ": " + renderers.Length + " creature renderers covered");
                foreach (Animator animator in prefab.GetComponentsInChildren<Animator>(true))
                {
                    if (animator.runtimeAnimatorController == null) continue;
                    foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                        if (clip != null) clips.Add(clip);
                }
            }
            Check(prefabCount >= 15 && rendererCount >= 16,
                "Legacy fish, shadow fish, marine life and disabled tail: " + prefabCount + " prefabs / " +
                rendererCount + " renderers", report, failures);
            var melvin = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Melvin.prefab");
            var tail = melvin.transform.Find("Melvin Tail").GetComponent<SpriteRenderer>();
            var head = melvin.transform.Find("Melvin Head").GetComponent<SpriteRenderer>();
            Check(!tail.enabled && head.enabled && head.sprite != null &&
                AssetDatabase.GetAssetPath(head.sprite) == "Assets/Graphics/Whole/Melvin Orange.png",
                "Melvin keeps one visible full-body head and a disabled tail", report, failures);

            // No actor clone: these objects contain only a SpriteRenderer, its
            // style component and a preview camera. Gameplay Awake never runs.
            var sample = PreviewObject(preview, "Pixel validation sprite");
            SpriteRenderer target = sample.AddComponent<SpriteRenderer>();
            FishPixelStyle stylePreview = sample.AddComponent<FishPixelStyle>();
            stylePreview.pixelMaterial = material;
            stylePreview.pixelsPerWorldUnit = 32;
            target.color = new Color(0.63f, 0.41f, 0.27f, 0.37f);
            target.flipX = target.flipY = true;
            target.enabled = false;
            sample.transform.position = new Vector3(2.375f, -1.625f, 0.8f);
            sample.transform.rotation = Quaternion.Euler(0, 0, 17);
            var block = new MaterialPropertyBlock();
            int sentinel = Shader.PropertyToID("_PixelValidationSentinel");

            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Graphics" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!FishPixelArtSetup.IsCreature(path)) continue;
                Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(value => value.name).ToArray();
                if (sprites.Length == 0) continue;
                atlasCount++;
                frameCount += sprites.Length;
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                Check(importer.filterMode == FilterMode.Point && !importer.mipmapEnabled &&
                    settings.spriteMeshType == SpriteMeshType.FullRect &&
                    importer.textureCompression == TextureImporterCompression.Uncompressed,
                    path + ": Point, no mipmaps, FullRect, uncompressed", report, failures);
                stylePreview.referenceBodyWidth = widths.ContainsKey(path) ? widths[path] :
                    Mathf.Max(0.1f, sprites.Max(sprite => sprite.rect.width / sprite.pixelsPerUnit));
                bool validFrames = true, stableDensity = true, preserved = true;
                string firstProblem = null;
                foreach (Vector3 scale in new[] { new Vector3(0.5f, 0.5f, 1), new Vector3(-1.4f, 0.7f, 1) })
                {
                    sample.transform.localScale = scale;
                    float previousDensity = -1;
                    foreach (Sprite sprite in sprites)
                    {
                        target.sprite = sprite;
                        block.Clear();
                        block.SetFloat(sentinel, 0.271f);
                        target.SetPropertyBlock(block);
                        Vector3 position = sample.transform.position;
                        Quaternion rotation = sample.transform.rotation;
                        Color color = target.color;
                        stylePreview.Refresh(true);
                        target.GetPropertyBlock(block);
                        Vector4 uv = block.GetVector("_FrameUV");
                        Vector4 outer = DataUtility.GetOuterUV(sprite);
                        Vector4 local = block.GetVector("_FrameLocal");
                        float density = block.GetFloat("_GridDensity");
                        bool valid = sprite.vertices.Length == 4 && !float.IsNaN(density) && !float.IsInfinity(density) &&
                            density > 0 && Near(uv, new Vector4(outer.x, outer.y, outer.z - outer.x, outer.w - outer.y)) &&
                            uv.z > 0 && uv.w > 0 && uv.x >= -Epsilon && uv.y >= -Epsilon &&
                            uv.x + uv.z <= 1 + Epsilon && uv.y + uv.w <= 1 + Epsilon &&
                            Near(local, new Vector4(-sprite.pivot.x / sprite.pixelsPerUnit,
                                -sprite.pivot.y / sprite.pixelsPerUnit, sprite.rect.width / sprite.pixelsPerUnit,
                                sprite.rect.height / sprite.pixelsPerUnit));
                        if (!valid && firstProblem == null) firstProblem = sprite.name;
                        validFrames &= valid;
                        if (previousDensity > 0) stableDensity &= Mathf.Abs(density - previousDensity) < Epsilon;
                        previousDensity = density;
                        preserved &= sample.transform.position == position && sample.transform.rotation == rotation &&
                            sample.transform.localScale == scale && target.color == color &&
                            target.flipX && target.flipY && !target.enabled && target.sprite == sprite &&
                            Mathf.Abs(block.GetFloat(sentinel) - 0.271f) < Epsilon;
                    }
                }
                Check(validFrames && stableDensity && preserved, path + ": " + sprites.Length +
                    " frames x 2 scales; correct frame UVs, stable grid, unchanged tint/alpha/flip/transform/MPB" +
                    (firstProblem != null ? "; invalid frame=" + firstProblem : ""), report, failures);
                string backup = FishPixelArtSetup.Output + "before/" + path;
                if (File.Exists(backup))
                    Check(FileHash(path) == FileHash(backup), path + ": original PNG bytes preserved", report, failures);
            }
            int brokenKeys = 0;
            foreach (AnimationClip clip in clips)
                foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                {
                    if (binding.type != typeof(SpriteRenderer) || binding.propertyName != "m_Sprite") continue;
                    foreach (ObjectReferenceKeyframe key in AnimationUtility.GetObjectReferenceCurve(clip, binding))
                    {
                        keyCount++;
                        Sprite sprite = key.value as Sprite;
                        if (sprite == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(sprite)))
                        {
                            brokenKeys++;
                            failures.Add("Broken sprite key: " + AssetDatabase.GetAssetPath(clip) + " at " + key.time);
                        }
                    }
                }
            Check(keyCount > 0 && brokenKeys == 0, clips.Count + " original clips / " + keyCount +
                " existing sprite keys remain valid", report, failures);
            report.AppendLine("CHECKED: " + atlasCount + " atlases / " + frameCount + " sprites.");
            VerifyGpu(preview, target, stylePreview, head.sprite, head.GetComponent<FishPixelStyle>().referenceBodyWidth,
                report, failures);
        }
        catch (Exception error)
        {
            failures.Add(error.ToString());
            report.AppendLine("FAIL: " + error);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            report.AppendLine("Only isolated preview SpriteRenderer and Camera were instantiated; gameplay did not run.");
            foreach (string failure in failures.Distinct()) report.AppendLine("DETAIL: " + failure);
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + failures.Count + ")");
            Directory.CreateDirectory(FishPixelArtSetup.Output);
            File.WriteAllText(FishPixelArtSetup.Output + "validation.txt", report.ToString());
        }
        if (failures.Count != 0) throw new InvalidOperationException("Fish pixel validation failed. See " +
            FishPixelArtSetup.Output + "validation.txt");
        Debug.Log("Fish pixel style, all animation frames, and GPU regression checks passed.");
    }

    private static void VerifyGpu(Scene preview, SpriteRenderer target, FishPixelStyle style, Sprite sprite,
        float bodyWidth, StringBuilder report, List<string> failures)
    {
        target.transform.position = Vector3.zero;
        target.transform.rotation = Quaternion.identity;
        target.transform.localScale = Vector3.one;
        target.sprite = sprite;
        target.enabled = true;
        target.flipX = target.flipY = false;
        target.color = Color.white;
        style.referenceBodyWidth = bodyWidth;
        style.Refresh(true);
        var cameraObject = PreviewObject(preview, "Pixel GPU verification camera");
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.scene = preview;
        camera.orthographic = true;
        camera.orthographicSize = Mathf.Max(sprite.rect.width, sprite.rect.height) / sprite.pixelsPerUnit * 0.65f;
        camera.aspect = 1;
        camera.transform.position = new Vector3(0, 0, -10);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.clear;
        camera.allowHDR = camera.allowMSAA = false;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 20;
        const int size = 256;
        Color32[] normal = Render(camera, size);
        int visible = normal.Count(value => value.a > 0);
        Check(visible > 50 && visible < size * size / 2,
            "GPU baseline has an isolated visible fish: " + visible + " opaque pixels", report, failures);
        target.flipX = true;
        style.Refresh(true);
        Color32[] flipped = Render(camera, size);
        int mismatch = 0;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            if ((normal[y * size + x].a > 0) != (flipped[y * size + size - 1 - x].a > 0)) mismatch++;
        Check(mismatch <= Mathf.Max(8, visible * 0.025f),
            "GPU flipX mirrors the fish silhouette: mismatched pixels=" + mismatch, report, failures);
        target.color = new Color(1, 1, 1, 0);
        style.Refresh(true);
        Color32[] dead = Render(camera, size);
        int residual = dead.Count(value => value.a != 0 || value.r != 0 || value.g != 0 || value.b != 0);
        Check(residual == 0, "GPU alpha-zero death leaves no opaque block or color residue: pixels=" + residual,
            report, failures);
    }

    private static Color32[] Render(Camera camera, int size)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
        Texture2D readback = null;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            readback = new Texture2D(size, size, TextureFormat.RGBA32, false);
            readback.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            readback.Apply();
            return readback.GetPixels32();
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
        }
    }

    private static GameObject PreviewObject(Scene scene, string name)
    {
        var result = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(result, scene);
        return result;
    }
    private static bool Near(Vector4 a, Vector4 b) { return (a - b).sqrMagnitude < Epsilon * Epsilon; }
    private static string FileHash(string path)
    {
        using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream));
    }
    private static void Check(bool valid, string description, StringBuilder report, List<string> failures)
    {
        report.AppendLine((valid ? "PASS: " : "FAIL: ") + description);
        if (!valid) failures.Add(description);
    }
}
