#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class RegrowthMonsterArtValidation
{
    internal static bool Running;

    [MenuItem("Tools/Codex/Regrowth/Capture Monster Gameplay Views")]
    public static void CaptureGameplay()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || Running)
            throw new InvalidOperationException("Gameplay capture requires unpaused Play Mode with no monster validation running.");
        if (SceneManager.GetActiveScene().name != "Level")
            throw new InvalidOperationException("Gameplay capture requires the running Level scene.");
        RegrowthMonsterGameplayCapture.Capture();
    }

    [MenuItem("Tools/Codex/Regrowth/Verify Live Monster Artwork")]
    public static void RunLive()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Monster artwork validation requires unpaused Play Mode.");
        if (SceneManager.GetActiveScene().name != "Level")
            throw new InvalidOperationException("Monster artwork validation requires the running Level scene.");
        if (Running) throw new InvalidOperationException("Monster artwork validation is already running.");
        var host = new GameObject("Temporary monster artwork validation");
        host.hideFlags = HideFlags.HideAndDontSave;
        try { Running = true; host.AddComponent<RegrowthMonsterArtValidationRunner>().Begin(); }
        catch { Running = false; UnityEngine.Object.DestroyImmediate(host); throw; }
    }
}

// A synchronous scene observer: no yield, combat method, actor teleport or pose
// refresh is performed while the existing game/controller flags are suspended.
internal static class RegrowthMonsterGameplayCapture
{
    sealed class DepthRendererSnapshot
    {
        public Renderer renderer;
        public bool enabled;
        public MaterialPropertyBlock properties = new MaterialPropertyBlock();
        public DepthRendererSnapshot(Renderer target)
        { renderer = target; enabled = target.enabled; target.GetPropertyBlock(properties); }
        public void Restore()
        { if (renderer != null) { renderer.enabled = enabled; renderer.SetPropertyBlock(properties); } }
    }

    public static void Capture()
    {
        var game = UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        if (game == null || game.actor == null || game.gameCamera == null)
            throw new InvalidOperationException("Live RegrowthGame, actor and game camera are required.");
        var enemies = UnityEngine.Object.FindObjectsOfType<RegrowthEnemy>();
        var subjects = new Transform[4];
        subjects[0] = game.actor;
        foreach (var enemy in enemies)
            if (enemy.kind >= 4 && enemy.kind <= 6) subjects[enemy.kind - 3] = enemy.transform;
        for (int i = 0; i < subjects.Length; i++)
            if (subjects[i] == null) throw new InvalidOperationException("Live capture is missing subject slot " + i + ". Start a fresh Level with both elites and the whale.");

        var camera = game.gameCamera;
        Vector3 position = camera.transform.position;
        Quaternion rotation = camera.transform.rotation;
        float size = camera.orthographicSize, aspect = camera.aspect, timeScale = Time.timeScale;
        Rect cameraRect = camera.rect;
        RenderTexture cameraTarget = camera.targetTexture, previousActive = RenderTexture.active;
        bool gameEnabled = game.enabled;
        var enemyEnabled = new bool[enemies.Length];
        for (int i = 0; i < enemies.Length; i++) enemyEnabled[i] = enemies[i].enabled;
        var depths = UnityEngine.Object.FindObjectsOfType<ReferenceReefDepth>();
        var layerPositions = new Dictionary<Transform, Vector3>();
        var renderers = new HashSet<Renderer>();
        foreach (var depth in depths)
        {
            if (depth.layers != null)
                foreach (var layer in depth.layers)
                    if (layer != null && layer.root != null && !layerPositions.ContainsKey(layer.root)) layerPositions.Add(layer.root, layer.root.position);
            if (depth.terrainArtwork != null) renderers.Add(depth.terrainArtwork);
            if (depth.depthRenderers != null) foreach (var renderer in depth.depthRenderers) if (renderer != null) renderers.Add(renderer);
            if (depth.passageArtwork != null) foreach (var renderer in depth.passageArtwork) if (renderer != null) renderers.Add(renderer);
        }
        var depthSnapshots = new List<DepthRendererSnapshot>();
        foreach (var renderer in renderers) depthSnapshots.Add(new DepthRendererSnapshot(renderer));
        RenderTexture target = null;
        Texture2D pixels = null;
        var report = new StringBuilder("Actual Level gameplay capture - " + DateTime.UtcNow.ToString("o") + "\n");
        string[] names = { "spawn", "charger", "crab", "whale" };
        try
        {
            Time.timeScale = 0f; game.enabled = false;
            foreach (var enemy in enemies) enemy.enabled = false;
            target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            pixels = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            camera.targetTexture = target; camera.aspect = 1600f / 900f; camera.rect = new Rect(0, 0, 1, 1);
            // Maintain ordinary gameplay framing even if capture begins in map view.
            camera.orthographicSize = size >= 4.5f && size <= 6f ? size : 5.2f;
            Directory.CreateDirectory("Logs/MonsterArt");
            for (int i = 0; i < subjects.Length; i++)
            {
                Vector3 subjectPosition = subjects[i].position;
                float halfHeight = camera.orthographicSize, halfWidth = halfHeight * camera.aspect;
                Vector3 center = subjectPosition;
                if (game.world.width >= halfWidth * 2f) center.x = Mathf.Clamp(center.x, game.world.xMin + halfWidth, game.world.xMax - halfWidth);
                if (game.world.height >= halfHeight * 2f) center.y = Mathf.Clamp(center.y, game.world.yMin + halfHeight, game.world.yMax - halfHeight);
                camera.transform.SetPositionAndRotation(new Vector3(center.x, center.y, position.z), rotation);
                foreach (var depth in depths) if (depth != null && depth.isActiveAndEnabled) depth.Refresh();
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); pixels.Apply();
                string path = "Logs/MonsterArt/gameplay-" + names[i] + ".png";
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                report.AppendLine(names[i] + ": subject=" + subjectPosition.ToString("F3") + "; camera=" + camera.transform.position.ToString("F3") +
                    "; orthographicSize=" + camera.orthographicSize.ToString("F2") + "; screenshot=" + path);
            }
            report.AppendLine("Captured the existing enemy poses and actual terrain without moving any actor or advancing simulation.");
        }
        finally
        {
            camera.targetTexture = cameraTarget; camera.transform.SetPositionAndRotation(position, rotation);
            camera.orthographicSize = size; camera.aspect = aspect; camera.rect = cameraRect;
            RenderTexture.active = previousActive;
            foreach (var layer in layerPositions) if (layer.Key != null) layer.Key.position = layer.Value;
            foreach (var renderer in depthSnapshots) renderer.Restore();
            game.enabled = gameEnabled;
            for (int i = 0; i < enemies.Length; i++) if (enemies[i] != null) enemies[i].enabled = enemyEnabled[i];
            Time.timeScale = timeScale;
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
        }
        report.AppendLine("Camera, depth layers/material property blocks, controller enabled flags and Time.timeScale restored.");
        File.WriteAllText("Logs/MonsterArt/gameplay-capture.txt", report.ToString());
        Debug.Log(report.ToString());
    }
}

// Editor-only, temporary observer. It never calls Damage, Hit, Bite or Defeat.
public sealed class RegrowthMonsterArtValidationRunner : MonoBehaviour
{
    const string Output = "Logs/MonsterArt/live-validation.txt";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    readonly StringBuilder report = new StringBuilder();
    readonly List<EnemySnapshot> savedEnemies = new List<EnemySnapshot>();
    readonly RegrowthEnemy[] representatives = new RegrowthEnemy[7];
    RegrowthGame game;
    Camera view;
    bool gameEnabled, menuOpen, snapshotTaken, completed, hostDestroyed;
    float originalTimeScale, cameraSize, cameraAspect;
    Vector3 actorPosition, cameraPosition;
    Rect worldBounds;
    Quaternion cameraRotation;
    Color cameraBackground;
    CameraClearFlags cameraClear;
    RenderTexture cameraTarget;
    int health, checks, failures;
    double wallStarted;

    sealed class FieldSnapshot
    {
        public object target;
        public FieldInfo[] fields;
        public object[] values;
        public FieldSnapshot(object value)
        {
            target = value;
            fields = value.GetType().GetFields(Fields);
            values = new object[fields.Length];
            for (int i = 0; i < fields.Length; i++) values[i] = fields[i].GetValue(target);
        }
        public void Restore()
        {
            for (int i = 0; i < fields.Length; i++)
                if (!fields[i].IsInitOnly) fields[i].SetValue(target, values[i]);
        }
    }

    sealed class TransformSnapshot
    {
        public Transform target;
        public Vector3 position, scale;
        public Quaternion rotation;
        public bool active;
        public TransformSnapshot(Transform item)
        { target = item; position = item.localPosition; rotation = item.localRotation; scale = item.localScale; active = item.gameObject.activeSelf; }
        public void Restore()
        {
            if (target == null) return;
            target.localPosition = position; target.localRotation = rotation; target.localScale = scale;
            target.gameObject.SetActive(active);
        }
    }

    sealed class RendererSnapshot
    {
        public Renderer target;
        public bool enabled;
        public Sprite sprite;
        public Color color, endColor;
        public float startWidth, endWidth;
        public bool flipX, flipY;
        public Vector3[] line;
        public RendererSnapshot(Renderer renderer)
        {
            target = renderer; enabled = renderer.enabled;
            if (renderer is SpriteRenderer body)
            { sprite = body.sprite; color = body.color; flipX = body.flipX; flipY = body.flipY; }
            if (renderer is LineRenderer stroke)
            { line = new Vector3[stroke.positionCount]; stroke.GetPositions(line); color = stroke.startColor; endColor = stroke.endColor; startWidth = stroke.startWidth; endWidth = stroke.endWidth; }
        }
        public void Restore()
        {
            if (target == null) return;
            target.enabled = enabled;
            if (target is SpriteRenderer body)
            { body.sprite = sprite; body.color = color; body.flipX = flipX; body.flipY = flipY; }
            if (target is LineRenderer stroke)
            { stroke.positionCount = line.Length; stroke.SetPositions(line); stroke.startColor = color; stroke.endColor = endColor; stroke.startWidth = startWidth; stroke.endWidth = endWidth; }
        }
    }

    sealed class EnemySnapshot
    {
        public RegrowthEnemy enemy;
        public bool enabled;
        public FieldSnapshot controller, visual;
        public TransformSnapshot[] transforms;
        public RendererSnapshot[] renderers;
        public Vector2 colliderOffset;
        public EnemySnapshot(RegrowthEnemy item)
        {
            enemy = item; enabled = item.enabled; controller = new FieldSnapshot(item);
            if (item.BodyCollider != null) colliderOffset = item.BodyCollider.offset;
            var appearance = item.GetComponent<RegrowthEnemyVisual>();
            if (appearance != null) visual = new FieldSnapshot(appearance);
            var hierarchy = item.GetComponentsInChildren<Transform>(true);
            transforms = Array.ConvertAll(hierarchy, part => new TransformSnapshot(part));
            renderers = Array.ConvertAll(item.GetComponentsInChildren<Renderer>(true), part => new RendererSnapshot(part));
        }
        public void Restore()
        {
            if (enemy == null) return;
            controller.Restore(); visual?.Restore();
            foreach (var transform in transforms) transform.Restore();
            foreach (var renderer in renderers) renderer.Restore();
            if (enemy.BodyCollider != null) enemy.BodyCollider.offset = colliderOffset;
            enemy.enabled = enabled;
        }
    }

    public void Begin()
    {
        wallStarted = EditorApplication.timeSinceStartup;
        report.AppendLine("Live monster artwork validation - " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Live scene instances are inspected. Controller updates and simulation are frozen; explicit visual-only calls do not advance gameplay.");
        Application.logMessageReceived += OnLog;
        EditorApplication.update += WatchForInterruption;
        AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, report + "RUNNING\n");
        StartCoroutine(Guard());
    }

    IEnumerator Guard()
    {
        IEnumerator tests = Tests();
        try
        {
            while (true)
            {
                bool more; object next = null;
                try { more = tests.MoveNext(); if (more) next = tests.Current; }
                catch (Exception error) { Fail("Validation exception: " + error); break; }
                if (!more) break;
                yield return next;
            }
        }
        finally
        {
            try { (tests as IDisposable)?.Dispose(); }
            catch (Exception error) { Fail("Coroutine cleanup error: " + error); }
            Complete();
        }
    }

    IEnumerator Tests()
    {
        try
        {
            CaptureAndFreeze();
            CheckRoster();
            for (int kind = 0; kind < representatives.Length; kind++)
            {
                var enemy = representatives[kind];
                if (enemy == null) continue;
                CheckEnemy(enemy);
                if (kind != 1) CheckVisual(enemy);
            }
            var poses = new int[7]; var flips = new bool[7];
            for (int kind = 0; kind < 7; kind++)
            {
                var visual = representatives[kind]?.GetComponent<RegrowthEnemyVisual>();
                if (visual == null) continue;
                poses[kind] = visual.CurrentPose; flips[kind] = visual.FacingLeft;
                visual.TickVisual(.75f, Vector2.left * 3f);
                Check(visual.CurrentPose == poses[kind] && visual.FacingLeft == flips[kind], "kind " + kind + " ignores visual advancement while Time.timeScale is zero");
            }
            yield return new WaitForSecondsRealtime(.3f);
            for (int kind = 0; kind < 7; kind++)
            {
                var visual = representatives[kind]?.GetComponent<RegrowthEnemyVisual>();
                if (visual != null) Check(visual.CurrentPose == poses[kind] && visual.FacingLeft == flips[kind], "kind " + kind + " remains frozen over real elapsed frames");
            }
            CheckMenu();
            CaptureRoster(false);
            CaptureRoster(true);
            Check(game.Health == health && Vector3.Distance(game.actor.position, actorPosition) < .0001f,
                "Player health and position remained unchanged throughout validation");
        }
        finally { Restore(); }
    }

    void CaptureAndFreeze()
    {
        game = FindObjectOfType<RegrowthGame>();
        if (game == null || game.actor == null || game.Phase != RegrowthPhase.Playing)
            throw new InvalidOperationException("A live Playing RegrowthGame and actor are required.");
        if (game.PendingUpgrades != 0) throw new InvalidOperationException("Finish the pending upgrade selection before visual validation.");
        view = game.gameCamera != null ? game.gameCamera : Camera.main;
        if (view == null) throw new InvalidOperationException("Game camera is missing.");
        originalTimeScale = Time.timeScale; gameEnabled = game.enabled; menuOpen = game.MenuOpen;
        health = game.Health; actorPosition = game.actor.position;
        worldBounds = game.world;
        cameraPosition = view.transform.position; cameraRotation = view.transform.rotation;
        cameraSize = view.orthographicSize; cameraAspect = view.aspect; cameraTarget = view.targetTexture;
        cameraBackground = view.backgroundColor; cameraClear = view.clearFlags;
        foreach (var enemy in FindObjectsOfType<RegrowthEnemy>()) savedEnemies.Add(new EnemySnapshot(enemy));
        snapshotTaken = true;
        Time.timeScale = 0f; game.enabled = false;
        foreach (var item in savedEnemies) item.enemy.enabled = false;
        report.AppendLine("Snapshot: controllers=" + savedEnemies.Count + "; health=" + health + "; timeScale=" + originalTimeScale + "; menuOpen=" + menuOpen);
    }

    void CheckRoster()
    {
        var counts = new int[7];
        foreach (var snapshot in savedEnemies)
        {
            var enemy = snapshot.enemy;
            if (enemy.kind == RegrowthPrismShark.Kind)
            {
                Check(enemy.sizeTier == 9 && enemy.PrismShark != null, "Prism shark has its dedicated elite behavior");
                CheckEnemy(enemy);
                continue; // Its two-beat casts are covered by RegrowthPrismSharkValidation.
            }
            if (enemy.kind < 0 || enemy.kind > 6) { Fail("Unexpected enemy kind " + enemy.kind); continue; }
            counts[enemy.kind]++;
            if (representatives[enemy.kind] == null) representatives[enemy.kind] = enemy;
            Check(enemy.sizeTier == (enemy.kind < 4 ? 4 : 9), enemy.name + " has the intended normal/inedible elite size tier");
        }
        Check(game.enemyArt != null && game.enemyArt.Length >= 7, "Original seven monster slots remain available alongside added elites");
        if (game.enemyArt == null || game.enemyArt.Length < 7) throw new InvalidOperationException("The original seven art slots are required for per-kind checks.");
        for (int kind = 0; kind < 7; kind++)
            Check(counts[kind] > 0 && (kind < 4 || counts[kind] == 1), "kind " + kind + " live count = " + counts[kind]);
        Check(game.enemyArt[1] == null, "Ordinary crab retains its existing sprite/frame asset slot");
        float normal = 0f, elite = 0f;
        for (int kind = 0; kind < 6; kind++)
        {
            var body = representatives[kind]?.GetComponent<SpriteRenderer>();
            if (body == null) continue;
            float span = Mathf.Max(body.bounds.size.x, body.bounds.size.y);
            if (kind < 4) normal = Mathf.Max(normal, span); else elite = Mathf.Max(elite, span);
        }
        var whale = representatives[6]?.GetComponent<SpriteRenderer>();
        Check(elite > normal && whale != null && Mathf.Max(whale.bounds.size.x, whale.bounds.size.y) > elite,
            "Live render bounds communicate increasing normal, elite and whale boss scale");
        if (game.playerArt != null && game.playerArt.bodyForms != null && game.playerArt.bodyForms.Length > 8 &&
            game.playerArt.bodyForms[4] != null && game.playerArt.bodyForms[8] != null)
        {
            Vector3 initial = game.playerArt.bodyForms[4].bounds.size;
            Vector3 mature = game.playerArt.bodyForms[8].bounds.size;
            float playerStart = Mathf.Max(initial.x, initial.y);
            float playerMaximum = Mathf.Max(mature.x, mature.y) * (1f + (8 - 4) * .13f);
            report.AppendLine("SCALE (canvas bounds; includes transparent margins): player form 4=" + playerStart.ToString("F3") +
                "; player form 8 at growth scale 1.52=" + playerMaximum.ToString("F3") + "; largest normal=" + normal.ToString("F3") +
                "; normal/start-player=" + (normal / Mathf.Max(.0001f, playerStart)).ToString("F3"));
            for (int kind = 4; kind < 7; kind++)
            {
                var renderer = representatives[kind]?.GetComponent<SpriteRenderer>();
                if (renderer == null) continue;
                float span = Mathf.Max(renderer.bounds.size.x, renderer.bounds.size.y);
                report.AppendLine("SCALE kind " + kind + ": live canvas span=" + span.ToString("F3") +
                    "; compared with maximum player=" + (span / Mathf.Max(.0001f, playerMaximum)).ToString("F3"));
            }
        }
        else report.AppendLine("SCALE comparison unavailable: playerArt.bodyForms[4]/[8] are not assigned.");
    }

    void CheckEnemy(RegrowthEnemy enemy)
    {
        string label = "kind " + enemy.kind;
        var body = enemy.GetComponent<SpriteRenderer>();
        Check(body != null && body.sprite != null && body.color == Color.white, label + " has an untinted body sprite");
        Check(enemy.GetComponent<FishPixelStyle>() == null, label + " does not receive legacy FishPixelStyle processing");
        Check(enemy.BodyCollider != null && enemy.BodyCollider.isActiveAndEnabled && enemy.BodyCollider.isTrigger,
            label + " has an active trigger body collider");
        if (body == null || body.sprite == null || enemy.BodyCollider == null) return;
        Physics2D.SyncTransforms();
        Check(body.bounds.Intersects(enemy.BodyCollider.bounds), label + " body collider overlaps the visible sprite bounds");
        if (enemy.kind == 1)
        {
            bool existing = body.sprite == game.fishSprites[1];
            var frames = game.swimFrames != null && game.swimFrames.Length > 1 ? game.swimFrames[1] : null;
            if (frames != null)
            {
                foreach (var sprite in frames.left) existing |= body.sprite == sprite;
                foreach (var sprite in frames.right) existing |= body.sprite == sprite;
            }
            Check(existing && enemy.GetComponent<RegrowthEnemyVisual>() == null,
                "Ordinary crab uses its original artwork/animation rather than a replacement enemy-art component");
            return;
        }
        var art = game.enemyArt[enemy.kind];
        Check(art != null && art.IsComplete && art.poses.Length == 4, label + " has a complete four-pose art definition");
        if (art == null || !art.IsComplete) return;
        Check(enemy.kind < 4 ? body.sharedMaterial == art.material :
            body.sharedMaterial != null && body.sharedMaterial.shader == Resources.Load<Shader>("RegrowthEnemyWarning"),
            label + " uses the authored palette with the dedicated windup shader only on hostile creatures");
        var capsule = enemy.BodyCollider as CapsuleCollider2D;
        Check(capsule != null && Vector2.Distance(capsule.size, Vector2.Scale(art.bodySize, art.poses[0].bounds.size)) < .0001f,
            label + " uses the configured body hurtbox rather than decorative fins or claws");
        var unique = new HashSet<Sprite>();
        Vector2 size = art.poses[0].rect.size, pivot = art.poses[0].pivot;
        foreach (var sprite in art.poses)
        {
            unique.Add(sprite);
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sprite.texture)) as TextureImporter;
            Check(sprite.texture.filterMode == FilterMode.Point && importer != null && importer.alphaIsTransparency &&
                importer.DoesSourceTextureHaveAlpha() && !importer.mipmapEnabled,
                label + " pose " + sprite.name + " uses point filtering, source transparency and no mipmaps");
            Check(sprite.rect.size == size && sprite.pivot == pivot,
                label + " pose " + sprite.name + " retains identical canvas and pivot");
        }
        Check(unique.Count == 4, label + " supplies four distinct pose sprites");
    }

    void CheckVisual(RegrowthEnemy enemy)
    {
        var visual = enemy.GetComponent<RegrowthEnemyVisual>();
        if (visual == null) { Fail("kind " + enemy.kind + " has no RegrowthEnemyVisual"); return; }
        string label = "kind " + enemy.kind;
        Check(visual.Art == game.enemyArt[enemy.kind] && visual.BodyRenderer == enemy.GetComponent<SpriteRenderer>(), label + " renders its assigned replacement art");
        Vector3 scale = enemy.transform.localScale;
        Quaternion rotation = enemy.transform.localRotation;
        Vector3 position = enemy.transform.localPosition;
        var collider = enemy.BodyCollider as CapsuleCollider2D;
        Vector2 colliderSize = collider != null ? collider.size : Vector2.zero;
        visual.FaceToward(Vector2.left);
        Check(visual.FacingLeft, label + " faces left for deliberate leftward movement");
        Check(visual.BodyRenderer.flipX == !visual.Art.facesLeft, label + " left-facing flip respects the source artwork direction");
        for (int i = 0; i < 16; i++) visual.FaceToward(new Vector2(i % 2 == 0 ? .02f : -.02f, 0));
        Check(visual.FacingLeft, label + " keeps left facing through alternating near-zero horizontal movement");
        visual.FaceToward(Vector2.right);
        Check(!visual.FacingLeft, label + " faces right for deliberate rightward movement");
        Check(visual.BodyRenderer.flipX == visual.Art.facesLeft, label + " right-facing flip respects the source artwork direction");
        Vector2 expectedOffset = Vector2.Scale(visual.Art.bodyOffset, visual.Art.poses[0].bounds.size);
        if (visual.BodyRenderer.flipX) expectedOffset.x = -expectedOffset.x;
        Check(Vector2.Distance(enemy.BodyCollider.offset, expectedOffset) < .0001f, label + " mirrors its body offset with its facing");
        for (int i = 0; i < 16; i++) visual.FaceToward(new Vector2(i % 2 == 0 ? -.02f : .02f, 0));
        Check(!visual.FacingLeft, label + " keeps right facing through alternating near-zero horizontal movement");
        var seen = new HashSet<int>();
        if (enemy.kind < 4)
        {
            enemy.state = "游弋";
            for (int frame = 0; frame < 120; frame++) { Tick(visual, 1f / 60f, Vector2.right); seen.Add(visual.CurrentPose); }
            Check(seen.Count == 4, label + " swim/pulse cycle visits all four poses");
        }
        else
        {
            string[] states = enemy.kind == 4 ? new[] { "游弋", "蓄力", "冲锋", "撞墙眩晕" } :
                enemy.kind == 5 ? new[] { "游弋", "巨蟹预警", "恢复", "恢复" } :
                new[] { "游弋", "巨浪预警", "深渊巨口", "冲锋" };
            for (int pose = 0; pose < 4; pose++)
            {
                enemy.state = states[pose];
                Tick(visual, .02f, Vector2.right);
                if (enemy.kind == 5 && pose == 3)
                {
                    var clock = typeof(RegrowthEnemyVisual).GetField("stateStarted", Fields);
                    if (clock != null && clock.FieldType == typeof(float)) clock.SetValue(visual, Time.time - .6f);
                    Tick(visual, .6f, Vector2.right);
                }
                seen.Add(visual.CurrentPose);
                Check(visual.CurrentPose == pose, label + " state " + states[pose] + " selects intended pose " + pose + " (actual " + visual.CurrentPose + ")");
                Check(visual.BodyRenderer.sprite == visual.Art.poses[visual.CurrentPose], label + " current pose reaches the live SpriteRenderer");
                if (enemy.kind == 5 && pose == 1 || enemy.kind == 6 && (pose == 1 || pose == 2))
                    Check(visual.TelegraphVisible, label + " exposes a visible warning for state " + states[pose]);
            }
            Check(seen.Count == 4, label + " combat state checks cover all four pose slots");
        }
        Check(enemy.transform.localScale == scale && enemy.transform.localRotation == rotation && enemy.transform.localPosition == position,
            label + " visual pose/direction changes never rescale, rotate or move the gameplay root");
        Check(collider == null || collider.size == colliderSize, label + " pose changes preserve a stable body hurtbox");
        Check(visual.BodyRenderer.color == Color.white, label + " retains the original sprite multiplier while the shader handles temporary windup color");
        var bounds = visual.BodyRenderer.bounds; bounds.Expand(Mathf.Max(bounds.size.x, bounds.size.y) * .4f);
        Check(bounds.Contains(new Vector3(visual.MouthWorldPosition.x, visual.MouthWorldPosition.y, visual.BodyRenderer.transform.position.z)), label + " mouth anchor remains near the visible body");
    }

    static void Tick(RegrowthEnemyVisual visual, float delta, Vector2 velocity)
    {
        // No yield occurs while the pause gate is open: only visual code is run.
        float prior = Time.timeScale;
        try { Time.timeScale = 1f; visual.TickVisual(delta, velocity); }
        finally { Time.timeScale = prior; }
    }

    void CheckMenu()
    {
        if (game.MenuOpen) game.ToggleMenu();
        Time.timeScale = 0f;
        game.ToggleMenu();
        Check(game.MenuOpen && Time.timeScale == 0f, "Opening the touch-arm menu pauses the game");
        foreach (var enemy in representatives)
        {
            var visual = enemy != null ? enemy.GetComponent<RegrowthEnemyVisual>() : null;
            if (visual == null) continue;
            int pose = visual.CurrentPose;
            visual.TickVisual(1f, Vector2.left * 3f);
            Check(pose == visual.CurrentPose, "Menu pause freezes kind " + enemy.kind + " artwork");
        }
        game.ToggleMenu();
        Check(!game.MenuOpen && Time.timeScale == 1f, "Closing the menu restores normal game time");
        Time.timeScale = 0f;
        if (menuOpen) game.ToggleMenu();
        Check(game.MenuOpen == menuOpen, "Original menu open/closed state is restored");
    }

    void CaptureRoster(bool attacks)
    {
        Vector3 origin = new Vector3(10000, 10000, 0);
        Rect originalWorld = game.world;
        Vector2[] positions = { new Vector2(-6, 4), new Vector2(-2, 4), new Vector2(2, 4), new Vector2(6, 4), new Vector2(-4, .5f), new Vector2(4, .5f), new Vector2(0, -3.5f) };
        foreach (var enemy in representatives)
        {
            if (enemy == null) continue;
            enemy.transform.position = origin + (Vector3)positions[enemy.kind];
            var visual = enemy.GetComponent<RegrowthEnemyVisual>();
            if (visual == null) continue;
            typeof(RegrowthEnemy).GetField("attackCenter", Fields)?.SetValue(enemy, (Vector2)enemy.transform.position);
            typeof(RegrowthEnemy).GetField("committedDirection", Fields)?.SetValue(enemy, Vector2.left);
            game.world = new Rect(origin.x - 8f, origin.y - 6f, 16f, 12f);
            enemy.state = !attacks || enemy.kind < 4 ? "游弋" : enemy.kind == 4 ? "蓄力" : enemy.kind == 5 ? "巨蟹预警" : "巨浪预警";
            Tick(visual, .02f, Vector2.left);
        }
        view.transform.SetPositionAndRotation(origin + new Vector3(0, 0, -10), Quaternion.identity);
        view.orthographicSize = 6.25f; view.aspect = 1.44f;
        view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = new Color(.018f, .075f, .115f, 1);
        var target = new RenderTexture(1440, 1000, 24, RenderTextureFormat.ARGB32);
        var pixels = new Texture2D(1440, 1000, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            view.targetTexture = target; view.Render(); RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 1440, 1000), 0, 0); pixels.Apply();
            string path = "Logs/MonsterArt/" + (attacks ? "telegraphs-live.png" : "roster-live.png");
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            Check(new FileInfo(path).Length > 4096, "Captured live renderer preview: " + path);
            CheckRenderedSubjects(pixels, attacks);
            report.AppendLine("Preview rows: normal kinds 0/1/2/3; elite kinds 4/5; boss kind 6. Gameplay world scale is preserved.");
        }
        finally
        {
            RenderTexture.active = previous; view.targetTexture = cameraTarget;
            game.world = originalWorld;
            DestroyImmediate(pixels); target.Release(); DestroyImmediate(target);
        }
    }

    void CheckRenderedSubjects(Texture2D screenshot, bool attacks)
    {
        // Inspect the actual GPU output, not just Sprite/Material assignments.
        // A missing per-renderer sprite texture can pass those asset checks but
        // produce an opaque white quad. Each animal must contribute its own
        // multicolour silhouette inside its projected body canvas.
        Color32[] frame = screenshot.GetPixels32();
        Color32 background = frame[4 * screenshot.width + 4];
        foreach (var enemy in representatives)
        {
            var body = enemy != null ? enemy.GetComponent<SpriteRenderer>() : null;
            if (body == null || body.sprite == null) continue;
            Bounds bounds = body.bounds;
            Vector3 low = view.WorldToViewportPoint(bounds.min);
            Vector3 high = view.WorldToViewportPoint(bounds.max);
            int left = Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(low.x, high.x) * screenshot.width), 0, screenshot.width - 1);
            int right = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(low.x, high.x) * screenshot.width), left + 1, screenshot.width);
            int bottom = Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(low.y, high.y) * screenshot.height), 0, screenshot.height - 1);
            int top = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(low.y, high.y) * screenshot.height), bottom + 1, screenshot.height);
            int area = (right - left) * (top - bottom), transparent = 0, nearWhite = 0, coloured = 0;
            var colours = new HashSet<int>();
            for (int y = bottom; y < top; y++)
            for (int x = left; x < right; x++)
            {
                Color32 pixel = frame[y * screenshot.width + x];
                if (Mathf.Abs(pixel.r - background.r) <= 6 && Mathf.Abs(pixel.g - background.g) <= 6 && Mathf.Abs(pixel.b - background.b) <= 6)
                { transparent++; continue; }
                if (pixel.r >= 240 && pixel.g >= 240 && pixel.b >= 240)
                { nearWhite++; continue; }
                coloured++;
                // Quantization rejects tiny colour-space/noise differences as
                // evidence of a textured animal; authored palettes easily exceed six.
                colours.Add(((pixel.r >> 4) << 8) | ((pixel.g >> 4) << 4) | (pixel.b >> 4));
            }
            string label = (attacks ? "Attack" : "Neutral") + " output kind " + enemy.kind;
            report.AppendLine("PIXELS " + label + ": rectangle=" + left + "," + bottom + ".." + right + "," + top +
                "; area=" + area + "; background=" + transparent + "; white=" + nearWhite +
                "; coloured=" + coloured + "; effective colours=" + colours.Count);
            Check(area >= 64 && coloured >= Mathf.Max(48, Mathf.CeilToInt(area * .04f)) && colours.Count >= 6,
                label + " contains a visible multicolour animal rather than an empty/flat sprite quad");
            Check(nearWhite <= Mathf.Max(4, (area - transparent) * .4f),
                label + " is not dominated by an opaque white rectangle");
            // Telegraph lines can cross a creature's canvas in the attack view.
            // The neutral view proves the source alpha actually reaches the GPU.
            if (!attacks)
                Check(transparent >= Mathf.Max(8, Mathf.CeilToInt(area * .025f)),
                    label + " preserves visible background through transparent canvas pixels");
        }
    }

    void Check(bool passed, string message) { checks++; if (passed) report.AppendLine("PASS " + message); else Fail(message); }
    void Fail(string message) { failures++; report.AppendLine("FAIL " + message); }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Fail("Unity " + type + ": " + message + "\n" + stack);
    }
    void Restore()
    {
        if (!snapshotTaken) return;
        try
        {
            foreach (var saved in savedEnemies) saved.Restore();
            if (game != null)
            {
                game.world = worldBounds;
                if (game.MenuOpen != menuOpen) game.ToggleMenu();
                game.enabled = gameEnabled;
            }
            if (view != null)
            {
                view.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
                view.orthographicSize = cameraSize; view.aspect = cameraAspect;
                view.targetTexture = cameraTarget; view.backgroundColor = cameraBackground; view.clearFlags = cameraClear;
            }
            Physics2D.SyncTransforms();
        }
        finally { Time.timeScale = originalTimeScale; snapshotTaken = false; }
    }
    void WatchForInterruption()
    {
        if (!completed && (!EditorApplication.isPlaying || EditorApplication.isPaused || EditorApplication.timeSinceStartup - wallStarted > 90))
            Abort("Play Mode interrupted or the 90-second validation watchdog expired.");
    }
    void BeforeReload() { if (!completed) Abort("Assembly reload interrupted monster artwork validation."); }
    void Abort(string reason) { Fail(reason); StopAllCoroutines(); Complete(); }
    void Complete()
    {
        if (completed) return;
        completed = true;
        try { Restore(); } catch (Exception error) { Fail("State restoration failed: " + error); }
        Application.logMessageReceived -= OnLog;
        EditorApplication.update -= WatchForInterruption;
        AssemblyReloadEvents.beforeAssemblyReload -= BeforeReload;
        RegrowthMonsterArtValidation.Running = false;
        report.AppendLine("Checks=" + checks + "; failures=" + failures);
        report.AppendLine(failures == 0 ? "PASS: monster roster, artwork, visual stability and pause checks completed." : "FAIL: see recorded checks above.");
        report.AppendLine("All enemy controller/visual fields, hierarchy poses, renderers, camera, menu and time scale restored. No damage, rewards, spawning or saves were triggered.");
        Directory.CreateDirectory(Path.GetDirectoryName(Output)); File.WriteAllText(Output, report.ToString());
        Debug.Log("Monster artwork validation " + (failures == 0 ? "PASS" : "FAIL") + "; report: " + Output);
        if (!hostDestroyed && gameObject != null) Destroy(gameObject);
    }
    void OnDestroy() { hostDestroyed = true; if (!completed) { Fail("Validation host destroyed before completion."); Complete(); } }
}
#endif
