#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Local art installation and isolated visual checks. Never closes the editor.
public static class RegrowthPlayerArtSetup
{
    public const string Output = "ArtDirection/player-redesign-v03/";
    public const string ArtPath = "Assets/Regrowth/PlayerArtV3.asset";
    const string MaterialPath = "Assets/Regrowth/PlayerArtV3.mat";

    [Serializable] class Manifest
    {
        public Entry[] sprites;
        public Vector2 colliderSize = new Vector2(.8328125f, .9546875f);
        public Vector2 colliderOffset;
        public Vector2 faceOffset;
        public float headLockY = -.28f;
        public RegrowthPlayerLimbRig[] formRigs;
    }
    [Serializable] class Entry
    {
        public string name;
        public string path;
        public Vector2 pivot = new Vector2(.5f, .5f);
        public float ppu = 64;
    }

    [MenuItem("Tools/Codex/Player Art/Install New Protagonist")]
    public static void Install()
    {
        RequireEditMode();
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save scene edits before installing player artwork.");
        Manifest manifest = ReadManifest();
        var sprites = new Dictionary<string, Sprite>();
        foreach (Entry entry in manifest.sprites)
        {
            if (!entry.path.StartsWith("Assets/Graphics/Player/RegrowthHeroV3/", StringComparison.Ordinal) ||
                entry.path.Contains("..") || !File.Exists(entry.path) || entry.ppu <= 0)
                throw new InvalidOperationException("Invalid player sprite manifest entry: " + entry.path);
            AssetDatabase.ImportAsset(entry.path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(entry.path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Not an image: " + entry.path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = entry.ppu;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            if (entry.name.StartsWith("body-", StringComparison.Ordinal)) importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 2048;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = entry.pivot;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(entry.path);
            if (sprite == null) throw new InvalidOperationException("Sprite failed to import: " + entry.path);
            sprites.Add(entry.name, sprite);
        }
        var art = AssetDatabase.LoadAssetAtPath<RegrowthPlayerArt>(ArtPath);
        if (art == null)
        {
            art = ScriptableObject.CreateInstance<RegrowthPlayerArt>();
            AssetDatabase.CreateAsset(art, ArtPath);
        }
        art.bodyForms = Enumerable.Range(0, 9).Select(i => sprites["body-" + i]).ToArray();
        art.faceIdle = sprites["face-idle"];
        art.faceBlink = sprites["face-blink"];
        art.faceBite = sprites["face-bite"];
        art.faceHurt = sprites["face-hurt"];
        art.faceDash = sprites["face-dash"];
        art.faceDead = sprites["face-dead"];
        art.detachedTentacle = sprites["tentacle-detached"];
        art.colliderSize = manifest.colliderSize;
        art.colliderOffset = manifest.colliderOffset;
        art.faceOffset = manifest.faceOffset;
        art.headLockY = manifest.headLockY;
        if (manifest.formRigs != null && manifest.formRigs.Length == 9)
            art.formRigs = manifest.formRigs;
        EditorUtility.SetDirty(art);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Sprites/Default")) { name = "Regrowth Hero Pixel Art" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        var report = new StringBuilder("Player art installation - " + DateTime.UtcNow.ToString("o") + "\n");
        Scene previous = SceneManager.GetActiveScene();
        foreach (string path in new[] { "Assets/Scenes/Level.unity", "Assets/Scenes/Level 1.unity" })
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                RegrowthGame[] games = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<RegrowthGame>(true)).ToArray();
                foreach (RegrowthGame game in games)
                {
                    if (game.actor == null) throw new InvalidOperationException(path + " has no actor.");
                    SpriteRenderer body = game.actor.GetComponent<SpriteRenderer>();
                    if (body == null) throw new InvalidOperationException(path + " actor has no SpriteRenderer.");
                    game.playerArt = art;
                    game.bodySprite = art.bodyForms[4];
                    body.sprite = art.bodyForms[4];
                    body.enabled = true;
                    body.sharedMaterial = material;
                    body.SetPropertyBlock(null);
                    FishPixelStyle legacyPixels = body.GetComponent<FishPixelStyle>();
                    if (legacyPixels != null) { legacyPixels.enabled = false; EditorUtility.SetDirty(legacyPixels); }
                    EditorUtility.SetDirty(game);
                    EditorUtility.SetDirty(body);
                    report.AppendLine("Updated " + path + " / " + game.actor.name);
                }
                if (games.Length > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                else report.AppendLine("Preserved " + path + ": no RegrowthGame actor.");
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
        if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        AssetDatabase.SaveAssetIfDirty(art);
        AssetDatabase.SaveAssetIfDirty(material);
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "installation.txt", report.ToString());
        Validate();
    }

    [MenuItem("Tools/Codex/Player Art/Validate Imported Artwork")]
    public static void Validate()
    {
        var report = new StringBuilder("Player art import validation - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        RegrowthPlayerArt art = AssetDatabase.LoadAssetAtPath<RegrowthPlayerArt>(ArtPath);
        Check(art != null, "Player art data exists", report, failures);
        Manifest manifest = ReadManifest();
        foreach (Entry entry in manifest.sprites)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(entry.path);
            var importer = AssetImporter.GetAtPath(entry.path) as TextureImporter;
            var settings = new TextureImporterSettings();
            if (importer != null) importer.ReadTextureSettings(settings);
            Check(sprite != null && importer != null && sprite.vertices.Length == 4 &&
                importer.filterMode == FilterMode.Point && !importer.mipmapEnabled &&
                importer.textureCompression == TextureImporterCompression.Uncompressed &&
                settings.spriteMeshType == SpriteMeshType.FullRect && importer.alphaIsTransparency &&
                Mathf.Abs(sprite.pixelsPerUnit - entry.ppu) < .001f &&
                Vector2.Distance(sprite.pivot, Vector2.Scale(sprite.rect.size, entry.pivot)) < .05f,
                entry.name + ": sprite, alpha, point filter, full rectangle and root pivot", report, failures);
            if (entry.name.StartsWith("body-", StringComparison.Ordinal))
                Check(importer != null && importer.isReadable && sprite != null && sprite.texture.isReadable,
                    entry.name + ": readable alpha is available for individual limb ownership", report, failures);
        }
        if (art != null)
        {
            Check(art.bodyForms != null && art.bodyForms.Length == 9 && art.bodyForms.All(value => value != null),
                "All nine seamless body forms assigned, including defeated zero-to-three-limb forms", report, failures);
            Sprite[] faces = { art.faceIdle, art.faceBlink, art.faceBite, art.faceHurt, art.faceDash, art.faceDead };
            Check(faces.All(value => value != null), "All six transparent expression overlays assigned", report, failures);
            Check(art.faceIdle != null && faces.All(value => value != null && (value.bounds.size - art.faceIdle.bounds.size).sqrMagnitude < .0001f &&
                (value.bounds.center - art.faceIdle.bounds.center).sqrMagnitude < .0001f),
                "Expression overlays preserve common bounds and pivot", report, failures);
            Check(art.detachedTentacle != null, "Detached tentacle artwork assigned", report, failures);
            Check(art.colliderSize.x > 0 && art.colliderSize.y > 0 &&
                Vector2.Distance(art.colliderSize, manifest.colliderSize) < .0001f &&
                Vector2.Distance(art.colliderOffset, manifest.colliderOffset) < .0001f,
                "Explicit body-only collision size and offset match the production manifest", report, failures);
            Check(Vector2.Distance(art.faceOffset, manifest.faceOffset) < .0001f &&
                Mathf.Abs(art.headLockY - manifest.headLockY) < .0001f,
                "Face attachment and fixed-head animation boundary match the production manifest", report, failures);
            Check(art.formRigs != null && art.formRigs.Length == 9 && Enumerable.Range(0, 9).All(count =>
                art.formRigs[count] != null && art.formRigs[count].roots != null && art.formRigs[count].tips != null &&
                art.formRigs[count].roots.Length == count && art.formRigs[count].tips.Length == count),
                "Every silhouette has a matching set of individual limb roots and tips", report, failures);
        }
        report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "import-validation.txt", report.ToString());
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
    }

    [MenuItem("Tools/Codex/Player Art/Capture Four To Eight Tentacles")]
    public static void CapturePreview()
    {
        RequireEditMode();
        RegrowthPlayerArt art = AssetDatabase.LoadAssetAtPath<RegrowthPlayerArt>(ArtPath);
        if (art == null) throw new InvalidOperationException("Install player artwork first.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        var report = new StringBuilder("Isolated player preview validation\n");
        var failures = new List<string>();
        try
        {
            var cameraObject = PreviewObject(scene, "Player artwork preview camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = scene;
            camera.orthographic = true;
            camera.orthographicSize = 1.4f;
            camera.aspect = 5;
            camera.transform.position = new Vector3(0, -.25f, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .09f, .12f, 1);
            camera.allowHDR = camera.allowMSAA = false;
            for (int count = 4; count <= 8; count++)
            {
                var actor = PreviewObject(scene, count + " tentacles");
                actor.transform.position = new Vector3((count - 6) * 2.8f, 0, 0);
                actor.AddComponent<SpriteRenderer>();
                var visual = actor.AddComponent<RegrowthPlayerVisual>();
                visual.ConfigurePreview(art, count, 0);
                Check(visual.CurrentVisibleTentacles == count && visual.CurrentBodySprite == art.bodyForms[count] &&
                    visual.CurrentFaceSprite == art.faceIdle,
                    count + " limbs: matching seamless form and idle face selected", report, failures);
                var label = PreviewObject(scene, count + " label");
                label.transform.position = actor.transform.position + new Vector3(0, -1.45f, -.1f);
                var text = label.AddComponent<TextMesh>();
                text.text = count.ToString();
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.fontSize = 48;
                text.characterSize = .075f;
                text.color = new Color(.75f, .96f, .95f);
            }
            Directory.CreateDirectory(Output);
            Render(camera, Output + "player-4-to-8-preview.png", 2400, 480);
            var probe = PreviewObject(scene, "Zero-to-three form validation");
            probe.AddComponent<SpriteRenderer>();
            var probeVisual = probe.AddComponent<RegrowthPlayerVisual>();
            for (int count = 0; count < 4; count++)
            {
                probeVisual.ConfigurePreview(art, count, 0);
                Check(probeVisual.CurrentVisibleTentacles == count && probeVisual.CurrentBodySprite == art.bodyForms[count],
                    count + " limbs: low-health silhouette renders without a missing sprite", report, failures);
            }
            report.AppendLine("Only isolated art components and a preview camera instantiated. No gameplay or AI ran.");
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            File.WriteAllText(Output + "preview-validation.txt", report.ToString());
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
    }

    [MenuItem("Tools/Codex/Player Art/Verify Runtime Visual States")]
    public static void VerifyRuntime()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("Start the gameplay scene first.");
        RegrowthGame game = Object.FindObjectOfType<RegrowthGame>();
        if (game == null || game.actor == null) throw new InvalidOperationException("No active RegrowthGame.");
        var visual = game.actor.GetComponent<RegrowthPlayerVisual>();
        if (visual == null) throw new InvalidOperationException("No new protagonist visual on the actor.");
        var report = new StringBuilder("Player runtime validation - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        var snapshot = new ValueSnapshot(game);
        var visualSnapshot = new ValueSnapshot(visual);
        var savedEnemies = game.enemies.ToArray();
        var savedRemnants = game.remnants.ToArray();
        var savedUpgrades = game.upgrades.ToArray();
        var oldEffects = new HashSet<GameObject>(Object.FindObjectsOfType<RegrowthEffect>().Select(value => value.gameObject));
        var oldRemnantObjects = new HashSet<GameObject>(savedRemnants.Where(value => value != null).Select(value => value.gameObject));
        UnityEngine.Random.State random = UnityEngine.Random.state;
        float timeScale = Time.timeScale;
        Vector3 actorScale = game.actor.localScale;
        Vector3 cameraPosition = game.gameCamera.transform.position;
        float cameraSize = game.gameCamera.orthographicSize;
        try
        {
            // Synchronous probe: the editor cannot run an AI update between these calls.
            // Clear list references so remnant attacks cannot damage existing enemies.
            game.enemies.Clear();
            game.remnants.Clear();
            SetProperty(game, "Phase", RegrowthPhase.Playing);
            SetProperty(game, "MenuOpen", false);
            SetProperty(game, "PendingUpgrades", 0);
            SetProperty(game, "UnlockedCount", 4);
            SetProperty(game, "Health", 12);
            SetProperty(game, "Experience", 0);
            SetProperty(game, "CamoUntil", 0f);
            foreach (string timer in new[] { "biteUntil", "hurtUntil", "dashUntil" })
                typeof(RegrowthPlayerVisual).GetField(timer, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(visual, 0f);
            for (int i = 0; i < 8; i++)
            {
                game.unlocked[i] = game.intact[i] = i < 4;
                game.abilities[i] = i;
                game.readyAt[i] = 0;
                game.regrewAt[i] = Time.time - 4;
            }
            Refresh(game, visual);
            Check(game.LivingCount == 4 && visual.CurrentVisibleTentacles == 4 && visual.CurrentBodySprite == game.playerArt.bodyForms[4],
                "Fresh player shows exactly four tentacles", report, failures);
            Check(!game.Detach(0), "Manual detach remains disabled under damage-only severing rules", report, failures);
            for (int count = 5; count <= 8; count++)
            {
                game.Nutrition(0, 20);
                Refresh(game, visual);
                Check(Mathf.Abs(visual.GetLimbGrowth(count - 1) - .25f) < .001f &&
                    Enumerable.Range(0, count - 1).All(slot => Mathf.Abs(visual.GetLimbGrowth(slot) - 1f) < .001f),
                    "Nutrition begins only the new slot at quarter size", report, failures);
                SettleGrowth(game);
                Refresh(game, visual);
                Check(game.UnlockedCount == count && visual.CurrentVisibleTentacles == count &&
                    visual.CurrentBodySprite == game.playerArt.bodyForms[count],
                    "Nutrition unlock displays the seamless " + count + "-limb form", report, failures);
            }
            // Arbitrary missing slots are common after damage. Check the renderer mapping,
            // not just the initial consecutive four slots.
            for (int mask = 0; mask < 256; mask++)
            {
                int count = 0;
                for (int slot = 0; slot < 8; slot++)
                {
                    game.intact[slot] = (mask & (1 << slot)) != 0;
                    if (game.intact[slot]) count++;
                }
                Refresh(game, visual);
                bool correct = visual.CurrentVisibleTentacles == count && visual.CurrentBodySprite == game.playerArt.bodyForms[count];
                for (int slot = 0; slot < 8; slot++) correct &= visual.IsTentacleVisible(slot) == game.intact[slot];
                if (!correct) failures.Add("Incorrect intact-slot rendering for mask " + mask);
            }
            Check(!failures.Any(value => value.Contains("mask")),
                "All 256 intact-slot combinations select the matching zero-to-eight-limb form", report, failures);
            for (int i = 0; i < 8; i++) game.intact[i] = true;
            SetProperty(game, "Health", 24);
            Check(game.Damage(3, true), "Damage crossing the 24-to-21 health threshold is accepted", report, failures);
            int[] severedSlots = Enumerable.Range(0, 8).Where(slot => !game.SlotAlive(slot)).ToArray();
            Check(game.Health == 21 && severedSlots.Length == 1,
                "The health threshold randomly severs exactly one living limb", report, failures);
            int regrownSlot = severedSlots.Length == 1 ? severedSlots[0] : -1;
            Refresh(game, visual);
            Check(visual.CurrentVisibleTentacles == 7 && regrownSlot >= 0 && !visual.IsTentacleVisible(regrownSlot) &&
                visual.CurrentBodySprite == game.playerArt.bodyForms[7],
                "Damage severing switches immediately to the seamless seven-limb form", report, failures);
            Check(game.remnants.Any(remnant => remnant != null && remnant.GetComponentsInChildren<SpriteRenderer>()
                .Any(renderer => renderer.sprite == game.playerArt.detachedTentacle)),
                "Detached remnant uses the matching illustrated tentacle", report, failures);
            game.Heal(3);
            Refresh(game, visual);
            Check(visual.CurrentVisibleTentacles == 8 && visual.IsTentacleVisible(regrownSlot) &&
                visual.CurrentBodySprite == game.playerArt.bodyForms[8],
                "Healing restores the seamless eight-limb form", report, failures);
            Check(Mathf.Abs(visual.GetLimbGrowth(regrownSlot) - .25f) < .001f,
                "Healing starts the regenerated limb at quarter size", report, failures);
            var bodyMesh = visual.BodyRenderer.GetComponent<MeshFilter>().sharedMesh;
            float growthSampleTime = Time.time + 1.5f;
            visual.RefreshVisual(growthSampleTime);
            Vector3[] growing = bodyMesh.vertices;
            Check(Mathf.Abs(visual.GetLimbGrowth(regrownSlot) - .5f) < .001f,
                "Regenerated limb reaches the one-second half-size stage", report, failures);
            SettleGrowth(game);
            visual.RefreshVisual(growthSampleTime);
            Vector3[] grown = bodyMesh.vertices;
            Check(growing.Length == grown.Length && growing.Where((vertex, index) =>
                (vertex - grown[index]).sqrMagnitude > .000001f).Any(),
                "Regeneration changes the newborn limb geometry as it reaches full size", report, failures);
            Check(growing.Length == grown.Length && grown.Where((vertex, index) => ProtectedHead(vertex, game.playerArt))
                .Any() && grown.Select((vertex, index) => new { vertex, index })
                .Where(value => ProtectedHead(value.vertex, game.playerArt))
                .All(value => (value.vertex - growing[value.index]).sqrMagnitude < .000001f),
                "Regeneration leaves the head fixed beneath the separate expression overlay", report, failures);
            // Finish this injury's expression before the independent bite/dash probes.
            typeof(RegrowthPlayerVisual).GetField("hurtUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(visual, 0f);
            int camoSlot = Enumerable.Range(0, 8).First(slot => game.abilities[slot] == 6);
            game.readyAt[camoSlot] = 0;
            Check(game.UseSkill(camoSlot), "Camouflage skill still activates", report, failures);
            Refresh(game, visual);
            SpriteRenderer body = game.actor.GetComponent<SpriteRenderer>();
            Check(visual.FaceRenderer.color.a < .9f, "Camouflage fades the expression overlay", report, failures);
            Check(bodyMesh.colors.Length > 0 && bodyMesh.colors.All(color => color.a < .9f),
                "Camouflage consistently fades every seamless-body vertex", report, failures);
            typeof(RegrowthGame).GetField("nextBite", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, 0f);
            game.Bite();
            Refresh(game, visual);
            Check(game.CamoUntil == 0, "Bite cancels camouflage with new artwork", report, failures);
            Check(visual.CurrentFaceSprite != game.playerArt.faceBite,
                "A missed tentacle whip does not open the feeding mouth", report, failures);
            int dashSlot = Enumerable.Range(0, 8).First(slot => game.abilities[slot] == 1);
            game.readyAt[dashSlot] = 0;
            game.UseSkill(dashSlot);
            Refresh(game, visual);
            Check(visual.CurrentFaceSprite == game.playerArt.faceDash,
                "Jet dash switches to the generated swimming frame", report, failures);
            game.Damage(1, true);
            Refresh(game, visual);
            Check(visual.CurrentFaceSprite == game.playerArt.faceHurt,
                "Damage switches to the generated hurt frame", report, failures);
            SetProperty(game, "Phase", RegrowthPhase.Dead);
            Refresh(game, visual);
            Check(visual.CurrentFaceSprite == game.playerArt.faceDead,
                "Defeat switches to the generated defeated frame", report, failures);
            SetProperty(game, "Phase", RegrowthPhase.Playing);
            SettleGrowth(game);
            float idleTime = Mathf.Ceil((Time.time + 2f) / 4.6f) * 4.6f;
            visual.RefreshVisual(idleTime);
            Check(visual.CurrentFaceSprite == game.playerArt.faceIdle,
                "Normal swimming uses the generated idle frame", report, failures);
            visual.RefreshVisual(idleTime + 3.7f);
            Check(visual.CurrentFaceSprite == game.playerArt.faceBlink,
                "Periodic blinking uses the generated closed-eye frame", report, failures);
            var collider = game.BodyCollider as CapsuleCollider2D;
            Check(collider != null && Vector2.Distance(collider.size, game.playerArt.colliderSize) < .001f &&
                Vector2.Distance(collider.offset, game.playerArt.colliderOffset) < .001f,
                "Fixed body-only hitbox remains independent of the selected silhouette and expression", report, failures);
            int visibleLines = game.actor.GetComponentsInChildren<LineRenderer>().Count(line => line.enabled);
            Check(visibleLines == 0, "No old colored line tentacles remain visible", report, failures);
            MeshRenderer[] bodyRenderers = game.actor.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.GetComponent<RegrowthCombatPixels>() == null).ToArray();
            SpriteRenderer[] faceRenderers = game.actor.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(renderer => renderer != body).ToArray();
            Check(bodyRenderers.Length == 1 && bodyRenderers[0] == visual.BodyRenderer &&
                faceRenderers.Length == 1 && faceRenderers[0] == visual.FaceRenderer && !body.enabled,
                "Exactly one seamless body and one face overlay; no old limb renderers or reload duplicates",
                report, failures);
        }
        catch (Exception error) { failures.Add(error.ToString()); report.AppendLine("FAIL: " + error); }
        finally
        {
            foreach (RegrowthRemnant remnant in Object.FindObjectsOfType<RegrowthRemnant>())
                if (!oldRemnantObjects.Contains(remnant.gameObject)) Object.DestroyImmediate(remnant.gameObject);
            foreach (RegrowthEffect effect in Object.FindObjectsOfType<RegrowthEffect>())
                if (!oldEffects.Contains(effect.gameObject)) Object.DestroyImmediate(effect.gameObject);
            if (game.MeleeAttack != null) game.MeleeAttack.Cancel();
            snapshot.Restore();
            visualSnapshot.Restore();
            game.enemies.Clear(); game.enemies.AddRange(savedEnemies);
            game.remnants.Clear(); game.remnants.AddRange(savedRemnants.Where(value => value != null));
            game.upgrades.Clear(); game.upgrades.AddRange(savedUpgrades);
            UnityEngine.Random.state = random;
            Time.timeScale = timeScale;
            // Sprite/mesh references are deliberately not restored by ValueSnapshot.
            // If the probe ended on another count, SetBodyForm sees that sprite
            // mismatch and rebuilds the original form's matching native topology.
            Refresh(game, visual);
            game.actor.localScale = actorScale;
            game.gameCamera.transform.position = cameraPosition;
            game.gameCamera.orthographicSize = cameraSize;
            report.AppendLine("Original gameplay values, limb slots, enemies, random state and camera restored. Editor remains open.");
            foreach (string failure in failures) report.AppendLine("DETAIL: " + failure);
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "runtime-validation.txt", report.ToString());
        }
        if (failures.Count > 0) throw new InvalidOperationException("Player art validation failed; see " + Output + "runtime-validation.txt");
    }

    [MenuItem("Tools/Codex/Player Art/Capture Gameplay")]
    public static void CaptureGame()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("Start gameplay first.");
        RegrowthGame game = Object.FindObjectOfType<RegrowthGame>();
        if (game == null || game.gameCamera == null) throw new InvalidOperationException("No gameplay camera.");
        Directory.CreateDirectory(Output);
        Render(game.gameCamera, Output + "gameplay-player.png", 1600, 900);
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "gameplay-with-ui.png"));
    }

    static void Refresh(RegrowthGame game, RegrowthPlayerVisual visual)
    {
        game.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
        visual.RefreshVisual(Time.time);
    }
    static void SettleGrowth(RegrowthGame game)
    { for (int i = 0; i < 8; i++) game.regrewAt[i] = Time.time - 4; }
    static bool ProtectedHead(Vector3 point, RegrowthPlayerArt art)
    { return point.y >= art.headLockY && new Vector2(point.x / .70f,
        (point.y - (art.headLockY + .39f)) / .78f).magnitude <= .90f; }
    static void SetProperty(object value, string name, object state)
    {
        FieldInfo field = value.GetType().GetField("<" + name + ">k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("Cannot snapshot property: " + name);
        field.SetValue(value, state);
    }
    sealed class ValueSnapshot
    {
        readonly object target;
        readonly Dictionary<FieldInfo, object> values = new Dictionary<FieldInfo, object>();
        public ValueSnapshot(object value)
        {
            target = value;
            foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object item = field.GetValue(value);
                if (field.FieldType.IsArray) values[field] = item == null ? null : ((Array)item).Clone();
                else if (field.FieldType.IsValueType || field.FieldType == typeof(string)) values[field] = item;
            }
        }
        public void Restore()
        {
            foreach (var pair in values)
            {
                if (pair.Key.FieldType.IsArray)
                {
                    Array source = pair.Value as Array;
                    if (!pair.Key.IsInitOnly)
                    {
                        pair.Key.SetValue(target, source == null ? null : source.Clone());
                        continue;
                    }
                    Array destination = pair.Key.GetValue(target) as Array;
                    if (source == null && destination == null) continue;
                    bool sameShape = source != null && destination != null && source.Rank == destination.Rank;
                    if (sameShape)
                        for (int dimension = 0; dimension < source.Rank; dimension++)
                            sameShape &= source.GetLength(dimension) == destination.GetLength(dimension) &&
                                source.GetLowerBound(dimension) == destination.GetLowerBound(dimension);
                    if (!sameShape)
                        throw new InvalidOperationException("Cannot restore readonly array with changed shape: " +
                            target.GetType().Name + "." + pair.Key.Name);
                    Array.Copy(source, destination, source.Length);
                }
                else if (!pair.Key.IsInitOnly) pair.Key.SetValue(target, pair.Value);
            }
        }
    }
    static Manifest ReadManifest()
    {
        string path = Output + "production/manifest.json";
        if (!File.Exists(path)) throw new InvalidOperationException("Missing " + path);
        string json = File.ReadAllText(path);
        Manifest manifest = JsonUtility.FromJson<Manifest>(json);
        if (manifest == null || manifest.sprites == null || manifest.sprites.Length != 16)
            throw new InvalidOperationException("V3 manifest requires nine seamless forms, six faces and one detached tentacle.");
        if (manifest.colliderSize.x <= 0 || manifest.colliderSize.y <= 0)
            manifest.colliderSize = new Vector2(.8328125f, .9546875f);
        if (!json.Contains("\"headLockY\"")) manifest.headLockY = -.28f;
        string[] required = Enumerable.Range(0, 9).Select(count => "body-" + count)
            .Concat(new[] { "face-idle", "face-blink", "face-bite", "face-hurt", "face-dash", "face-dead", "tentacle-detached" }).ToArray();
        if (manifest.sprites.Select(entry => entry.name).Distinct().Count() != required.Length ||
            required.Any(name => !manifest.sprites.Any(entry => entry.name == name)))
            throw new InvalidOperationException("V3 manifest contains missing or duplicate production sprite names.");
        return manifest;
    }
    static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before installing or previewing player artwork.");
    }
    static GameObject PreviewObject(Scene scene, string name)
    {
        var result = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(result, scene);
        return result;
    }
    static void Check(bool condition, string message, StringBuilder report, List<string> failures)
    {
        report.AppendLine((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition) failures.Add(message);
    }
    static void Render(Camera camera, string path, int width, int height)
    {
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            target.filterMode = FilterMode.Point;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (pixels != null) Object.DestroyImmediate(pixels);
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
#endif
