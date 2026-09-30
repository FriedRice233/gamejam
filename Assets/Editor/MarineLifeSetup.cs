using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Adds a small optional food population using the game's existing feeding code.
[InitializeOnLoad]
public static class MarineLifeSetup
{
    public const string RootName = "Edible Marine Life";
    public const string Output = "ArtDirection/marine-life-v01/";
    private const string Art = "Assets/Graphics/MarineLife/";
    private const string Prefabs = "Assets/Prefabs/MarineLife/";
    private const string Animations = "Assets/Animations/MarineLife/";
    private const string Commands = "Library/MarineLifeCommands/";
    private static readonly string[] Species = { "Shrimp", "Hermit-Crab", "Scallop" };
    private static double nextPoll;

    [Serializable] private class Request { public string id; public string command; }
    [Serializable] private class Response { public string id; public bool success; public string message; }

    static MarineLifeSetup() { EditorApplication.update += Poll; }

    private static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        nextPoll = EditorApplication.timeSinceStartup + 0.5;
        string path = Commands + "request.json";
        if (!File.Exists(path)) return;
        var response = new Response();
        try
        {
            var request = JsonUtility.FromJson<Request>(File.ReadAllText(path));
            File.Delete(path);
            response.id = request.id;
            switch (request.command)
            {
                case "install": Install(); break;
                case "validate": Validate(); break;
                case "validateRuntime": MarineLifeRuntimeValidation.Verify(); break;
                case "capture": Capture(); break;
                case "remove": Remove(); break;
                default: throw new ArgumentException("Unknown marine-life command.");
            }
            response.success = true;
            response.message = "Completed: " + request.command;
        }
        catch (Exception error) { response.message = error.ToString(); }
        File.WriteAllText(Commands + "response.json", JsonUtility.ToJson(response, true));
    }

    private static void RequireScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Open Level 1 outside Play Mode first.");
        if (scene.isDirty) throw new InvalidOperationException("Save pending scene changes before installing marine life.");
    }

    [MenuItem("Tools/Codex/Marine Life/Add Three Edible Species")]
    public static void Install()
    {
        RequireScene();
        if (GameObject.Find(RootName) != null) { Validate(); return; }
        Directory.CreateDirectory(Output + "originals");
        File.Copy(SceneManager.GetActiveScene().path, Output + "originals/scene-before-add.unity", true);
        Directory.CreateDirectory(Art);
        Directory.CreateDirectory(Prefabs);
        Directory.CreateDirectory(Animations);
        foreach (string id in Species) File.Copy(Output + "atlases/" + id + ".png", Art + id + ".png", true);
        AssetDatabase.Refresh();
        foreach (string id in Species)
        {
            Sprite[] sprites = ImportSprites(id);
            AnimatorController controller = MakeController(id, sprites);
            MakePrefab(id, sprites[0], controller);
        }
        AssetDatabase.SaveAssets();
        var group = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(group, "Add edible marine life");
        try
        {
            Place(group.transform, "Shrimp", new Vector2(420, 225), false, false);
            Place(group.transform, "Shrimp", new Vector2(1075, 495), false, true);
            Place(group.transform, "Hermit-Crab", new Vector2(338, 265), true, false);
            Place(group.transform, "Hermit-Crab", new Vector2(726, 338), true, true);
            Place(group.transform, "Scallop", new Vector2(420, 295), true, false);
            Place(group.transform, "Scallop", new Vector2(835, 550), true, true);
            Validate();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(group);
            throw;
        }
    }

    private static Sprite[] ImportSprites(string id)
    {
        string path = Art + id + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 160;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 1024;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.spritesheet = Enumerable.Range(0, 8).Select(i => new SpriteMetaData
        {
            name = id + "_" + i,
            rect = new Rect((i % 4) * 256, 256 - (i / 4) * 256, 256, 256),
            alignment = (int)SpriteAlignment.Center,
            pivot = new Vector2(0.5f, 0.5f)
        }).ToArray();
        importer.SaveAndReimport();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(s => s.name).ToArray();
        if (sprites.Length != 8) throw new InvalidOperationException("Expected eight sprites: " + id);
        return sprites;
    }

    private static AnimationClip MakeClip(string id, string direction, Sprite[] sprites, int start)
    {
        string path = Animations + id + " " + direction + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.frameRate = 6;
        var keys = Enumerable.Range(0, 5).Select(i => new ObjectReferenceKeyframe
        {
            time = i / 6f, value = sprites[start + i % 4]
        }).ToArray();
        AnimationUtility.SetObjectReferenceCurve(clip, new EditorCurveBinding
        {
            path = "", type = typeof(SpriteRenderer), propertyName = "m_Sprite"
        }, keys);
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimatorController MakeController(string id, Sprite[] sprites)
    {
        string path = Animations + id + ".controller";
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (existing != null) return existing;
        var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        controller.AddParameter("Horizontal", AnimatorControllerParameterType.Float);
        controller.AddParameter("Vertical", AnimatorControllerParameterType.Float);
        var machine = controller.layers[0].stateMachine;
        AnimationClip rightClip = MakeClip(id, "Right", sprites, 0);
        AnimationClip leftClip = MakeClip(id, "Left", sprites, 4);
        var idle = machine.AddState("Idle"); idle.motion = rightClip;
        var right = machine.AddState("Walk Right"); right.motion = rightClip;
        var left = machine.AddState("Walk Left"); left.motion = leftClip;
        machine.defaultState = idle;
        var toRight = machine.AddAnyStateTransition(right);
        toRight.hasExitTime = false; toRight.duration = 0; toRight.canTransitionToSelf = false;
        toRight.AddCondition(AnimatorConditionMode.Greater, 0.02f, "Horizontal");
        var toLeft = machine.AddAnyStateTransition(left);
        toLeft.hasExitTime = false; toLeft.duration = 0; toLeft.canTransitionToSelf = false;
        toLeft.AddCondition(AnimatorConditionMode.Less, -0.02f, "Horizontal");
        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static void MakePrefab(string id, Sprite sprite, AnimatorController controller)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Poppy.prefab");
        var root = UnityEngine.Object.Instantiate(source);
        root.name = id;
        try
        {
            var fish = root.GetComponentInChildren<EatableMovement>(true);
            Transform body = fish.transform;
            var unusedAnimator = root.GetComponent<Animator>();
            if (unusedAnimator != null && unusedAnimator != fish.animator) UnityEngine.Object.DestroyImmediate(unusedAnimator);
            body.name = id + " Body";
            root.transform.position = Vector3.zero;
            body.localPosition = Vector3.zero;
            body.localScale = Vector3.one * (id == "Shrimp" ? 0.9f : 0.85f);
            fish.enabled = false;
            fish.immune = false;
            fish.health.maxHealth = fish.health.currentHealth = 1;
            fish.fish = body.gameObject;
            fish.animator.runtimeAnimatorController = controller;
            fish.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            fish.trail.emitting = false;
            fish.trail.enabled = false;
            var renderer = body.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.white;
            // Keep the game's existing sprite sorting layer.
            renderer.sortingLayerID = source.GetComponentInChildren<EatableMovement>(true).GetComponent<SpriteRenderer>().sortingLayerID;
            body.gameObject.tag = "Eatable";
            fish.rb.gravityScale = 0;
            fish.rb.bodyType = id == "Shrimp" ? RigidbodyType2D.Dynamic : RigidbodyType2D.Kinematic;
            fish.rb.useFullKinematicContacts = true;
            var shape = body.GetComponent<BoxCollider2D>();
            shape.isTrigger = false;
            shape.size = id == "Shrimp" ? new Vector2(1.05f, 0.53f) : new Vector2(1.15f, 0.96f);
            shape.offset = id == "Shrimp" ? new Vector2(0, -0.12f) : new Vector2(0, -0.04f);
            if (id == "Shrimp")
            {
                var swimmer = body.gameObject.AddComponent<ReferenceReefSwimmer>();
                swimmer.swimRadius = 2.2f;
                swimmer.swimSpeed = 0.8f;
                swimmer.terrainLayers = 1 << 9;
            }
            else if (id == "Hermit-Crab")
            {
                var patrol = body.gameObject.AddComponent<CrabPatrol>();
                patrol.halfWidth = 0.25f;
                patrol.speed = 0.12f;
            }
            PrefabUtility.SaveAsPrefabAsset(root, Prefabs + id + ".prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static Vector2 World(Vector2 pixel) { return new Vector2((pixel.x - 320) / 16, (225 - pixel.y) / 16); }

    private static void Place(Transform parent, string id, Vector2 pixel, bool ground, bool left)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + id + ".prefab"));
        instance.transform.SetParent(parent, false);
        instance.name = id + (left ? " 02" : " 01");
        var fish = instance.GetComponentInChildren<EatableMovement>();
        var shape = fish.GetComponent<BoxCollider2D>();
        Vector2 desired = World(pixel);
        bool placed = false;
        for (int trial = 0; trial < 40 && !placed; trial++)
        {
            float offset = (trial / 2 + 1) * 0.18f * (trial % 2 == 0 ? 1 : -1);
            Vector2 point = desired + new Vector2(trial == 0 ? 0 : offset, 0);
            if (ground)
            {
                var hit = Physics2D.Raycast(point, Vector2.down, 12, 1 << 9);
                if (hit.collider == null || hit.normal.y < 0.8f) continue;
                float sy = fish.transform.lossyScale.y;
                point.y = hit.point.y + (shape.size.y / 2 - shape.offset.y) * sy + 0.055f;
                var patrol = fish.GetComponent<CrabPatrol>();
                if (patrol != null)
                {
                    var a = Physics2D.Raycast(hit.point + new Vector2(-0.65f, 0.6f), Vector2.down, 0.85f, 1 << 9);
                    var b = Physics2D.Raycast(hit.point + new Vector2(0.65f, 0.6f), Vector2.down, 0.85f, 1 << 9);
                    if (a.collider == null || b.collider == null || Mathf.Abs(a.point.y - b.point.y) > 0.2f) continue;
                }
            }
            else if (Physics2D.OverlapCircle(point, 0.85f, 1 << 9) != null) continue;
            instance.transform.position = new Vector3(point.x, point.y, 1);
            Physics2D.SyncTransforms();
            if (TerrainOverlap(shape)) continue;
            placed = true;
        }
        if (!placed) throw new InvalidOperationException("No safe placement for " + instance.name + " near " + pixel);
        var crab = fish.GetComponent<CrabPatrol>();
        if (crab != null) { crab.startLeft = left; PrefabUtility.RecordPrefabInstancePropertyModifications(crab); }
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
    }

    public static bool TerrainOverlap(Collider2D shape)
    {
        var filter = new ContactFilter2D(); filter.SetLayerMask(1 << 9); filter.useTriggers = false;
        var hits = new Collider2D[16];
        int count = shape.OverlapCollider(filter, hits);
        for (int i = 0; i < count; i++)
        {
            var distance = shape.Distance(hits[i]);
            if (distance.isOverlapped && distance.distance < -0.002f) return true;
        }
        return false;
    }

    [MenuItem("Tools/Codex/Marine Life/Validate Added Creatures")]
    public static void Validate()
    {
        var root = GameObject.Find(RootName);
        if (root == null) throw new InvalidOperationException("Marine-life group not installed.");
        var creatures = root.GetComponentsInChildren<EatableMovement>();
        if (creatures.Length != 6) throw new InvalidOperationException("Expected two creatures per species.");
        var report = new StringBuilder("Marine life validation - " + DateTime.UtcNow.ToString("o") + "\n");
        Physics2D.SyncTransforms();
        foreach (var fish in creatures)
        {
            var renderer = fish.GetComponent<SpriteRenderer>();
            var shape = fish.GetComponent<Collider2D>();
            if (!fish.CompareTag("Eatable") || fish.GetComponent<Eatable>() == null || fish.immune || fish.enabled ||
                fish.health == null || fish.health.currentHealth != 1 || fish.rb == null || shape == null || shape.isTrigger ||
                fish.audioS == null || fish.bite == null || fish.blood == null || fish.collisionEffect == null ||
                renderer.sprite == null || fish.animator.runtimeAnimatorController == null || TerrainOverlap(shape))
                throw new InvalidOperationException("Invalid edible creature: " + fish.name);
            foreach (AnimationClip clip in fish.animator.runtimeAnimatorController.animationClips.Distinct())
                foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                    foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, binding))
                        if (!(key.value is Sprite)) throw new InvalidOperationException("Missing sprite key in " + clip.name);
            report.AppendLine("PASS " + fish.name + " at " + fish.transform.position + ": edible, 1 HP, complete references, clear of terrain");
        }
        File.WriteAllText(Output + "validation.txt", report.ToString());
    }

    private static void Capture()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) throw new InvalidOperationException("Capture requires running Play Mode.");
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "gameplay.png"));
    }

    [MenuItem("Tools/Codex/Marine Life/Remove Added Population")]
    public static void Remove()
    {
        RequireScene();
        var root = GameObject.Find(RootName);
        if (root == null) return;
        Undo.DestroyObjectImmediate(root);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
    }
}
