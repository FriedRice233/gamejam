#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Real skill controllers run on isolated actors outside the playable map.
public static class RegrowthSkillVfxValidation
{
    const string Output = "ArtDirection/skill-vfx-v02/";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static void Set(object obj, string name, object value)
    {
        (obj.GetType().GetField(name, Flags) ?? obj.GetType().GetField("<" + name + ">k__BackingField", Flags)).SetValue(obj, value);
    }
    static RegrowthGame Live()
    {
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (!EditorApplication.isPlaying || live == null) throw new InvalidOperationException("Start Level gameplay first.");
        return live;
    }

    [MenuItem("Tools/Codex/Skills/Verify Skill Effects")]
    public static void Verify()
    {
        var live = Live(); float timeScale = Time.timeScale; var random = UnityEngine.Random.state;
        Vector3 position = live.actor.position; int hp = live.Health, xp = live.Experience, limbs = live.LivingCount;
        var report = new StringBuilder("Skill VFX integration - " + DateTime.UtcNow.ToString("o") + "\n");
        int checks = 0, failures = 0;
        Action<bool, string> check = (pass, message) => { checks++; if (!pass) failures++; report.AppendLine((pass ? "PASS " : "FAIL ") + message); };
        try
        {
            Time.timeScale = 1;
            using (var f = new Fixture(live, 0))
            {
                var g = f.game; RegrowthEnemy front = f.Prey(Vector2.right * 3.2f), back = f.Prey(Vector2.left * 2);
                check(g.UseSkill(0), "H triggers the real sweep controller");
                var arc = f.Effects.Single(e => e.Kind == RegrowthSkillEffectKind.Sweep);
                check(front.health == 100 - g.tuning.sweepDamage && back.health == 100, "Water arc preserves forward damage and knockback selection");
                check(arc.Radius == 4.3f && arc.Lifetime == 1, "Long-arm passive is represented by the real extended radius");
                check(Mathf.Abs(front.slowedUntil - Time.time - 2) < .1f && f.Effects.Count(e => e.Kind == RegrowthSkillEffectKind.Sticky) == 1, "Sticky overlay starts only on a confirmed slow hit and lasts two seconds");
                int effects = f.Effects.Length; check(!g.UseSkill(0) && f.Effects.Length == effects, "Cooldown rejection creates no false cast effect");
                f.Tick(RegrowthSkillVisual.SweepDuration * .25f);
                check(arc.VertexCount > 0 && f.FiniteMeshes(), "Rendered water and player meshes contain finite geometry");
                var mesh = (Mesh)typeof(RegrowthPlayerVisual).GetField("mesh", Flags).GetValue(g.PlayerVisual);
                Vector3[] striking = mesh.vertices, quiet = f.WithoutSweepPose();
                var moved = new System.Collections.Generic.HashSet<int>(); float furthest = 0;
                for (int i = 0; i < striking.Length; i++)
                {
                    if ((striking[i] - quiet[i]).sqrMagnitude < .0000001f) continue;
                    moved.Add(g.PlayerVisual.GetVertexLimbSlot(i));
                    furthest = Mathf.Max(furthest, Vector3.Distance(striking[i], quiet[i]) * g.actor.lossyScale.x);
                }
                check(moved.Count == 1 && moved.Contains(g.SkillVisual.SweepSlot) && furthest > .5f,
                    "Exactly one painted tentacle extends noticeably; the head and other arms keep their water pose");
                Vector2[] c = Enumerable.Range(0, 61).Select(i => RegrowthSweepPose.Point(4.3f, Vector2.right, Mathf.Lerp(-135, 135, i / 60f))).ToArray();
                check((c.Max(p => p.x) - c.Min(p => p.x)) > 1.5f * (c.Max(p => p.y) - c.Min(p => p.y)),
                    "Sweep wake is a flattened, open C rather than a circular arc");
                float age = arc.Age, sweepAge = g.SkillVisual.SweepAge;
                g.ToggleMenu(); f.Tick(.4f);
                check(arc.Age == age && g.SkillVisual.SweepAge == sweepAge, "TAB freezes transient effects and tentacle sweep clocks");
                g.ToggleMenu(); f.Tick(.1f);
                check(arc.Age > age, "Closing TAB resumes the same effect");
                g.intact[2] = false; g.intact[5] = false; g.readyAt[0] = 0; f.ClearEffects();
                g.UseSkill(0);
                check(f.Effects.Single(e => e.Kind == RegrowthSkillEffectKind.Sweep).Radius == 2.8f &&
                    !f.Effects.Any(e => e.Kind == RegrowthSkillEffectKind.Sticky), "Broken long and sticky arms remove their corresponding visual cues");
            }
            foreach (Vector2 direction in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down, new Vector2(1, 1).normalized })
            using (var f = new Fixture(live, 0))
            {
                f.game.facing = direction;
                check(f.game.UseSkill(1), "J can propel along " + direction);
                f.game.MoveActor(direction * .5f); f.Tick(.05f);
                check(f.game.SkillVisual.WakeCount > 0 && f.FiniteMeshes(), "Jet follows actual travel without invalid geometry: " + direction);
                check(f.game.Damage(1, true) && f.game.Health == 55, "Dash visuals grant no invulnerability: " + direction);
            }
            using (var f = new Fixture(live, 0))
            {
                var g = f.game;
                check(g.UseSkill(4), "K creates an ink cloud at the real ink center");
                var ink = f.Effects.Single(e => e.Kind == RegrowthSkillEffectKind.Ink);
                check(ink.Radius == 4 && Mathf.Abs(ink.Lifetime - (g.InkUntil - Time.time)) < .1f && (Vector2)ink.transform.position == g.inkCenter, "Cloud radius, origin and duration match tracking interference");
                check(ink.InkEmitter != null && ink.GetComponentsInChildren<ParticleSystem>().Length == 2 && ink.InkEmitter.ParticleCount > 0,
                    "Ink uses real native drop and splash particle emitters");
                int particlesBeforePause = ink.InkEmitter.ParticleCount; float inkAge = ink.InkEmitter.Age;
                g.ToggleMenu(); f.Tick(.3f);
                check(ink.InkEmitter.ParticleCount == particlesBeforePause && ink.InkEmitter.Age == inkAge, "TAB freezes native particle emission and simulation");
                g.ToggleMenu();
                check(RegrowthInkEmitter.InkDark.b > RegrowthInkEmitter.InkDark.g && RegrowthInkEmitter.InkDark.g > RegrowthInkEmitter.InkDark.r,
                    "Ink palette is dark blue without a purple tint");
                f.Tick(.3f);
                check(VisibleInkPixels(f, ink) > 25, "Native particles visibly render ink-blue pixels outside the player silhouette");
                g.actor.position += Vector3.right * 6; f.Tick(.4f);
                check((Vector2)ink.transform.position == g.inkCenter && !g.HiddenFrom(g.actor.position), "Ink stays at its release point when the player swims away");
                ink.Advance(ink.Lifetime); check(ink.Finished && ink.InkEmitter.ParticleCount == 0, "Ink dissipates and clears native particles at the configured end of its lifetime");
                g.UseSkill(6); f.Tick(.3f); g.PlayerVisual.RefreshVisual(Time.time);
                check(g.SkillVisual.CamoBlend == 1 && g.HiddenFrom(g.actor.position), "L gradually reaches a concealed silhouette");
                g.Bite(); f.Tick(.16f);
                check(g.CamoUntil == 0 && g.SkillVisual.CamoBlend == 0, "Attacking ends concealment and restores the silhouette");
            }
            using (var f = new Fixture(live, 0))
            {
                var g = f.game; g.MoveActor(Vector2.right * .3f); f.Tick(.06f);
                check(g.SkillVisual.WakeCount > 0, "Fast-swim passive leaves a small wake while moving");
                Set(g, "Health", 22); g.Nutrition(1, 0);
                int healed = g.Health;
                check(healed > 22 && f.Effects.Any(e => e.Kind == RegrowthSkillEffectKind.Digestion || e.Kind == RegrowthSkillEffectKind.Heal), "Nutrition shows absorption feedback after the existing reward is granted");
                f.Tick(.7f); check(g.Health == healed && g.Experience == 0, "Completing a healing effect never grants another reward");
                for (int ability = 0; ability < 8; ability++)
                {
                    var node = new GameObject("Remnant effect probe"); node.transform.SetParent(f.root.transform); node.transform.position = g.actor.position + Vector3.right * 5;
                    var remnant = node.AddComponent<RegrowthRemnant>(); remnant.enabled = false; remnant.Initialize(g, ability, true, true);
                    f.Tick(RegrowthSkillVisual.SweepDuration * .25f);
                    check(f.Effects.Any(e => e.VertexCount > 0), "Remnant ability has rendered feedback: " + RegrowthGame.Names[ability]);
                    if (ability == 5) check(node.GetComponentInChildren<RegrowthSkillEffect>().Lifetime == 2 && Mathf.Abs(remnant.expires - Time.time - 6) < .1f, "Slime effect ends after two seconds while its detached arm remains for six");
                }
                check(f.Effects.All(e => e.GetComponentsInChildren<Collider2D>().Length == 0), "Every skill effect is visual only and cannot collide or apply damage");
            }
            using (var f = new Fixture(live, 0))
            {
                foreach (int kind in new[] { 4, 5, 6 })
                {
                    var enemy = f.game.SpawnEnemy(kind, (Vector2)f.game.actor.position + Vector2.right * 3);
                    enemy.transform.SetParent(f.root.transform, true); enemy.enabled = false;
                    var visual = enemy.EnemyVisual; Vector3 originalPosition = enemy.transform.position;
                    Vector2 colliderSize = ((CapsuleCollider2D)enemy.BodyCollider).size;
                    Set(enemy, "committedDirection", Vector2.right); Set(enemy, "attackCenter", (Vector2)enemy.transform.position);
                    if(kind==5){enemy.state="巨蟹预警";visual.TickVisual(.02f,Vector2.zero);}
                    enemy.state = kind == 4 ? "冲锋" : kind == 5 ? "恢复" : "深渊巨口";
                    visual.TickVisual(.02f, Vector2.zero);
                    check(enemy.GetComponentsInChildren<RegrowthSkillMesh>().Any(m => m.VertexCount > 0) ||
                        (visual.SkillVfx.LastBurst!=null && visual.SkillVfx.LastBurst.VertexCount>0), "Elite or boss skill draws water accents at its actual release: kind " + kind);
                    check(enemy.transform.position == originalPosition && ((CapsuleCollider2D)enemy.BodyCollider).size == colliderSize, "Enemy effect keeps its actor and hurtbox unchanged: kind " + kind);
                }
                var bubble = new GameObject("Isolated wave bubble"); bubble.transform.SetParent(f.root.transform); bubble.transform.position = f.game.actor.position;
                bubble.AddComponent<RegrowthBubble>().Initialize(f.game, Vector2.right);
                var effect = bubble.GetComponentInChildren<RegrowthSkillEffect>();
                check(effect.Kind == RegrowthSkillEffectKind.WaveBubble && effect.Radius == bubble.GetComponent<CircleCollider2D>().radius,
                    "Boss wave outline matches its existing damage collider radius");
            }
            foreach (bool newborn in new[] { false, true })
            foreach (int count in new[] { 4, 5, 6, 7, 8 })
            foreach (Vector2 direction in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
            using (var f = new Fixture(live, 0))
            {
                var g = f.game;
                for (int i = 0; i < 8; i++) g.intact[i] = g.unlocked[i] = i < count;
                Set(g, "Health", 20 + (count - 4) * 9); Set(g, "UnlockedCount", count); g.facing = direction;
                if (newborn) g.regrewAt[count - 1] = Time.time;
                g.PlayerVisual.RefreshVisual(Time.time);
                var mesh = (Mesh)typeof(RegrowthPlayerVisual).GetField("mesh", Flags).GetValue(g.PlayerVisual);
                Vector3[] original = mesh.vertices; int[] triangles = mesh.triangles;
                g.UseSkill(0); bool safe = true;
                for (int sample = 0; sample < 4; sample++)
                {
                    f.Tick(RegrowthSkillVisual.SweepDuration * .15f); Vector3[] deformed = mesh.vertices;
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                        float before = Vector3.Cross(original[b] - original[a], original[c] - original[a]).z;
                        float after = Vector3.Cross(deformed[b] - deformed[a], deformed[c] - deformed[a]).z;
                        if (Mathf.Abs(before) > .000001f && before * after <= 0)
                        {
                            if (safe) report.AppendLine("DETAIL fold age " + g.SkillVisual.SweepAge + " slots " +
                                g.PlayerVisual.GetVertexLimbSlot(a) + "," + g.PlayerVisual.GetVertexLimbSlot(b) + "," + g.PlayerVisual.GetVertexLimbSlot(c) +
                                " original " + original[a] + "," + original[b] + "," + original[c] + " deformed " + deformed[a] + "," + deformed[b] + "," + deformed[c]);
                            safe = false;
                        }
                    }
                }
                check(safe && f.FiniteMeshes(), (newborn ? "Newborn" : "Mature") + " arm stays connected without folded triangles during " + count + "-arm sweep: " + direction);
            }
            using (var f = new Fixture(live, 0))
            {
                f.game.UseSkill(4); var effect = f.Effects.Single();
                Set(f.game, "Phase", RegrowthPhase.Dead); Time.timeScale = 0;
                f.game.SkillVisual.Advance(.1f); effect.Advance(.1f);
                check(effect.Finished && f.game.SkillVisual.SweepAge == RegrowthSkillVisual.SweepDuration, "Game over clears skill visuals even while gameplay time is frozen");
            }
        }
        catch (Exception error) { failures++; report.AppendLine("FAIL " + error); }
        finally
        {
            Time.timeScale = timeScale; UnityEngine.Random.state = random;
            check(live.actor.position == position && live.Health == hp && live.Experience == xp && live.LivingCount == limbs, "Verification preserves live player progress and position");
            check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o != null && o.name.StartsWith("Isolated skill VFX")), "All isolated actors and owned effects are cleaned up");
            report.AppendLine(checks + " checks; " + failures + " failures");
            Directory.CreateDirectory(Output); File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures > 0) throw new InvalidOperationException("Skill effects failed validation; see " + Output + "validation.txt");
    }

    [MenuItem("Tools/Codex/Skills/Capture Skill Effects")]
    public static void Capture()
    {
        var live = Live(); var random = UnityEngine.Random.state; float scale = Time.timeScale;
        const int width = 560, height = 360, frames = 140;
        var rt = RenderTexture.GetTemporary(width, height, 24); var previous = RenderTexture.active;
        var tile = new Texture2D(width, height, TextureFormat.RGB24, false);
        var sheet = new Texture2D(width * 2, height * 2, TextureFormat.RGB24, false);
        var fixtures = new Fixture[4];
        try
        {
            Time.timeScale = 1; Directory.CreateDirectory(Output + "frames");
            for (int i = 0; i < 4; i++) fixtures[i] = new Fixture(live, i);
            for (int frame = 0; frame < frames; frame++)
            {
                for (int ability = 0; ability < 4; ability++)
                {
                    Fixture f = fixtures[ability]; var g = f.game;
                    if (frame == 8)
                    {
                        if (ability == 0) { f.Prey(Vector2.right * 3); g.UseSkill(0); }
                        if (ability == 1) g.UseSkill(1);
                        if (ability == 2) g.UseSkill(4);
                        if (ability == 3) g.UseSkill(6);
                    }
                    if (ability == 0 && frame == 53) { g.readyAt[0] = 0; g.facing = Vector2.left; g.UseSkill(0); }
                    if (ability == 1)
                    {
                        if (frame == 53) { g.readyAt[1] = 0; g.facing = Vector2.left; g.UseSkill(1); }
                        if ((frame >= 8 && frame <= 14) || (frame >= 53 && frame <= 59)) g.MoveActor(g.facing * (14f / 30));
                        else if (frame > 22 && frame < 53) g.MoveActor(Vector2.right * .025f);
                    }
                    if (ability == 3 && frame == 68) g.Bite();
                    f.Tick(1f / 30);
                    CaptureTile(f, rt, tile, width, height);
                    sheet.SetPixels((ability % 2) * width, (1 - ability / 2) * height, width, height, tile.GetPixels());
                    int sample = ability == 0 ? 18 : ability == 1 ? 12 : ability == 2 ? 40 : 40;
                    if (frame == sample) File.WriteAllBytes(Output + "active-" + ability + ".png", tile.EncodeToPNG());
                }
                sheet.Apply(); File.WriteAllBytes(Output + "frames/frame-" + frame.ToString("D4") + ".png", sheet.EncodeToPNG());
                if (frame == 12) File.WriteAllBytes(Output + "active-overview.png", sheet.EncodeToPNG());
            }
            for (int ability = 2; ability < 8; ability++)
            {
                if (RegrowthGame.ActiveAbility(ability)) continue;
                using (var f = new Fixture(live, 7))
                {
                    var g = f.game;
                    if (ability == 2) { g.intact[5] = false; g.UseSkill(0); f.Tick(RegrowthSkillVisual.SweepDuration * .35f); }
                    if (ability == 3) for (int i = 0; i < 12; i++) { g.MoveActor(Vector2.right * .25f); f.Tick(.04f); }
                    if (ability == 5) { f.Prey(Vector2.right * 2); g.UseSkill(0); f.Tick(.3f); }
                    if (ability == 7) { Set(g, "Health", 22); g.Nutrition(1, 0); f.Tick(.32f); }
                    CaptureTile(f, rt, tile, width, height); File.WriteAllBytes(Output + "passive-" + ability + ".png", tile.EncodeToPNG());
                }
            }
        }
        finally
        {
            foreach (var f in fixtures) if (f != null) f.Dispose();
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tile); Object.DestroyImmediate(sheet);
            Time.timeScale = scale; UnityEngine.Random.state = random;
        }
    }
    static void CaptureTile(Fixture fixture, RenderTexture rt, Texture2D image, int width, int height)
    {
        Camera camera = fixture.game.gameCamera; camera.targetTexture = rt; camera.orthographicSize = 4.7f;
        camera.aspect = width / (float)height; camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.018f, .075f, .115f); camera.allowHDR = camera.allowMSAA = false;
        camera.transform.position = fixture.game.actor.position + new Vector3(.7f, 0, -10);
        camera.Render(); RenderTexture.active = rt; image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
    }

    static int VisibleInkPixels(Fixture fixture, RegrowthSkillEffect ink)
    {
        var rt = RenderTexture.GetTemporary(560, 360, 24); var previous = RenderTexture.active;
        var image = new Texture2D(560, 360, TextureFormat.RGB24, false);
        var renderers = ink.GetComponentsInChildren<ParticleSystemRenderer>();
        try
        {
            CaptureTile(fixture, rt, image, 560, 360); var visible = image.GetPixels();
            foreach (var renderer in renderers) renderer.enabled = false;
            CaptureTile(fixture, rt, image, 560, 360); var baseline = image.GetPixels();
            int count = 0;
            for (int i = 0; i < visible.Length; i++)
            {
                Color color = visible[i];
                if (color.b > .19f && color.b > color.g * 1.15f && color.g > color.r * 1.5f &&
                    Mathf.Abs(color.b - baseline[i].b) > .035f) count++;
            }
            return count;
        }
        finally
        {
            foreach (var renderer in renderers) if (renderer != null) renderer.enabled = true;
            fixture.game.gameCamera.targetTexture = null;
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(image);
        }
    }

    sealed class Fixture : IDisposable
    {
        public readonly GameObject root;
        public readonly RegrowthGame game;
        readonly RegrowthTuning tuning;
        float visualTime, translatedDash;
        public RegrowthSkillEffect[] Effects { get { return root.GetComponentsInChildren<RegrowthSkillEffect>(true).Where(e => !e.Finished).ToArray(); } }
        public Fixture(RegrowthGame live, int index)
        {
            root = new GameObject("Isolated skill VFX " + index) { hideFlags = HideFlags.HideAndDontSave };
            var controller = new GameObject("Inactive probe logic"); controller.transform.SetParent(root.transform); controller.SetActive(false);
            game = controller.AddComponent<RegrowthGame>(); game.enabled = false;
            tuning = Object.Instantiate(live.tuning); tuning.shallowPopulation = 0;
            game.tuning = tuning; game.playerArt = live.playerArt; game.bodySprite = live.bodySprite;
            game.fishSprites = live.fishSprites; game.enemyArt = live.enemyArt; game.swimFrames = live.swimFrames;
            game.terrainLayers = 0; Vector2 origin = new Vector2(10000 + index * 250, 10000);
            game.world = new Rect(origin.x - 100, origin.y - 100, 200, 200); game.deepBoundaryY = origin.y - 10;
            var actor = new GameObject("Skill effect probe octopus"); actor.transform.SetParent(root.transform); actor.transform.position = origin;
            var body = actor.AddComponent<SpriteRenderer>(); body.sortingLayerName = "GameObjects"; body.sortingOrder = 10; game.actor = actor.transform;
            var camera = new GameObject("Disabled skill probe camera"); camera.transform.SetParent(root.transform);
            game.gameCamera = camera.AddComponent<Camera>(); game.gameCamera.enabled = false; game.gameCamera.orthographic = true;
            typeof(RegrowthGame).GetMethod("Awake", Flags).Invoke(game, null);
            foreach (var enemy in game.enemies.ToArray()) Object.DestroyImmediate(enemy.gameObject); game.enemies.Clear();
            for (int i = 0; i < 8; i++) { game.unlocked[i] = game.intact[i] = true; game.abilities[i] = i; game.regrewAt[i] = Time.time - 5; }
            Set(game, "Health", 56); Set(game, "UnlockedCount", 8); game.actor.localScale = Vector3.one * game.CurrentBodyScale;
            visualTime = Time.time; game.PlayerVisual.RefreshVisual(visualTime);
        }
        public RegrowthEnemy Prey(Vector2 offset)
        {
            var enemy = game.SpawnEnemy(0, (Vector2)game.actor.position + offset); enemy.transform.SetParent(root.transform, true);
            enemy.enabled = false; enemy.health = enemy.maxHealth = 100; if (enemy.EnemyVisual != null) enemy.EnemyVisual.enabled = false;
            return enemy;
        }
        public void Tick(float delta)
        {
            game.SkillVisual.Advance(delta); if (game.MeleeAttack != null) game.MeleeAttack.Advance(delta);
            foreach (var effect in Effects) effect.Advance(delta);
            if (Time.timeScale > 0 && !game.MenuOpen) visualTime += delta;
            // A synchronous replay must advance the face/swimming clock too.
            // Translate a newly triggered dash into that replay clock once.
            var dashField = typeof(RegrowthPlayerVisual).GetField("dashUntil", Flags);
            float stamp = (float)dashField.GetValue(game.PlayerVisual);
            if (stamp != translatedDash && stamp > Time.time)
            {
                translatedDash = visualTime + stamp - Time.time;
                dashField.SetValue(game.PlayerVisual, translatedDash);
            }
            game.PlayerVisual.RefreshVisual(visualTime);
        }
        public Vector3[] WithoutSweepPose()
        {
            float age = game.SkillVisual.SweepAge;
            Set(game.SkillVisual, "sweepAge", RegrowthSkillVisual.SweepDuration);
            game.PlayerVisual.RefreshVisual(visualTime);
            var mesh = (Mesh)typeof(RegrowthPlayerVisual).GetField("mesh", Flags).GetValue(game.PlayerVisual);
            Vector3[] quiet = mesh.vertices;
            Set(game.SkillVisual, "sweepAge", age); game.PlayerVisual.RefreshVisual(visualTime);
            return quiet;
        }
        public bool FiniteMeshes()
        {
            return root.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).All(f =>
                f.sharedMesh.vertices.All(v => !float.IsNaN(v.x) && !float.IsInfinity(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.y)));
        }
        public void ClearEffects() { foreach (var effect in Effects) Object.DestroyImmediate(effect.gameObject); }
        public void Dispose()
        {
            if (root != null) Object.DestroyImmediate(root); if (tuning != null) Object.DestroyImmediate(tuning);
        }
    }
}
#endif
