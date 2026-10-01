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

/// <summary>Installs the supplied wall colours while preserving the authored reef physics and water.</summary>
public static class ReferenceReefWallArtSetup
{
    public const string ArtworkPath = "Assets/Textures/ReferenceReef/Reef Walls Reference v01.jpg";
    public const string Output = "ArtDirection/wall-reference-v01/";
    const string OriginalPath = "Assets/Textures/ReferenceReef/Underwater Ruins Reference.jpg";
    const string DetailPath = "Assets/Textures/ReferenceReef/Underwater Ruins HD.png";
    const string ShaderName = "Reference Reef/Environment";
    const int Width = 1600, Height = 900;
    static readonly string[] MaterialPaths = {
        "Assets/Regrowth/OpenedReef.mat", "Assets/Textures/ReferenceReef/Reference Reef Unlit.mat"
    };
    static readonly string[] ViewNames = { "spawn", "central", "east-arch", "west-deep" };
    static readonly Vector2[] Views = { new Vector2(0, 0), new Vector2(22, -11), new Vector2(54, -6), new Vector2(0, -25) };

    [Serializable]
    public sealed class Audit
    {
        public string scenePath, originalHash, detailHash, materialHash, colliderHash, geometryHash, worldHash;
        public int colliderCount, rendererCount;
        public string[] maskBindings;
    }

    [MenuItem("Tools/Codex/Reference Reef/Install Reference Walls")]
    public static void Install()
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        Material[] materials = Materials();
        if (!File.Exists(ArtworkPath)) throw new FileNotFoundException("Copy the supplied wall reference into the project first.", ArtworkPath);
        if (materials.Any(m => !m.HasProperty("_WallArtwork") || !m.HasProperty("_UseWallArtwork")))
            throw new InvalidOperationException("Import the environment shader's wall artwork properties first.");
        Directory.CreateDirectory(Output);
        Audit before = Inspect(world, materials);
        // Reinstalling the same artwork must not replace the original comparison baseline.
        if (!File.Exists(Output + "before-audit.json")) WriteAudit("before", before);
        bool sceneWasDirty = world.gameObject.scene.isDirty;
        AssetDatabase.ImportAsset(ArtworkPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(ArtworkPath) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("The reference wall file has no TextureImporter.");
        importer.textureType = TextureImporterType.Default;
        importer.maxTextureSize = 8192;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.crunchedCompression = false;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();
        Texture2D artwork = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtworkPath);
        if (artwork == null) throw new InvalidOperationException("The supplied wall reference did not import.");
        foreach (Material material in materials)
        {
            material.SetTexture("_WallArtwork", artwork);
            material.SetFloat("_UseWallArtwork", 1);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }
        var report = Header("installation");
        var failures = new List<string>();
        Audit after = Inspect(world, materials);
        Compare(before, after, report, failures);
        Check(sceneWasDirty == world.gameObject.scene.isDirty, "Scene dirty status preserved; no scene was rebuilt or saved", report, failures);
        WriteAudit("after", after);
        ReportBindings(after, report);
        Finish("installation.txt", report, failures);
        Verify();
    }

    [MenuItem("Tools/Codex/Reference Reef/Verify Reference Walls")]
    public static void Verify()
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        Material[] materials = Materials();
        var report = Header("verification");
        var failures = new List<string>();
        Texture2D artwork = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtworkPath);
        var importer = AssetImporter.GetAtPath(ArtworkPath) as TextureImporter;
        Check(artwork != null && artwork.width == 1670 && artwork.height == 942,
            "Supplied reference imported at its native 1670 x 942 resolution" + (artwork == null ? " (missing)" : ": " + artwork.width + " x " + artwork.height), report, failures);
        Check(importer != null && importer.textureType == TextureImporterType.Default && importer.maxTextureSize == 8192 &&
            importer.textureCompression == TextureImporterCompression.Uncompressed && !importer.crunchedCompression &&
            !importer.mipmapEnabled && importer.npotScale == TextureImporterNPOTScale.None && importer.wrapMode == TextureWrapMode.Clamp && importer.filterMode == FilterMode.Bilinear,
            "Wall import preserves full resolution with bilinear filtering, no compression, resizing or mipmaps", report, failures);
        Check(materials.All(m => m.shader.name == ShaderName && !ShaderUtil.ShaderHasError(m.shader)),
            "Both original environment shader assignments compile without errors", report, failures);
        Check(artwork != null && materials.All(m => m.HasProperty("_WallArtwork") && m.GetTexture("_WallArtwork") == artwork && m.GetFloat("_UseWallArtwork") > .5f),
            "Both environment materials bind and enable the supplied wall artwork", report, failures);
        Renderer panorama = world.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name.StartsWith("Reference panorama", StringComparison.Ordinal));
        Check(panorama != null && panorama.enabled && panorama.sharedMaterials.Contains(materials[0]),
            "The active gameplay panorama uses the updated OpenedReef material", report, failures);
        string[] dependencies = AssetDatabase.GetDependencies(world.gameObject.scene.path, true);
        Check(dependencies.Contains(ArtworkPath), "The gameplay scene includes the wall texture through a persistent material dependency", report, failures);
        Check(materials.All(m => m.GetTexture("_TerrainMask") != null && m.GetTexture("_PassageMask") != null) && materials[0].GetTexture("_RemovalMask") != null,
            "Terrain, authored passage and existing removed-wall masks remain assigned", report, failures);
        string baseline = Output + "before-audit.json";
        Check(File.Exists(baseline), "This installation's before audit is available", report, failures);
        Audit after = Inspect(world, materials);
        if (File.Exists(baseline)) Compare(JsonUtility.FromJson<Audit>(File.ReadAllText(baseline)), after, report, failures);
        WriteAudit("after", after);
        ReportBindings(after, report);
        Finish("validation.txt", report, failures);
    }

    [MenuItem("Tools/Codex/Reference Reef/Capture Reference Walls")]
    public static void Capture()
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        Material[] materials = Materials();
        if (materials.Any(m => !m.HasProperty("_WallArtwork") || m.GetTexture("_WallArtwork") == null || m.GetFloat("_UseWallArtwork") < .5f))
            throw new InvalidOperationException("Install the wall reference before capturing it.");
        Directory.CreateDirectory(Output);
        Audit before = Inspect(world, materials);
        var report = Header("captures");
        var failures = new List<string>();
        var state = new CaptureState(world);
        try
        {
            Camera camera = world.targetCamera;
            camera.orthographic = true;
            camera.aspect = Width / (float)Height;
            camera.orthographicSize = world.playCameraSize;
            camera.ResetProjectionMatrix();
            world.overview = false;
            for (int i = 0; i < Views.Length; i++)
            {
                camera.transform.position = new Vector3(Views[i].x, Views[i].y, state.cameraPosition.z);
                foreach (ReferenceReefDepth depth in state.depths) depth.Refresh();
                string path = Output + "after-" + ViewNames[i] + ".png";
                Render(camera, path);
                report.AppendLine("CAPTURE: " + path + "; center=" + Views[i] + "; camera size=" + world.playCameraSize + "; 1600 x 900");
            }
            world.overview = true;
            camera.orthographicSize = Mathf.Max(world.worldBounds.height * .5f, world.worldBounds.width * .5f / camera.aspect);
            camera.transform.position = new Vector3(world.worldBounds.center.x, world.worldBounds.center.y, state.cameraPosition.z);
            camera.ResetProjectionMatrix();
            foreach (ReferenceReefDepth depth in state.depths) depth.Refresh();
            Render(camera, Output + "overview.png");
            report.AppendLine("CAPTURE: " + Output + "overview.png; entire current world bounds; 1600 x 900");
        }
        catch (Exception error) { failures.Add(error.ToString()); report.AppendLine("FAIL: " + error); }
        finally
        {
            state.Restore();
            Compare(before, Inspect(world, materials), report, failures);
            Check(state.sceneWasDirty == world.gameObject.scene.isDirty, "Original scene dirty status preserved", report, failures);
            report.AppendLine("Camera, world overview, depth root transforms, renderer visibility and property blocks restored; no gameplay or physics steps.");
        }
        Finish("captures.txt", report, failures);
    }

    public static void CaptureLive()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Start the existing Level before capturing its live walls.");
        ReferenceReefWorld world = World();
        Material[] materials = Materials();
        Directory.CreateDirectory(Output);
        var report = Header("live capture");
        var failures = new List<string>();
        Texture2D artwork = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtworkPath);
        Renderer panorama = world.GetComponentsInChildren<Renderer>(true)
            .FirstOrDefault(r => r.name.StartsWith("Reference panorama", StringComparison.Ordinal));
        Check(artwork != null && panorama != null && panorama.enabled &&
            panorama.sharedMaterials.Contains(materials[0]) &&
            materials[0].GetTexture("_WallArtwork") == artwork && materials[0].GetFloat("_UseWallArtwork") > .5f,
            "The active runtime panorama uses the supplied wall artwork", report, failures);
        Check(materials.All(m => !ShaderUtil.ShaderHasError(m.shader)),
            "Wall shaders compile in Play Mode", report, failures);
        if (failures.Count == 0)
        {
            foreach (ReferenceReefDepth depth in Components<ReferenceReefDepth>(world.gameObject.scene))
                if (depth.world == world) depth.Refresh();
            Render(world.targetCamera, Output + "gameplay-live.png");
            report.AppendLine("CAPTURE: " + Output + "gameplay-live.png; current gameplay camera, 1600 x 900");
        }
        Finish("runtime-validation.txt", report, failures);
    }

    public static void VerifyPreviousArtwork()
    {
        RequireEditMode();
        ReferenceReefWorld world = World();
        Material[] materials = Materials();
        var report = Header("previous artwork rollback verification");
        var failures = new List<string>();
        Texture2D detail = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailPath);
        Check(detail != null && detail.width == 5016 && detail.height == 2823,
            "Previous underwater HD artwork remains 5016 x 2823", report, failures);
        Check(materials.All(m => !ShaderUtil.ShaderHasError(m.shader)),
            "Restored reef environment shaders compile without errors", report, failures);
        string[] removedProperties = { "_WallArtwork", "_UseWallArtwork", "_WallDetailArtwork", "_UseWallDetailArtwork" };
        Check(materials.All(m => removedProperties.All(p => !m.HasProperty(p))),
            "All four replacement wall properties are absent from the restored shader", report, failures);
        Check(detail != null && materials.All(m => m.GetTexture("_DetailArtwork") == detail && m.GetFloat("_UseDetailArtwork") > .5f),
            "Both environment materials bind and enable the previous underwater HD artwork", report, failures);
        Renderer panorama = world.GetComponentsInChildren<Renderer>(true)
            .FirstOrDefault(r => r.name.StartsWith("Reference panorama", StringComparison.Ordinal));
        Check(panorama != null && panorama.enabled && panorama.sharedMaterials.Contains(materials[0]),
            "Active gameplay panorama retains its restored OpenedReef material", report, failures);
        string[] dependencies = AssetDatabase.GetDependencies(world.gameObject.scene.path, true);
        Check(dependencies.Contains(DetailPath) && !dependencies.Contains(ArtworkPath) &&
            !dependencies.Contains("Assets/Textures/ReferenceReef/Reef Walls Detail v02.png"),
            "Scene dependencies include previous HD artwork and exclude both replacement wall images", report, failures);
        string baseline = Output + "before-audit.json";
        Check(File.Exists(baseline), "Original audit from before the supplied wall image is available", report, failures);
        Audit after = Inspect(world, materials);
        if (File.Exists(baseline)) Compare(JsonUtility.FromJson<Audit>(File.ReadAllText(baseline)), after, report, failures);
        Directory.CreateDirectory("ArtDirection/wall-rollback-v01/");
        File.WriteAllText("ArtDirection/wall-rollback-v01/after-audit.json", JsonUtility.ToJson(after, true));
        ReportBindings(after, report);
        FinishPrevious("validation.txt", report, failures);
    }

    public static void CapturePreviousLive()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Start the existing Level before capturing its restored walls.");
        ReferenceReefWorld world = World();
        Material[] materials = Materials();
        var report = Header("previous artwork live capture");
        var failures = new List<string>();
        Texture2D detail = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailPath);
        Renderer panorama = world.GetComponentsInChildren<Renderer>(true)
            .FirstOrDefault(r => r.name.StartsWith("Reference panorama", StringComparison.Ordinal));
        Check(detail != null && panorama != null && panorama.enabled && panorama.sharedMaterials.Contains(materials[0]) &&
            materials[0].GetTexture("_DetailArtwork") == detail && materials[0].GetFloat("_UseDetailArtwork") > .5f &&
            !materials[0].HasProperty("_WallArtwork") && !materials[0].HasProperty("_WallDetailArtwork"),
            "Active runtime panorama uses the previous underwater HD artwork", report, failures);
        Check(materials.All(m => !ShaderUtil.ShaderHasError(m.shader)),
            "Restored wall shaders compile in Play Mode", report, failures);
        if (failures.Count == 0)
        {
            Directory.CreateDirectory("ArtDirection/wall-rollback-v01/");
            Render(world.targetCamera, "ArtDirection/wall-rollback-v01/gameplay-live.png");
            report.AppendLine("CAPTURE: ArtDirection/wall-rollback-v01/gameplay-live.png; current gameplay camera, 1600 x 900");
        }
        FinishPrevious("live-validation.txt", report, failures);
    }

    static void FinishPrevious(string file, StringBuilder report, List<string> failures)
    {
        const string output = "ArtDirection/wall-rollback-v01/";
        Directory.CreateDirectory(output);
        report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        File.WriteAllText(output + file, report.ToString());
        if (failures.Count > 0) throw new InvalidOperationException("Previous wall check failed; see " + output + file);
    }

    sealed class CaptureState
    {
        readonly ReferenceReefWorld world;
        readonly Camera camera;
        readonly Quaternion rotation;
        readonly float size, aspect;
        readonly Matrix4x4 projection;
        readonly bool orthographic, overview;
        readonly Transform[] roots;
        readonly Vector3[] positions;
        readonly Renderer[] renderers;
        readonly bool[] enabled;
        readonly MaterialPropertyBlock[] blocks;
        public readonly Vector3 cameraPosition;
        public readonly ReferenceReefDepth[] depths;
        public readonly bool sceneWasDirty;
        public CaptureState(ReferenceReefWorld source)
        {
            world = source; camera = source.targetCamera;
            sceneWasDirty = source.gameObject.scene.isDirty;
            cameraPosition = camera.transform.position; rotation = camera.transform.rotation;
            size = camera.orthographicSize; aspect = camera.aspect; projection = camera.projectionMatrix;
            orthographic = camera.orthographic; overview = world.overview;
            depths = Components<ReferenceReefDepth>(world.gameObject.scene).Where(d => d.world == world).ToArray();
            roots = depths.SelectMany(d => d.layers ?? new ReferenceReefDepth.Layer[0]).Where(l => l != null && l.root != null).Select(l => l.root).Distinct().ToArray();
            positions = roots.Select(r => r.position).ToArray();
            renderers = Components<Renderer>(world.gameObject.scene);
            enabled = renderers.Select(r => r.enabled).ToArray();
            blocks = renderers.Select(r => { var block = new MaterialPropertyBlock(); r.GetPropertyBlock(block); return block; }).ToArray();
        }
        public void Restore()
        {
            world.overview = overview;
            camera.transform.position = cameraPosition; camera.transform.rotation = rotation;
            camera.orthographic = orthographic; camera.orthographicSize = size;
            camera.ResetAspect();
            if (Mathf.Abs(camera.aspect - aspect) > .00001f) camera.aspect = aspect;
            camera.ResetProjectionMatrix();
            if (!MatrixNear(camera.projectionMatrix, projection)) camera.projectionMatrix = projection;
            for (int i = 0; i < roots.Length; i++) if (roots[i] != null) roots[i].position = positions[i];
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) { renderers[i].enabled = enabled[i]; renderers[i].SetPropertyBlock(blocks[i]); }
        }
    }

    static Audit Inspect(ReferenceReefWorld world, Material[] materials)
    {
        Scene scene = world.gameObject.scene;
        var bindings = new StringBuilder();
        var masks = new List<string>();
        foreach (Material material in materials)
        {
            bindings.AppendLine(AssetDatabase.GetAssetPath(material) + "|" + AssetKey(material.shader));
            Shader shader = material.shader;
            for (int i = 0; i < ShaderUtil.GetPropertyCount(shader); i++)
            {
                string name = ShaderUtil.GetPropertyName(shader, i);
                if (name == "_WallArtwork" || name == "_UseWallArtwork") continue;
                bindings.Append(name).Append('=');
                switch (ShaderUtil.GetPropertyType(shader, i))
                {
                    case ShaderUtil.ShaderPropertyType.TexEnv:
                        Texture texture = material.GetTexture(name);
                        bindings.Append(AssetKey(texture)).Append('|').Append(AssetHash(texture)).Append('|')
                            .Append(material.GetTextureScale(name).ToString("R")).Append('|').Append(material.GetTextureOffset(name).ToString("R"));
                        if (name.EndsWith("Mask", StringComparison.Ordinal)) masks.Add(AssetDatabase.GetAssetPath(material) + "|" + name + "|" + AssetDatabase.GetAssetPath(texture) + "|" + AssetKey(texture));
                        break;
                    case ShaderUtil.ShaderPropertyType.Color: bindings.Append(material.GetColor(name).ToString("R")); break;
                    case ShaderUtil.ShaderPropertyType.Vector: bindings.Append(material.GetVector(name).ToString("R")); break;
                    default: bindings.Append(Number(material.GetFloat(name))); break;
                }
                bindings.AppendLine();
            }
        }
        Collider2D[] colliders = Components<Collider2D>(scene).OrderBy(c => Hierarchy(c.transform) + c.GetType().Name).ToArray();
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
            if (polygon != null) for (int p = 0; p < polygon.pathCount; p++) Points(collision, polygon.GetPath(p));
            if (edge != null) { Points(collision, edge.points); collision.Append(Number(edge.edgeRadius)); }
            if (box != null) collision.Append(box.size.ToString("R")).Append(Number(box.edgeRadius));
            if (capsule != null) collision.Append(capsule.size.ToString("R")).Append(capsule.direction);
            if (circle != null) collision.Append(Number(circle.radius));
            if (composite != null) for (int p = 0; p < composite.pathCount; p++) { var points = new Vector2[composite.GetPathPointCount(p)]; composite.GetPath(p, points); Points(collision, points); }
            collision.AppendLine();
        }
        Renderer[] renderers = Components<Renderer>(scene).OrderBy(r => Hierarchy(r.transform)).ToArray();
        var geometry = new StringBuilder();
        foreach (Renderer renderer in renderers)
        {
            geometry.Append(Hierarchy(renderer.transform)).Append('|').Append(renderer.enabled).Append('|').Append(renderer.sortingLayerID).Append('|').Append(renderer.sortingOrder);
            Matrix(geometry, renderer.transform.localToWorldMatrix);
            foreach (Material material in renderer.sharedMaterials) geometry.Append('|').Append(AssetKey(material));
            var sprite = renderer as SpriteRenderer;
            if (sprite != null) geometry.Append('|').Append(AssetKey(sprite.sprite)).Append('|').Append(sprite.flipX).Append('|').Append(sprite.flipY).Append('|').Append(sprite.color.ToString("R"));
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
            "|" + world.overview + "|" + AssetKey(world.regrowthGame) + "|" + AssetKey(world.playerMovement) + "|" + AssetKey(world.regrowthPlayer) + "|" + AssetKey(world.targetCamera);
        if (world.regrowthGame != null)
        {
            RegrowthGame game = world.regrowthGame;
            settings += "|" + game.world.ToString("R") + "|" + Number(game.deepBoundaryY) + "|" + game.terrainLayers.value + "|" + game.bossPosition.ToString("R") + "|" + game.chargeElitePosition.ToString("R") + "|" + game.slowElitePosition.ToString("R");
            foreach (Vector2 point in game.shallowSpawnPoints ?? new Vector2[0]) settings += "|shallow:" + point.ToString("R");
            foreach (Vector2 point in game.deepSpawnPoints ?? new Vector2[0]) settings += "|deep:" + point.ToString("R");
        }
        return new Audit { scenePath = scene.path, originalHash = HashFile(OriginalPath), detailHash = HashFile(DetailPath),
            materialHash = Hash(bindings.ToString()), colliderHash = Hash(collision.ToString()), geometryHash = Hash(geometry.ToString()), worldHash = Hash(settings),
            colliderCount = colliders.Length, rendererCount = renderers.Length, maskBindings = masks.ToArray() };
    }

    static void Compare(Audit before, Audit after, StringBuilder report, List<string> failures)
    {
        Check(before.scenePath == after.scenePath && before.originalHash == after.originalHash && before.detailHash == after.detailHash,
            "Current scene, original panorama and previous HD artwork preserved", report, failures);
        Check(before.materialHash == after.materialHash, "All shader assignments, masks, HD bindings and grading properties outside the two wall properties preserved", report, failures);
        Check(before.colliderCount == after.colliderCount && before.colliderHash == after.colliderHash, "All collider identities, transforms and shapes preserved: " + after.colliderCount, report, failures);
        Check(before.rendererCount == after.rendererCount && before.geometryHash == after.geometryHash, "All original sprites, mesh vertices/UVs, renderer transforms and materials preserved: " + after.rendererCount, report, failures);
        Check(before.worldHash == after.worldHash, "World bounds, camera scale, player references, encounters and spawn points preserved", report, failures);
        Check(before.maskBindings.SequenceEqual(after.maskBindings), "Terrain, passage and removed-wall mask bindings preserved", report, failures);
    }

    static void Render(Camera camera, string path)
    {
        RenderTexture previousTarget = camera.targetTexture, previousActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); pixels.Apply();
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
        if (scene.path != "Assets/Scenes/Level.unity") throw new InvalidOperationException("Open the existing Level gameplay scene.");
        ReferenceReefWorld world = Components<ReferenceReefWorld>(scene).FirstOrDefault(w => w.gameObject.activeInHierarchy);
        if (world == null || world.targetCamera == null) throw new InvalidOperationException("The active Level needs its existing reference reef and camera.");
        return world;
    }
    static Material[] Materials()
    {
        Material[] materials = MaterialPaths.Select(AssetDatabase.LoadAssetAtPath<Material>).ToArray();
        if (materials.Any(m => m == null || m.shader == null || m.shader.name != ShaderName)) throw new InvalidOperationException("Both original reef environment materials are required.");
        return materials;
    }
    static T[] Components<T>(Scene scene) where T : Component { return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray(); }
    static string Hierarchy(Transform transform) { return transform.parent == null ? transform.name : Hierarchy(transform.parent) + "/" + transform.name + "[" + transform.GetSiblingIndex() + "]"; }
    static string AssetKey(Object value)
    {
        if (value == null) return "null";
        string guid; long id;
        if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out guid, out id) && !string.IsNullOrEmpty(guid)) return guid + ":" + id;
        var component = value as Component;
        return component != null ? Hierarchy(component.transform) + ":" + component.GetType().Name : value.GetType().Name + ":" + value.name;
    }
    static string AssetHash(Object value) { string path = AssetDatabase.GetAssetPath(value); return File.Exists(path) ? HashFile(path) : ""; }
    static string HashFile(string path) { using (var stream = File.OpenRead(path)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""); }
    static string Hash(string value) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", ""); }
    static string Number(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    static void Matrix(StringBuilder text, Matrix4x4 value) { for (int i = 0; i < 16; i++) text.Append('|').Append(Number(value[i])); }
    static void Points(StringBuilder text, Vector2[] points) { text.Append("|path:"); foreach (Vector2 point in points) text.Append(point.ToString("R")).Append(';'); }
    static bool MatrixNear(Matrix4x4 a, Matrix4x4 b) { for (int i = 0; i < 16; i++) if (Mathf.Abs(a[i] - b[i]) > .00001f) return false; return true; }
    static void WriteAudit(string phase, Audit audit) { Directory.CreateDirectory(Output); File.WriteAllText(Output + phase + "-audit.json", JsonUtility.ToJson(audit, true)); }
    static StringBuilder Header(string kind) { return new StringBuilder("Reference wall artwork " + kind + " - " + DateTime.UtcNow.ToString("o") + "\n"); }
    static void ReportBindings(Audit audit, StringBuilder report) { foreach (string binding in audit.maskBindings) report.AppendLine("PRESERVED MASK: " + binding); }
    static void RequireEditMode() { if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Wall install, verify and capture require Edit Mode; gameplay and physics remain unchanged."); }
    static void Check(bool condition, string message, StringBuilder report, List<string> failures) { report.AppendLine((condition ? "PASS: " : "FAIL: ") + message); if (!condition) failures.Add(message); }
    static void Finish(string file, StringBuilder report, List<string> failures)
    {
        Directory.CreateDirectory(Output);
        report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        File.WriteAllText(Output + file, report.ToString());
        if (failures.Count > 0) throw new InvalidOperationException("Reference wall check failed; see " + Output + file);
    }
}
#endif
