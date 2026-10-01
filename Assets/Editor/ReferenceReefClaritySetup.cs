#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Changes only the panorama's displayed RGB. The original art still defines
// water classification, alpha, masks, geometry and all gameplay collision.
public static class ReferenceReefClaritySetup
{
    public const string DetailPath = "Assets/Textures/ReferenceReef/Underwater Ruins HD.png";
    const string OriginalPath = "Assets/Textures/ReferenceReef/Underwater Ruins Reference.jpg";
    const string Output = "ArtDirection/reef-clarity-v04/";
    const string EnvironmentShader = "Reference Reef/Environment";
    const int Width = 1600, Height = 900;
    static readonly string[] ViewNames = { "spawn", "central", "east-arch", "west-deep" };
    static readonly Vector2[] Views = { new Vector2(0, 0), new Vector2(22, -11), new Vector2(54, -6), new Vector2(0, -25) };

    [Serializable]
    public sealed class Audit
    {
        public string scenePath, originalArtworkHash, materialBindingsHash, colliderHash, geometryHash, worldSettingsHash;
        public int colliderCount, rendererCount;
        public string[] environmentMaterials;
    }

    [MenuItem("Tools/Codex/Reference Reef/Install HD Clarity")]
    public static void Install()
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        bool dirty = world.gameObject.scene.isDirty;
        Material[] materials = EnvironmentMaterials();
        Audit before = Inspect(world, materials);
        Directory.CreateDirectory(Output);
        if (!File.Exists(Output + "before-audit.json")) WriteAudit("before", before);
        if (!File.Exists(DetailPath)) throw new FileNotFoundException("The generated HD panorama is not ready.", DetailPath);
        if (materials.Length == 0 || materials.Any(material => !material.HasProperty("_DetailArtwork") || !material.HasProperty("_UseDetailArtwork")))
            throw new InvalidOperationException("Import the reef environment shader with its detail-artwork properties first.");

        AssetDatabase.ImportAsset(DetailPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(DetailPath) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("No TextureImporter for the HD panorama.");
        importer.textureType = TextureImporterType.Default;
        importer.maxTextureSize = 8192;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.crunchedCompression = false;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Point;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.SaveAndReimport();
        Texture2D detail = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailPath);
        if (detail == null) throw new InvalidOperationException("The HD panorama did not import.");
        foreach (Material material in materials)
        {
            material.SetTexture("_DetailArtwork", detail);
            material.SetFloat("_UseDetailArtwork", 1);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }
        Audit after = Inspect(world, materials);
        var report = new StringBuilder("Reef clarity installation - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        Compare(before, after, report, failures);
        Check(world.gameObject.scene.isDirty == dirty, "Scene unsaved status preserved; no scene was saved or rebuilt", report, failures);
        report.AppendLine("HD texture: " + detail.width + " x " + detail.height);
        foreach (Material material in materials) report.AppendLine("BOUND: " + AssetDatabase.GetAssetPath(material));
        Finish("installation.txt", report, failures);
    }

    [MenuItem("Tools/Codex/Reference Reef/Verify HD Clarity")]
    public static void Verify()
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        Material[] materials = EnvironmentMaterials();
        Audit after = Inspect(world, materials);
        var report = new StringBuilder("Reef clarity verification - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        Texture2D detail = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailPath);
        var importer = AssetImporter.GetAtPath(DetailPath) as TextureImporter;
        Check(detail != null && detail.width > 1672 && detail.height > 941,
            "Imported detail resolution exceeds the original 1672 x 941 panorama" +
            (detail == null ? " (missing)" : ": " + detail.width + " x " + detail.height), report, failures);
        Check(importer != null && importer.textureType == TextureImporterType.Default && importer.maxTextureSize == 8192 &&
            importer.textureCompression == TextureImporterCompression.Uncompressed && !importer.mipmapEnabled &&
            importer.npotScale == TextureImporterNPOTScale.None && importer.wrapMode == TextureWrapMode.Clamp && importer.filterMode == FilterMode.Point,
            "HD import is a full-resolution point-filtered, uncompressed, clamped texture without mipmaps", report, failures);
        Check(materials.Length > 0 && materials.All(material => material.HasProperty("_DetailArtwork") &&
            material.GetTexture("_DetailArtwork") == detail && material.GetFloat("_UseDetailArtwork") > .5f),
            "Every environment material binds and enables the HD artwork", report, failures);
        Check(materials.All(material => material.shader.name == EnvironmentShader && !ShaderUtil.ShaderHasError(material.shader)),
            "Original environment shader identities remain assigned and compile without errors", report, failures);
        string baseline = Output + "before-audit.json";
        Check(File.Exists(baseline), "A before-install audit is available", report, failures);
        if (File.Exists(baseline)) Compare(JsonUtility.FromJson<Audit>(File.ReadAllText(baseline)), after, report, failures);
        WriteAudit("after", after);
        Finish("validation.txt", report, failures);
    }

    [MenuItem("Tools/Codex/Reference Reef/Capture Clarity Before")]
    public static void CaptureBefore() { Capture(false); }
    [MenuItem("Tools/Codex/Reference Reef/Capture Clarity After")]
    public static void CaptureAfter() { Capture(true); }

    static void Capture(bool detailEnabled)
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        Material[] materials = EnvironmentMaterials();
        if (detailEnabled && materials.Any(material => !material.HasProperty("_DetailArtwork") || material.GetTexture("_DetailArtwork") == null))
            throw new InvalidOperationException("Install HD clarity before capturing the after views.");
        Directory.CreateDirectory(Output);
        string phase = detailEnabled ? "after" : "before";
        Audit before = Inspect(world, materials);
        if (!detailEnabled) WriteAudit("before", before);
        var report = new StringBuilder("Reef clarity " + phase + " captures - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        var state = new CaptureState(world);
        try
        {
            Camera camera = world.targetCamera;
            world.overview = false;
            camera.orthographic = true;
            camera.orthographicSize = 5.5f;
            camera.aspect = Width / (float)Height;
            camera.ResetProjectionMatrix();
            foreach (Renderer renderer in state.renderers)
            {
                if (!renderer.sharedMaterials.Any(IsEnvironment)) continue;
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                properties.SetFloat("_UseDetailArtwork", detailEnabled ? 1 : 0);
                renderer.SetPropertyBlock(properties);
            }
            for (int view = 0; view < Views.Length; view++)
            {
                camera.transform.position = new Vector3(Views[view].x, Views[view].y, state.cameraPosition.z);
                foreach (ReferenceReefDepth depth in state.depths) depth.Refresh();
                string path = Output + phase + "-" + ViewNames[view] + ".png";
                Render(camera, path);
                report.AppendLine("CAPTURE: " + path + "; center=" + Views[view] + "; orthographic size=5.5; 1600 x 900");
            }
        }
        catch (Exception error) { failures.Add(error.ToString()); report.AppendLine("FAIL: " + error); }
        finally
        {
            state.Restore();
            Audit restored = Inspect(world, materials);
            Compare(before, restored, report, failures);
            Check(world.gameObject.scene.isDirty == state.sceneWasDirty, "Original scene unsaved status preserved", report, failures);
            report.AppendLine("Camera, overview, parallax roots, renderer visibility and property blocks restored; no actor movement or physics steps.");
        }
        Finish(phase + "-captures.txt", report, failures);
    }

    public static void CaptureMarkedWall(string phase)
    {
        bool darkRock = phase == "recess-before" || phase == "recess-after" || phase == "recess-map";
        bool map = phase == "recess-map";
        bool restoreRock = phase == "rock-before" || phase == "rock-after" || darkRock;
        if (!restoreRock && phase != "before" && phase != "after")
            throw new ArgumentException("Wall preview phase must be before or after.");
        ReferenceReefWorld world = World();
        var state = new CaptureState(world);
        string output = darkRock ? "ArtDirection/rock-recess-v02/" : restoreRock ? "ArtDirection/rock-background-v01/" : "ArtDirection/wall-opening-v02/";
        Directory.CreateDirectory(output);
        try
        {
            // The user's marked crop maps to panorama pixels x=1084..1122,
            // y=407..454 (top origin), in the original 1672 x 941 artwork.
            Rect bounds = world.worldBounds;
            Camera camera = world.targetCamera;
            int captureWidth = restoreRock && !map ? 720 : Width;
            int captureHeight = restoreRock && !map ? 1100 : Height;
            camera.transform.position = new Vector3(
                bounds.xMin + (restoreRock ? 521f : 1092f) / 1672f * bounds.width,
                bounds.yMin + (1f - (restoreRock ? 706f : 430f) / 941f) * bounds.height,
                state.cameraPosition.z);
            camera.orthographic = true;
            camera.orthographicSize = restoreRock ? 4.3f : 3.5f;
            camera.aspect = captureWidth / (float)captureHeight;
            camera.ResetProjectionMatrix();
            if (map)
            {
                camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, state.cameraPosition.z);
                camera.orthographicSize = Mathf.Max(bounds.height * .5f, bounds.width * .5f / camera.aspect);
            }
            world.overview = map;
            // Preview the environment without passing actors covering the edit.
            foreach (Renderer renderer in state.renderers)
                if (!renderer.transform.IsChildOf(world.transform)) renderer.enabled = false;
            foreach (ReferenceReefDepth depth in state.depths) depth.Refresh();
            Render(camera, output + phase + ".png", captureWidth, captureHeight);
        }
        finally { state.Restore(); }
        if (world.gameObject.scene.isDirty != state.sceneWasDirty)
            throw new InvalidOperationException("Wall preview changed the scene's unsaved state.");
        Debug.Log("Marked wall preview saved: " + output + phase + ".png");
    }

    sealed class CaptureState
    {
        readonly ReferenceReefWorld world;
        readonly Camera camera;
        readonly Quaternion cameraRotation;
        readonly float cameraSize, cameraAspect;
        readonly Matrix4x4 projection;
        readonly bool orthographic, overview;
        readonly Transform[] layers;
        readonly Vector3[] layerPositions;
        readonly bool[] rendererEnabled;
        readonly MaterialPropertyBlock[] blocks;
        public readonly Vector3 cameraPosition;
        public readonly Renderer[] renderers;
        public readonly ReferenceReefDepth[] depths;
        public readonly bool sceneWasDirty;
        public CaptureState(ReferenceReefWorld source)
        {
            world = source; camera = source.targetCamera;
            sceneWasDirty = source.gameObject.scene.isDirty;
            cameraPosition = camera.transform.position; cameraRotation = camera.transform.rotation;
            cameraSize = camera.orthographicSize; cameraAspect = camera.aspect; projection = camera.projectionMatrix;
            orthographic = camera.orthographic; overview = world.overview;
            depths = SceneComponents<ReferenceReefDepth>(world.gameObject.scene).Where(depth => depth.world == world).ToArray();
            layers = depths.SelectMany(depth => depth.layers ?? new ReferenceReefDepth.Layer[0])
                .Where(layer => layer != null && layer.root != null).Select(layer => layer.root).Distinct().ToArray();
            layerPositions = layers.Select(layer => layer.position).ToArray();
            renderers = SceneComponents<Renderer>(world.gameObject.scene);
            rendererEnabled = renderers.Select(renderer => renderer.enabled).ToArray();
            blocks = renderers.Select(renderer => { var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block); return block; }).ToArray();
        }
        public void Restore()
        {
            world.overview = overview;
            camera.transform.position = cameraPosition; camera.transform.rotation = cameraRotation;
            camera.orthographic = orthographic; camera.orthographicSize = cameraSize;
            camera.ResetAspect();
            if (Mathf.Abs(camera.aspect - cameraAspect) > .00001f) camera.aspect = cameraAspect;
            camera.ResetProjectionMatrix();
            if (!MatrixNear(camera.projectionMatrix, projection)) camera.projectionMatrix = projection;
            for (int i = 0; i < layers.Length; i++) if (layers[i] != null) layers[i].position = layerPositions[i];
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) { renderers[i].enabled = rendererEnabled[i]; renderers[i].SetPropertyBlock(blocks[i]); }
        }
    }

    static Audit Inspect(ReferenceReefWorld world, Material[] materials)
    {
        Scene scene = world.gameObject.scene;
        var bindings = new StringBuilder();
        foreach (Material material in materials.OrderBy(AssetDatabase.GetAssetPath))
        {
            bindings.AppendLine(AssetDatabase.GetAssetPath(material) + "|" + AssetKey(material.shader));
            Shader shader = material.shader;
            for (int property = 0; property < ShaderUtil.GetPropertyCount(shader); property++)
            {
                string name = ShaderUtil.GetPropertyName(shader, property);
                if (name == "_DetailArtwork" || name == "_UseDetailArtwork") continue;
                bindings.Append(name).Append('=');
                switch (ShaderUtil.GetPropertyType(shader, property))
                {
                    case ShaderUtil.ShaderPropertyType.TexEnv:
                        Texture texture = material.GetTexture(name);
                        bindings.Append(AssetKey(texture)).Append('|').Append(AssetHash(texture)).Append('|')
                            .Append(material.GetTextureScale(name).ToString("R")).Append('|').Append(material.GetTextureOffset(name).ToString("R")); break;
                    case ShaderUtil.ShaderPropertyType.Color: bindings.Append(material.GetColor(name).ToString("R")); break;
                    case ShaderUtil.ShaderPropertyType.Vector: bindings.Append(material.GetVector(name).ToString("R")); break;
                    default: bindings.Append(Number(material.GetFloat(name))); break;
                }
                bindings.AppendLine();
            }
        }
        Collider2D[] colliders = SceneComponents<Collider2D>(scene).OrderBy(collider => Hierarchy(collider.transform) + collider.GetType().Name).ToArray();
        var collision = new StringBuilder();
        foreach (Collider2D collider in colliders)
        {
            collision.Append(Hierarchy(collider.transform)).Append('|').Append(collider.GetType().Name).Append('|')
                .Append(collider.enabled).Append('|').Append(collider.isTrigger).Append('|').Append(collider.offset.ToString("R"))
                .Append('|').Append(collider.usedByComposite).Append('|').Append(AssetKey(collider.sharedMaterial));
            Matrix(collision, collider.transform.localToWorldMatrix);
            var polygon = collider as PolygonCollider2D;
            var edge = collider as EdgeCollider2D;
            var box = collider as BoxCollider2D;
            var capsule = collider as CapsuleCollider2D;
            var circle = collider as CircleCollider2D;
            var composite = collider as CompositeCollider2D;
            if (polygon != null) for (int path = 0; path < polygon.pathCount; path++) Points(collision, polygon.GetPath(path));
            if (edge != null) { Points(collision, edge.points); collision.Append(Number(edge.edgeRadius)); }
            if (box != null) collision.Append(box.size.ToString("R")).Append(Number(box.edgeRadius));
            if (capsule != null) collision.Append(capsule.size.ToString("R")).Append(capsule.direction);
            if (circle != null) collision.Append(Number(circle.radius));
            if (composite != null) for (int path = 0; path < composite.pathCount; path++)
            { var points = new Vector2[composite.GetPathPointCount(path)]; composite.GetPath(path, points); Points(collision, points); }
            collision.AppendLine();
        }
        Renderer[] renderers = SceneComponents<Renderer>(scene).OrderBy(renderer => Hierarchy(renderer.transform)).ToArray();
        var geometry = new StringBuilder();
        foreach (Renderer renderer in renderers)
        {
            geometry.Append(Hierarchy(renderer.transform)).Append('|').Append(renderer.enabled).Append('|')
                .Append(renderer.sortingLayerID).Append('|').Append(renderer.sortingOrder);
            Matrix(geometry, renderer.transform.localToWorldMatrix);
            foreach (Material material in renderer.sharedMaterials) geometry.Append('|').Append(AssetKey(material));
            var sprite = renderer as SpriteRenderer;
            if (sprite != null) geometry.Append('|').Append(AssetKey(sprite.sprite)).Append('|')
                .Append(sprite.flipX).Append('|').Append(sprite.flipY).Append('|').Append(sprite.color.ToString("R"));
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                Mesh mesh = filter.sharedMesh;
                geometry.Append('|').Append(AssetKey(mesh)).Append('|').Append(mesh.vertexCount);
                if (mesh.isReadable)
                {
                    foreach (Vector3 vertex in mesh.vertices) geometry.Append(vertex.ToString("R"));
                    foreach (Vector2 uv in mesh.uv) geometry.Append(uv.ToString("R"));
                    foreach (int triangle in mesh.triangles) geometry.Append(triangle).Append(',');
                }
            }
            geometry.AppendLine();
        }
        string settings = world.worldBounds.ToString("R") + "|" + Number(world.playCameraSize) + "|" + world.terrainLayers.value +
            "|" + world.overview + "|" + AssetKey(world.regrowthGame) + "|" + AssetKey(world.playerMovement) + "|" + AssetKey(world.regrowthPlayer);
        return new Audit { scenePath = scene.path, originalArtworkHash = HashFile(OriginalPath), materialBindingsHash = Hash(bindings.ToString()),
            colliderHash = Hash(collision.ToString()), geometryHash = Hash(geometry.ToString()), worldSettingsHash = Hash(settings),
            colliderCount = colliders.Length, rendererCount = renderers.Length,
            environmentMaterials = materials.Select(AssetDatabase.GetAssetPath).OrderBy(path => path).ToArray() };
    }

    static void Compare(Audit before, Audit after, StringBuilder report, List<string> failures)
    {
        Check(before.scenePath == after.scenePath, "Same loaded scene", report, failures);
        Check(before.originalArtworkHash == after.originalArtworkHash, "Original panorama file remains unchanged", report, failures);
        Check(before.materialBindingsHash == after.materialBindingsHash,
            "Original shader identities, texture/mask bindings and grading properties remain unchanged", report, failures);
        Check(before.colliderCount == after.colliderCount && before.colliderHash == after.colliderHash,
            "Collider identities, transforms and shapes remain unchanged: " + after.colliderCount, report, failures);
        Check(before.rendererCount == after.rendererCount && before.geometryHash == after.geometryHash,
            "Renderer geometry, original sprites, transforms and material assignments remain unchanged: " + after.rendererCount, report, failures);
        Check(before.worldSettingsHash == after.worldSettingsHash, "World bounds, gameplay camera scale and player references remain unchanged", report, failures);
    }
    static void Render(Camera camera, string path, int width = Width, int height = Height)
    {
        RenderTexture previousTarget = camera.targetTexture, previousActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget; RenderTexture.active = previousActive;
            if (pixels != null) Object.DestroyImmediate(pixels);
            RenderTexture.ReleaseTemporary(target);
        }
    }
    static ReferenceReefWorld World()
    {
        Scene scene = SceneManager.GetActiveScene();
        ReferenceReefWorld world = SceneComponents<ReferenceReefWorld>(scene).FirstOrDefault(item => item.gameObject.activeInHierarchy);
        if (world == null || world.targetCamera == null) throw new InvalidOperationException("The active scene needs its existing reference reef world and camera.");
        return world;
    }
    static T[] SceneComponents<T>(Scene scene) where T : Component
    { return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray(); }
    static bool IsEnvironment(Material material) { return material != null && material.shader != null && material.shader.name == EnvironmentShader; }
    static Material[] EnvironmentMaterials()
    { return AssetDatabase.FindAssets("t:Material").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Material>).Where(IsEnvironment).ToArray(); }
    static string Hierarchy(Transform transform)
    { return transform.parent == null ? transform.name : Hierarchy(transform.parent) + "/" + transform.name + "[" + transform.GetSiblingIndex() + "]"; }
    static string AssetKey(Object value)
    {
        if (value == null) return "null";
        string guid; long localId;
        if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out guid, out localId) && !string.IsNullOrEmpty(guid)) return guid + ":" + localId;
        var component = value as Component;
        return component != null ? Hierarchy(component.transform) + ":" + component.GetType().Name : value.GetType().Name + ":" + value.name;
    }
    static string AssetHash(Object asset) { string path = AssetDatabase.GetAssetPath(asset); return File.Exists(path) ? HashFile(path) : ""; }
    static string HashFile(string path) { using (var stream = File.OpenRead(path)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""); }
    static string Hash(string text) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", ""); }
    static string Number(float number) { return number.ToString("R", CultureInfo.InvariantCulture); }
    static void Matrix(StringBuilder text, Matrix4x4 matrix) { for (int i = 0; i < 16; i++) text.Append('|').Append(Number(matrix[i])); }
    static void Points(StringBuilder text, Vector2[] points) { text.Append("|path:"); foreach (Vector2 point in points) text.Append(point.ToString("R")).Append(';'); }
    static bool MatrixNear(Matrix4x4 a, Matrix4x4 b) { for (int i = 0; i < 16; i++) if (Mathf.Abs(a[i] - b[i]) > .00001f) return false; return true; }
    static void WriteAudit(string phase, Audit audit) { Directory.CreateDirectory(Output); File.WriteAllText(Output + phase + "-audit.json", JsonUtility.ToJson(audit, true)); }
    static void RequireEditMode() { if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Reef clarity capture/install requires Edit Mode so gameplay and physics stay unchanged."); }
    static void Check(bool condition, string message, StringBuilder report, List<string> failures) { report.AppendLine((condition ? "PASS: " : "FAIL: ") + message); if (!condition) failures.Add(message); }
    static void Finish(string file, StringBuilder report, List<string> failures)
    {
        Directory.CreateDirectory(Output);
        report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        File.WriteAllText(Output + file, report.ToString());
        if (failures.Count > 0) throw new InvalidOperationException("Reef clarity check failed; see " + Output + file);
    }
}
#endif
