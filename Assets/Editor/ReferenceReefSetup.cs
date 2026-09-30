using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Rebuildable, saved scene geometry. All art stays at its original pixel coordinates.
public static class ReferenceReefSetup
{
    public const string RootName = "Reference Reef - Playable Ruins";
    public const string Output = "ArtDirection/reference-reef-v01/";
    private const string ImagePath = "Assets/Textures/ReferenceReef/Underwater Ruins Reference.jpg";
    private const string LayoutPath = "Tools/reference-reef-layout.json";
    private const int TerrainLayer = 9;
    [Serializable] public class PixelPoint { public float x; public float y; }
    [Serializable] public class Region { public string name; public PixelPoint[] points; }
    [Serializable] public class WaterTriangle { public PixelPoint a, b, c; }
    [Serializable] public class Passage
    {
        public string name;
        public float x, y, width, height, sampleX, sampleY, sampleWidth, sampleHeight;
        public WaterTriangle[] openingTriangles;
        public PixelPoint waterStart, waterEnd;
    }
    [Serializable] public class Layout
    {
        public int width;
        public int height;
        public float pixelsPerUnit;
        public PixelPoint start;
        public Region[] polygons;
        public Passage[] passages;
    }
    private static Layout layout;

    private static Vector2 World(float x, float y)
    {
        return new Vector2((x - layout.start.x) / layout.pixelsPerUnit,
            (layout.start.y - y) / layout.pixelsPerUnit);
    }

    private static void Changed(UnityEngine.Object value)
    {
        EditorUtility.SetDirty(value);
        if (PrefabUtility.IsPartOfPrefabInstance(value))
            PrefabUtility.RecordPrefabInstancePropertyModifications(value);
    }

    [MenuItem("Tools/Codex/Reference Reef/Rebuild Level From Reference")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Open Level 1 outside Play mode before rebuilding the reef.");
        if (scene.isDirty)
            throw new InvalidOperationException("Save pending scene edits before rebuilding the reef.");
        Directory.CreateDirectory(Output);
        string backup = Output + "originals/scene-before-install.unity";
        Directory.CreateDirectory(Path.GetDirectoryName(backup));
        if (!File.Exists(backup)) File.Copy(scene.path, backup);
        layout = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));
        if (layout == null || layout.polygons == null || layout.polygons.Length < 15 || layout.pixelsPerUnit <= 0)
            throw new InvalidOperationException("Reference geometry is incomplete.");

        // Keep the original art and level objects recoverable inside this scene.
        string[] legacy = { "Scenery", "Tile Map Bound", "Tile Map Design", "High Quality", "Spit", "ShadowFishSpawner", "Particles", "Bubbles", "Controls" };
        foreach (GameObject old in scene.GetRootGameObjects().Where(g => legacy.Contains(g.name)))
        {
            Undo.RecordObject(old, "Replace old reef scenery");
            old.SetActive(false);
            Changed(old);
        }
        Camera camera = Camera.main;
        if (camera == null) throw new InvalidOperationException("Main gameplay camera is missing.");
        foreach (BackgroundVariant variant in camera.GetComponentsInChildren<BackgroundVariant>(true))
        {
            variant.gameObject.SetActive(false);
            Changed(variant.gameObject);
        }
        foreach (SpriteRenderer old in camera.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (old.sprite != null && AssetDatabase.GetAssetPath(old.sprite).Contains("Level 1 Bg"))
            {
                old.enabled = false;
                Changed(old);
            }
        }
        PlayerCamera oldFollow = camera.GetComponent<PlayerCamera>();
        if (oldFollow != null) { oldFollow.enabled = false; Changed(oldFollow); }
        UniversalAdditionalCameraData data = camera.GetComponent<UniversalAdditionalCameraData>();
        if (data != null) { data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; Changed(data); }
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.orthographic = true;
        camera.backgroundColor = new Color32(3, 19, 48, 255);
        camera.clearFlags = CameraClearFlags.SolidColor;

        var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layer = tags.FindProperty("layers").GetArrayElementAtIndex(TerrainLayer);
        if (layer.stringValue != "" && layer.stringValue != "Reef Terrain")
            throw new InvalidOperationException("Physics layer 9 is already used by another system.");
        layer.stringValue = "Reef Terrain";
        tags.ApplyModifiedProperties();

        GameObject prior = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
        if (prior != null) Undo.DestroyObjectImmediate(prior);
        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build reference reef");
        Sprite sprite = ImportImage();
        var visual = new GameObject("Reference panorama - original pixels, world anchored");
        visual.transform.SetParent(root.transform, false);
        Vector2 center = World(layout.width * 0.5f, layout.height * 0.5f);
        visual.transform.position = new Vector3(center.x, center.y, 5f);
        SpriteRenderer renderer = visual.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerName = "Background";
        renderer.sortingOrder = 0;
        renderer.sharedMaterial = UnlitMaterial();
        AddPassages(root.transform, sprite.texture, renderer.sharedMaterial);

        var terrain = new GameObject("Terrain - editable traced rock colliders");
        terrain.transform.SetParent(root.transform, false);
        foreach (Region region in layout.polygons)
        {
            var item = new GameObject(region.name);
            item.transform.SetParent(terrain.transform, false);
            item.layer = TerrainLayer;
            item.tag = "Bound";
            var collider = item.AddComponent<PolygonCollider2D>();
            collider.points = region.points.Select(p => World(p.x, p.y)).ToArray();
        }
        Rect bounds = new Rect(World(0, layout.height), new Vector2(layout.width, layout.height) / layout.pixelsPerUnit);
        AddBoundary(root.transform, "Boundary - left", new Vector2(bounds.xMin - 0.5f, bounds.center.y), new Vector2(1, bounds.height + 2));
        AddBoundary(root.transform, "Boundary - right", new Vector2(bounds.xMax + 0.5f, bounds.center.y), new Vector2(1, bounds.height + 2));
        AddBoundary(root.transform, "Boundary - surface", new Vector2(bounds.center.x, bounds.yMax + 0.5f), new Vector2(bounds.width, 1));
        AddBoundary(root.transform, "Boundary - seabed", new Vector2(bounds.center.x, bounds.yMin - 0.5f), new Vector2(bounds.width, 1));

        var movement = scene.GetRootGameObjects().First(g => g.name == "Melvin").GetComponent<StoryMovement>();
        movement.gameObject.SetActive(true);
        movement.transform.position = new Vector3(0, 0, 1);
        Changed(movement.transform);
        Changed(movement.gameObject);
        var world = root.AddComponent<ReferenceReefWorld>();
        world.targetCamera = camera;
        world.playerMovement = movement;
        world.worldBounds = bounds;
        world.terrainLayers = 1 << TerrainLayer;
        world.playCameraSize = 5.5f;
        world.overview = false;
        world.ResetSafePosition();
        world.FrameCamera(true);
        Changed(camera);
        Changed(camera.transform);
        Physics2D.SyncTransforms();
        PlaceFish(scene);
        PlaceCrabs(scene);
        AddControlHint(root.transform);
        ConfigurePresentation(world);
        Physics2D.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the reference reef.");
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.in2DMode = true;
            SceneView.lastActiveSceneView.Frame(new Bounds(new Vector3(center.x, center.y, 0), new Vector3(bounds.width, bounds.height, 1)), true);
        }
        File.WriteAllText(Output + "installation.txt", "Reference reef installed in " + scene.path + "\n" +
            "Original reference image: " + ImagePath + "\nWorld units: " + bounds + "\n" +
            "Rock polygon objects: " + layout.polygons.Length + "\n" +
            "Image is unmodified and world anchored. Thin ornamental columns are non-solid.\n" +
            "Original scenery is disabled and retained. Saved scene backup: " + backup + "\n" +
            "WASD swim / Space boost / Left click bubbles / M whole-map overview.\n");
        Debug.Log("Reference reef saved: original image and matching editable terrain, with open swimming routes.");
    }

    private static Sprite ImportImage()
    {
        AssetDatabase.ImportAsset(ImagePath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(ImagePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = layout.pixelsPerUnit;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(ImagePath);
    }

    private static Material UnlitMaterial()
    {
        const string path = "Assets/Textures/ReferenceReef/Reference Reef Unlit.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Reference Reef/Environment");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    private static void AddBoundary(Transform parent, string name, Vector2 center, Vector2 size)
    {
        var item = new GameObject(name);
        item.transform.SetParent(parent, false);
        item.transform.position = center;
        item.layer = TerrainLayer;
        item.tag = "Bound";
        item.AddComponent<BoxCollider2D>().size = size;
    }

    // The source JPG stays intact. Small water tiles open only the selected
    // connector walls, using nearby water from the same depth in the reference.
    private static void AddPassages(Transform parent, Texture2D texture, Material material)
    {
        if (layout.passages == null || layout.passages.Length == 0) return;
        const string folder = "Assets/Textures/ReferenceReef/Passages";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Textures/ReferenceReef", "Passages");
        var group = new GameObject("Open water passages - small local rock openings");
        group.transform.SetParent(parent, false);
        for (int i = 0; i < layout.passages.Length; i++)
        {
            Passage passage = layout.passages[i];
            float sampleWidth = passage.sampleWidth > 0 ? passage.sampleWidth : passage.width;
            float sampleHeight = passage.sampleHeight > 0 ? passage.sampleHeight : passage.height;
            Rect sample = new Rect(passage.sampleX, layout.height - passage.sampleY - sampleHeight,
                sampleWidth, sampleHeight);
            var sprite = Sprite.Create(texture, sample, new Vector2(0.5f, 0.5f), layout.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            string path = folder + "/Water passage " + i.ToString("D2") + ".asset";
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing == null) AssetDatabase.CreateAsset(sprite, path);
            else
            {
                EditorUtility.CopySerialized(sprite, existing);
                UnityEngine.Object.DestroyImmediate(sprite);
                sprite = existing;
                EditorUtility.SetDirty(sprite);
            }
            var opening = new GameObject(passage.name);
            opening.transform.SetParent(group.transform, false);
            Vector2 point = World(passage.x + passage.width * 0.5f, passage.y + passage.height * 0.5f);
            opening.transform.position = new Vector3(point.x, point.y, 4f);
            opening.transform.localScale = new Vector3(passage.width / sampleWidth, passage.height / sampleHeight, 1);
            var renderer = opening.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            string materialPath = folder + "/Water passage " + i.ToString("D2") + ".mat";
            Material water = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (water == null)
            {
                water = new Material(Shader.Find("Reference Reef/Water Passage"));
                AssetDatabase.CreateAsset(water, materialPath);
            }
            water.SetVector("_SampleRect", new Vector4(sample.x / layout.width, sample.y / layout.height,
                sample.width / layout.width, sample.height / layout.height));
            water.SetVector("_PatchSize", new Vector4(passage.width, passage.height, 0, 0));
            EditorUtility.SetDirty(water);
            renderer.sharedMaterial = water;
            renderer.sortingLayerName = "Background";
            renderer.sortingOrder = 1;
            if (passage.waterStart != null && passage.waterEnd != null)
            {
                water.SetVector("_WaterPoints", new Vector4(passage.waterStart.x / layout.width,
                    1f - passage.waterStart.y / layout.height, passage.waterEnd.x / layout.width,
                    1f - passage.waterEnd.y / layout.height));
                water.SetFloat("_MatchWater", 1f);
                water.SetFloat("_Vertical", passage.height > passage.width ? 1f : 0f);
            }
            if (passage.openingTriangles != null && passage.openingTriangles.Length > 0)
            {
                UnityEngine.Object.DestroyImmediate(renderer);
                opening.transform.position = new Vector3(0, 0, 4);
                opening.transform.localScale = Vector3.one;
                var vertices = new Vector3[passage.openingTriangles.Length * 3];
                var uv = new Vector2[vertices.Length];
                var colors = new Color[vertices.Length];
                var triangles = new int[vertices.Length];
                for (int t = 0; t < passage.openingTriangles.Length; t++)
                {
                    WaterTriangle triangle = passage.openingTriangles[t];
                    PixelPoint[] points = { triangle.a, triangle.b, triangle.c };
                    for (int v = 0; v < 3; v++)
                    {
                        int vertex = t * 3 + v;
                        PixelPoint pointOnMap = points[v];
                        vertices[vertex] = World(pointOnMap.x, pointOnMap.y);
                        float u = (pointOnMap.x - passage.x) / passage.width;
                        float y = 1f - (pointOnMap.y - passage.y) / passage.height;
                        uv[vertex] = new Vector2((sample.x + u * sample.width) / layout.width,
                            (sample.y + y * sample.height) / layout.height);
                        colors[vertex] = Color.white;
                        triangles[vertex] = vertex;
                    }
                }
                var mesh = new Mesh { name = passage.name, vertices = vertices, uv = uv, colors = colors, triangles = triangles };
                mesh.RecalculateBounds();
                string meshPath = folder + "/Water passage " + i.ToString("D2") + " mesh.asset";
                Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (existingMesh == null) AssetDatabase.CreateAsset(mesh, meshPath);
                else
                {
                    EditorUtility.CopySerialized(mesh, existingMesh);
                    UnityEngine.Object.DestroyImmediate(mesh);
                    mesh = existingMesh;
                    EditorUtility.SetDirty(mesh);
                }
                opening.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer meshRenderer = opening.AddComponent<MeshRenderer>();
                water.SetTexture("_MainTex", texture);
                meshRenderer.sharedMaterial = water;
                meshRenderer.sortingLayerName = "Background";
                meshRenderer.sortingOrder = 1;
            }
            EditorUtility.SetDirty(water);
        }
    }

    private static Vector2 FindClear(Vector2 desired, float radius)
    {
        for (int ring = 0; ring <= 24; ring++)
            for (int i = 0; i < (ring == 0 ? 1 : 24); i++)
            {
                float angle = i * Mathf.PI * 2 / 24;
                Vector2 point = desired + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (ring * 0.25f);
                if (Physics2D.OverlapCircle(point, radius, 1 << TerrainLayer) == null) return point;
            }
        throw new InvalidOperationException("Could not find an open spawn near " + desired);
    }

    private static void PlaceFish(Scene scene)
    {
        Vector2[] sites = { new Vector2(365, 210), new Vector2(560, 100), new Vector2(860, 160),
            new Vector2(1070, 110), new Vector2(1430, 140), new Vector2(1550, 370),
            new Vector2(1470, 440), new Vector2(1460, 855), new Vector2(1560, 670),
            new Vector2(1280, 700), new Vector2(1120, 530), new Vector2(930, 780),
            new Vector2(785, 700), new Vector2(660, 475), new Vector2(560, 600),
            new Vector2(410, 765), new Vector2(290, 690), new Vector2(105, 630), new Vector2(125, 780) };
        int index = 0;
        foreach (GameObject root in scene.GetRootGameObjects().Where(g => g.name.StartsWith("Poppy")))
        {
            EatableMovement fish = root.GetComponentInChildren<EatableMovement>(true);
            if (fish == null) continue;
            Vector2 pixel = sites[index++ % sites.Length];
            PositionFish(root, fish, FindClear(World(pixel.x, pixel.y), 0.9f));
        }
        GameObject opening = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Opening Characters");
        if (opening == null) return;
        index = 0;
        foreach (EatableMovement fish in opening.GetComponentsInChildren<EatableMovement>(true))
        {
            Transform prefabRoot = fish.transform;
            while (prefabRoot.parent != null && prefabRoot.parent != opening.transform) prefabRoot = prefabRoot.parent;
            PositionFish(prefabRoot.gameObject, fish, FindClear(World(index++ == 0 ? 280 : 395, 230), 0.9f));
        }
    }

    private static void PositionFish(GameObject root, EatableMovement fish, Vector2 point)
    {
        root.transform.position += new Vector3(point.x, point.y, 1) - fish.transform.position;
        fish.enabled = false;
        fish.immune = false;
        if (fish.trail != null) { fish.trail.emitting = false; fish.trail.Clear(); Changed(fish.trail); }
        var swimmer = fish.GetComponent<ReferenceReefSwimmer>();
        if (swimmer == null) swimmer = fish.gameObject.AddComponent<ReferenceReefSwimmer>();
        swimmer.terrainLayers = 1 << TerrainLayer;
        Changed(root.transform);
        Changed(fish);
    }

    private static void PlaceCrabs(Scene scene)
    {
        int index = 0;
        foreach (CrabPatrol crab in UnityEngine.Object.FindObjectsOfType<CrabPatrol>())
        {
            float x = index++ == 0 ? 306 : 445;
            float y = index == 1 ? 299 : 277;
            SpriteRenderer sprite = crab.GetComponent<SpriteRenderer>();
            Vector2 point = World(x, y);
            crab.transform.position = new Vector3(point.x, point.y + sprite.bounds.extents.y, 1);
            crab.halfWidth = 0.45f;
            Changed(crab.transform);
            Changed(crab);
        }
    }

    private static void AddControlHint(Transform parent)
    {
        var canvasObject = new GameObject("Reef controls", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
        canvasObject.transform.SetParent(parent, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 2;
        var scaler = canvasObject.GetComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1672, 941);
        var label = new GameObject("Controls", typeof(RectTransform), typeof(UnityEngine.UI.Text));
        label.transform.SetParent(canvasObject.transform, false);
        var rect = label.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0);
        rect.pivot = new Vector2(0.5f, 0);
        rect.anchoredPosition = new Vector2(0, 12);
        rect.sizeDelta = new Vector2(900, 25);
        var text = label.GetComponent<UnityEngine.UI.Text>();
        text.text = "WASD  SWIM     SPACE  BOOST     CLICK  BUBBLES     M  MAP     F  FIND ME";
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 16;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.72f, 0.93f, 1, 0.8f);
        text.raycastTarget = false;
    }

    [MenuItem("Tools/Codex/Reference Reef/Verify Geometry And Capture")]
    public static void Verify() { ReferenceReefValidation.Verify(); }

    [MenuItem("Tools/Codex/Reference Reef/Apply Dark Mood And Player Focus")]
    public static void ApplyPresentation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before saving presentation changes.");
        var world = UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();
        if (world == null || world.gameObject.scene.path != "Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Open the reference reef Level 1 scene.");
        ConfigurePresentation(world);
        EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
        AssetDatabase.SaveAssets();
        Save();
        SceneView.RepaintAll();
    }

    private static void ConfigurePresentation(ReferenceReefWorld world)
    {
        world.playCameraSize = 5.5f;
        world.overview = false;
        world.targetCamera.ResetAspect();
        world.playerMovement.gameObject.SetActive(true);
        world.playerMovement.transform.position = new Vector3(0, 0, 1);
        if (world.GetComponent<ReferenceReefPlayerLocator>() == null)
            world.gameObject.AddComponent<ReferenceReefPlayerLocator>();
        foreach (SpriteRenderer playerSprite in world.playerMovement.GetComponentsInChildren<SpriteRenderer>(true))
        {
            playerSprite.color = Color.white;
            Changed(playerSprite);
        }
        Shader environment = Shader.Find("Reference Reef/Environment");
        if (environment == null) throw new InvalidOperationException("Reef environment shader was not imported.");
        foreach (Renderer renderer in world.GetComponentsInChildren<Renderer>(true))
        {
            Material material = renderer.sharedMaterial;
            if (material == null) continue;
            if (renderer.name.StartsWith("Reference panorama")) material.shader = environment;
            if (!material.shader.name.StartsWith("Reference Reef/")) continue;
            material.SetColor("_EnvironmentTint", new Color(0.60f, 0.69f, 0.82f, 1f));
            material.SetFloat("_Exposure", 0.82f);
            material.SetFloat("_Saturation", 0.78f);
            material.SetFloat("_Vignette", 0.22f);
            EditorUtility.SetDirty(material);
        }
        foreach (UnityEngine.UI.Text hint in world.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            if (hint.name == "Controls")
                hint.text = "WASD  SWIM     SPACE  BOOST     CLICK  BUBBLES     M  MAP     F  FIND ME";
        world.ResetSafePosition();
        world.FrameCamera(true);
        Changed(world);
        Changed(world.playerMovement.gameObject);
        Changed(world.playerMovement.transform);
        Changed(world.targetCamera);
        Changed(world.targetCamera.transform);
    }

    public static void Save()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Save the reference level outside Play mode.");
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Level 1.");
    }

    public static void Overview()
    {
        var world = UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();
        if (world == null) throw new InvalidOperationException("Install the reef first.");
        world.overview = !world.overview;
        world.FrameCamera(true);
    }

    public static void CaptureGame()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Capture requires an unpaused running game.");
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "gameplay-live.png"));
    }
}
