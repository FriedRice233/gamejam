#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Exercise the public damage, healing and nutrition paths. The probe runs away
// from the live level and restores global clocks/randomness after disposal.
public static class RegrowthSkillAcquisitionValidation
{
    const string Output = "ArtDirection/skill-acquisition-v03/";
    const string FixturePrefix = "Skill acquisition fixture ";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static CaptureSession capture;

    [MenuItem("Tools/Codex/Skills/Capture Acquisition and Owned UI")]
    public static void Capture()
    {
        if (capture != null) throw new InvalidOperationException("A skill acquisition capture is already running.");
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Requires unpaused Play Mode.");
        var live = Object.FindObjectOfType<RegrowthGame>();
        var ui = Object.FindObjectsOfType<RegrowthUI>().FirstOrDefault(candidate => candidate.game == live && candidate.enabled);
        if (live == null || ui == null) throw new InvalidOperationException("Requires the live game and its enabled HUD.");
        capture = new CaptureSession(live, ui);
        capture.Start();
    }

    [MenuItem("Tools/Codex/Skills/Verify Acquisition and Owned UI")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Requires unpaused Play Mode.");
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (live == null) throw new InvalidOperationException("No live RegrowthGame.");
        var progress = new Progress(live);
        var random = Random.state;
        string randomBefore = JsonUtility.ToJson(random);
        float scale = Time.timeScale;
        var existingFixtureIds = new HashSet<int>(Resources.FindObjectsOfTypeAll<GameObject>()
            .Where(o => o != null && o.name.StartsWith(FixturePrefix)).Select(o => o.GetInstanceID()));
        int checks = 0, failures = 0;
        var report = new StringBuilder("Skill acquisition and owned UI / " + DateTime.UtcNow.ToString("o") + "\n");
        Action<bool, string> check = (condition, label) =>
        {
            checks++;
            report.AppendLine((condition ? "PASS " : "FAIL ") + label);
            if (!condition) failures++;
        };
        try
        {
            Time.timeScale = 1;
            var openings = new HashSet<string>();
            for (int seed = 0; seed < 8; seed++)
            {
                Random.InitState(6113 + seed);
                using (var f = new Fixture(live, seed))
                {
                    var g = f.game;
                    int[] opening = Held(g).Select(g.AbilityAt).ToArray();
                    openings.Add(string.Join(",", opening));
                    check(g.Health == 20 && g.UnlockedCount == 4 && g.LivingCount == 4 &&
                          opening.Distinct().Count() == 4 && opening.Count(RegrowthGame.ActiveAbility) == 2 &&
                          g.runAbilityPool.OrderBy(x => x).SequenceEqual(Enumerable.Range(0, RegrowthAbilities.Count)),
                          "Opening selects two active and two passive entries from the complete ten-skill library; seed " + seed);
                    var originalKeys = CurrentKeys(g);
                    bool growthValid = true;
                    for (int count = 5; count <= 8; count++)
                    {
                        f.Nutrition(0, 20);
                        growthValid &= g.UnlockedCount == count && g.LivingCount == count &&
                                       g.Health == 20 + (count - 4) * 9 && ValidLoadout(g) && KeysUnchanged(g, originalKeys) &&
                                       g.readyAt[count - 1] == 0 && Mathf.Abs(g.regrewAt[count - 1] - Time.time) < .01f;
                    }
                    check(growthValid && Held(g).Count(s => RegrowthGame.ActiveAbility(g.AbilityAt(s))) == 4,
                          "Nutrition unlocks four fresh slots, preserves existing keys and ends at four active/four passive; seed " + seed);
                    check(ValidUI(f), "HUD contains each living active/passive skill once, with a valid key or passive status; seed " + seed);
                }
            }
            check(openings.Count > 1, "Seeded openings genuinely vary");

            Random.InitState(32031);
            using (var f = new Fixture(live, 20))
            {
                f.GrowAll();
                var g = f.game;
                var initialActive = new HashSet<int>(Held(g).Select(g.AbilityAt).Where(RegrowthGame.ActiveAbility));
                var seenActive = new HashSet<int>(initialActive);
                int activeLosses = 0, passiveLosses = 0;
                bool removed = true, rerolled = true, preserved = true, valid = true, ui = true, cooldown = true;
                for (int cycle = 0; cycle < 64; cycle++)
                {
                    int[] before = Held(g);
                    f.Damage(1);
                    int lost = before.Single(s => !g.SlotAlive(s));
                    int oldAbility = g.AbilityAt(lost);
                    bool active = RegrowthGame.ActiveAbility(oldAbility);
                    var survivingKeys = CurrentKeys(g);
                    removed &= g.Health == 55 && g.LivingCount == 7 && !g.Has(oldAbility) &&
                               (!active || g.abilityKeys[oldAbility] == -1) &&
                               g.SlotKey(lost) == "—" && g.SlotName(lost) != RegrowthGame.Names[oldAbility] &&
                               (oldAbility != RegrowthAbilities.Siphon || !g.SiphonActive);
                    ui &= !f.ui.VisibleSkillSlots().Contains(lost) && f.ui.HeldSkillStatus(lost) == "" && ValidUI(f);
                    f.Heal(1);
                    int nextAbility = g.AbilityAt(lost);
                    if (active)
                    {
                        activeLosses++;
                        rerolled &= RegrowthGame.ActiveAbility(nextAbility) && nextAbility != oldAbility;
                        seenActive.Add(nextAbility);
                    }
                    else
                    {
                        passiveLosses++;
                        // Four active skills already occupy all four keys. The
                        // lost passive is therefore the only legal candidate.
                        rerolled &= nextAbility == oldAbility;
                    }
                    preserved &= KeysUnchanged(g, survivingKeys);
                    valid &= g.Health == 56 && g.LivingCount == 8 && ValidLoadout(g);
                    cooldown &= g.readyAt[lost] == 0 && Mathf.Abs(g.regrewAt[lost] - Time.time) < .01f;
                    ui &= ValidUI(f) && f.ui.VisibleSkillSlots().Contains(lost);
                }
                check(activeLosses > 0 && passiveLosses > 0, "Repeated real one-HP damage crosses the 56-to-55 band and samples both slot types");
                check(removed, "Lost abilities immediately stop Has/Siphon and have no active key binding");
                check(rerolled, "Active regeneration selects another legal library skill; a sole missing passive safely returns");
                check(seenActive.SetEquals(RegrowthAbilities.ActiveCandidates), "Repeated regrowth reaches all six active skills, including the two outside the first full build");
                check(preserved, "Regenerated skills append after the compacted living cards without changing their keys");
                check(valid, "All 64 loss/regrowth cycles preserve unique skills, four-key limits and valid indices");
                check(cooldown, "Regrown slots start a fresh growth timestamp and clear their cooldown");
                check(ui, "Main HUD removes lost cards immediately and displays each new active/passive card after regrowth");
            }

            for (int seed = 0; seed < 4; seed++)
            {
                Random.InitState(9931 + seed);
                using (var f = new Fixture(live, 30 + seed))
                {
                    f.GrowAll();
                    var g = f.game;
                    f.Damage(27);
                    check(g.Health == 29 && g.LivingCount == 5 && f.ui.VisibleSkillSlots().Length == 5 && ValidLoadout(g) && ValidUI(f),
                          "Multi-band damage removes three random skills and compacts the HUD; seed " + seed);
                    bool recovery = true;
                    for (int expected = 6; expected <= 8; expected++)
                    {
                        var existing = CurrentKeys(g);
                        f.Heal(9);
                        recovery &= g.LivingCount == expected && g.Health == 20 + (expected - 4) * 9 &&
                                    ValidLoadout(g) && ValidUI(f) && KeysUnchanged(g, existing);
                    }
                    check(recovery, "Successive nine-HP heals reroll three missing slots without duplicates or key collisions; seed " + seed);
                }
            }

            using (var f = new Fixture(live, 40))
            {
                var g = f.game;
                f.Nutrition(0, 40);
                f.Damage(9);
                int lost = Enumerable.Range(0, 6).Single(s => !g.SlotAlive(s));
                var surviving = CurrentKeys(g);
                f.Nutrition(0, 20);
                check(g.UnlockedCount == 7 && g.LivingCount == 6 && !g.SlotAlive(lost) && g.SlotAlive(6) &&
                      ValidLoadout(g) && KeysUnchanged(g, surviving) && ValidUI(f),
                      "XP unlocks a genuinely new slot while an older broken slot remains empty");
                f.Heal(9);
                check(g.Health == 47 && g.LivingCount == 7 && g.SlotAlive(lost) && ValidLoadout(g) && ValidUI(f),
                      "Healing subsequently rerolls the older broken slot through the public recovery path");
                f.Nutrition(0, 20);
                f.Nutrition(0, 100);
                check(g.Health == 56 && g.UnlockedCount == 8 && g.LivingCount == 8 && g.Experience == 0 && ValidLoadout(g),
                      "Eighth-slot nutrition completes a valid build and stops banking XP");
            }
            using (var f = new Fixture(live, 41))
            {
                var g = f.game;
                f.Damage(19);
                f.Nutrition(0, 20);
                check(g.Health == 10 && g.MaxHealth == 29 && g.UnlockedCount == 5 && g.LivingCount == 4 &&
                      !g.SlotAlive(4) && g.abilities[4] == -1 && g.abilityKeys.Count(key => key >= 0) == 2 &&
                      !f.ui.VisibleSkillSlots().Contains(4),
                      "Low-HP XP unlocks capacity without advertising an unformed skill on the HUD");
                f.Heal(19);
                check(g.Health == 29 && g.LivingCount == 5 && ValidLoadout(g) && ValidUI(f),
                      "Healing to 29 grows that slot with a fresh library draw and a visible skill card");
            }

            using (var f = new Fixture(live, 42))
            {
                var g = f.game;
                var nutrient = f.Nutrient();
                g.ToggleMenu();
                int hp = g.Health, xp = g.Experience, count = g.LivingCount;
                nutrient.Advance(.25f);
                check(Time.timeScale == 0 && g.Health == hp && g.Experience == xp && g.LivingCount == count &&
                      !g.Damage(1, true) && ValidUI(f),
                      "TAB pauses actual nutrient collection and damage while keeping owned-skill UI accurate");
                g.ToggleMenu();
                nutrient.Advance(.01f);
                f.OwnRemnants();
                check(Time.timeScale == 1 && g.UnlockedCount == 5 && g.LivingCount == 5 && ValidUI(f),
                      "Resume collects the pending nutrient and updates the loadout once");
            }
            using (var f = new Fixture(live, 43))
            {
                f.GrowAll();
                var g = f.game;
                f.Damage(56);
                var dead = new Progress(g);
                f.Heal(100);
                f.Nutrition(100, 100);
                check(g.Health == 0 && g.Phase == RegrowthPhase.Dead && Time.timeScale == 0,
                      "Zero HP remains a terminal state after heal and nutrition requests");
                check(dead.Matches(g), "Death cannot grant skills, XP or new limbs");
            }
        }
        catch (Exception error)
        {
            failures++;
            report.AppendLine("FAIL " + error);
        }
        finally
        {
            Random.state = random;
            Time.timeScale = scale;
            check(progress.Matches(live), "Verification preserves live position, health, XP, slots, cooldowns, keys and phase");
            check(JsonUtility.ToJson(Random.state) == randomBefore && Time.timeScale == scale,
                  "Verification restores the exact global random state and time scale");
            check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o != null && o.name.StartsWith(FixturePrefix) && !existingFixtureIds.Contains(o.GetInstanceID())),
                  "All fixtures created by this verification are cleaned up; pre-existing editor probes are preserved");
            report.AppendLine(checks + " checks; " + failures + " failures");
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures > 0) throw new InvalidOperationException("Skill acquisition validation failed; see " + Output + "validation.txt");
    }

    static int[] Held(RegrowthGame game) { return Enumerable.Range(0, 8).Where(game.SlotAlive).ToArray(); }
    static Dictionary<int, int> CurrentKeys(RegrowthGame game)
    {
        return Held(game).Select(game.AbilityAt).Where(RegrowthGame.ActiveAbility).ToDictionary(id => id, id => game.abilityKeys[id]);
    }
    static bool KeysUnchanged(RegrowthGame game, Dictionary<int, int> before)
    {
        return before.All(pair => game.Has(pair.Key) && game.abilityKeys[pair.Key] == pair.Value);
    }
    static bool ValidLoadout(RegrowthGame game)
    {
        int[] slots = Held(game), ids = slots.Select(game.AbilityAt).ToArray();
        if (slots.Length != game.LivingCount || ids.Any(id => id < 0 || id >= RegrowthAbilities.Count || !game.InRunPool(id)) ||
            ids.Distinct().Count() != ids.Length || ids.Count(RegrowthGame.ActiveAbility) > 4 || ids.Count(id => !RegrowthGame.ActiveAbility(id)) > 4)
            return false;
        int[] keys = ids.Where(RegrowthGame.ActiveAbility).Select(id => game.abilityKeys[id]).ToArray();
        return keys.All(key => key >= 0 && key < RegrowthGame.KeyNames.Length) && keys.Distinct().Count() == keys.Length &&
               slots.Where(s => RegrowthGame.ActiveAbility(game.AbilityAt(s))).All(s => game.SlotForKey(game.abilityKeys[game.AbilityAt(s)]) == s);
    }
    static bool ValidUI(Fixture f)
    {
        int[] slots = f.ui.VisibleSkillSlots();
        return slots.Distinct().Count() == slots.Length && slots.OrderBy(x => x).SequenceEqual(Held(f.game)) &&
               slots.All(slot => RegrowthGame.ActiveAbility(f.game.AbilityAt(slot)) ?
                   f.ui.HeldSkillStatus(slot).StartsWith(f.game.SlotKey(slot) + " · ") : f.ui.HeldSkillStatus(slot) == RegrowthLocalization.Text("status.passiveHeld")) &&
               Enumerable.Range(0, 8).Where(s => !f.game.SlotAlive(s)).All(s => f.ui.HeldSkillStatus(s) == "");
    }
    static void Call(object target, string name) { target.GetType().GetMethod(name, Flags).Invoke(target, null); }

    sealed class Progress
    {
        readonly Vector3 position;
        readonly int health, xp, unlockedCount, score;
        readonly RegrowthPhase phase;
        readonly bool menu, pause;
        readonly int[] abilities, pool, keys;
        readonly bool[] unlocked, intact;
        readonly float[] ready, grew;
        public Progress(RegrowthGame game)
        {
            position = game.actor.position; health = game.Health; xp = game.Experience; unlockedCount = game.UnlockedCount;
            score = game.Score; phase = game.Phase; menu = game.MenuOpen; pause = game.PauseScreen;
            abilities = (int[])game.abilities.Clone(); pool = (int[])game.runAbilityPool.Clone(); keys = (int[])game.abilityKeys.Clone();
            unlocked = (bool[])game.unlocked.Clone(); intact = (bool[])game.intact.Clone();
            ready = (float[])game.readyAt.Clone(); grew = (float[])game.regrewAt.Clone();
        }
        public bool Matches(RegrowthGame game)
        {
            return game != null && game.actor.position == position && game.Health == health && game.Experience == xp &&
                   game.UnlockedCount == unlockedCount && game.Score == score && game.Phase == phase && game.MenuOpen == menu && game.PauseScreen == pause &&
                   game.abilities.SequenceEqual(abilities) && game.runAbilityPool.SequenceEqual(pool) && game.abilityKeys.SequenceEqual(keys) &&
                   game.unlocked.SequenceEqual(unlocked) && game.intact.SequenceEqual(intact) && game.readyAt.SequenceEqual(ready) && game.regrewAt.SequenceEqual(grew);
        }
    }

    internal sealed class Fixture : IDisposable
    {
        public readonly GameObject root;
        public readonly RegrowthGame game;
        public readonly RegrowthUI ui;
        readonly RegrowthTuning tuning;
        public Fixture(RegrowthGame live, int index)
        {
            root = new GameObject(FixturePrefix + index) { hideFlags = HideFlags.HideAndDontSave };
            var controller = new GameObject("Inactive isolated acquisition logic");
            controller.transform.SetParent(root.transform); controller.SetActive(false);
            game = controller.AddComponent<RegrowthGame>(); game.enabled = false;
            tuning = Object.Instantiate(live.tuning); tuning.shallowPopulation = 0;
            game.tuning = tuning; game.playerArt = live.playerArt; game.bodySprite = live.bodySprite;
            game.fishSprites = live.fishSprites; game.enemyArt = live.enemyArt; game.swimFrames = live.swimFrames;
            var origin = new Vector3(23000 + index * 250, 23000);
            game.world = new Rect(origin.x - 100, origin.y - 100, 200, 200); game.deepBoundaryY = origin.y - 10; game.terrainLayers = 0;
            var actor = new GameObject("Acquisition probe octopus");
            actor.transform.SetParent(root.transform); actor.transform.position = origin;
            var renderer = actor.AddComponent<SpriteRenderer>();
            var liveRenderer = live.actor.GetComponent<SpriteRenderer>();
            if (liveRenderer != null) { renderer.sortingLayerID = liveRenderer.sortingLayerID; renderer.sortingOrder = liveRenderer.sortingOrder; }
            game.actor = actor.transform;
            var camera = new GameObject("Inactive acquisition camera"); camera.transform.SetParent(root.transform);
            game.gameCamera = camera.AddComponent<Camera>(); game.gameCamera.orthographic = true; game.gameCamera.enabled = false;
            Call(game, "Awake");
            foreach (var enemy in game.enemies.ToArray()) Object.DestroyImmediate(enemy.gameObject);
            game.enemies.Clear();
            ui = root.AddComponent<RegrowthUI>(); ui.enabled = false; ui.game = game;
        }
        public void GrowAll() { while (game.UnlockedCount < 8) Nutrition(0, 20); }
        public void Damage(int amount) { game.Damage(amount, true); OwnRemnants(); }
        public void Heal(int amount) { game.Heal(amount); OwnRemnants(); }
        public void Nutrition(int heal, int xp) { game.Nutrition(heal, xp); OwnRemnants(); }
        public RegrowthNutrient Nutrient()
        {
            var node = new GameObject("Acquisition nutrient probe"); node.transform.SetParent(root.transform); node.transform.position = game.actor.position;
            var nutrient = node.AddComponent<RegrowthNutrient>(); nutrient.enabled = false; nutrient.Initialize(game, 0, 20, false); return nutrient;
        }
        public void OwnRemnants()
        {
            // Damage can create more than the two retained remnants in a single
            // call. Include objects awaiting Destroy, rather than just the list.
            foreach (var remnant in Resources.FindObjectsOfTypeAll<RegrowthRemnant>())
            {
                if (remnant == null || !ReferenceEquals(typeof(RegrowthRemnant).GetField("game", Flags).GetValue(remnant), game)) continue;
                remnant.enabled = false; remnant.transform.SetParent(root.transform, true);
            }
        }
        public void Dispose()
        {
            OwnRemnants();
            if (root != null) Object.DestroyImmediate(root);
            if (tuning != null) Object.DestroyImmediate(tuning);
        }
    }

    // Capture the real OnGUI HUD over the live reef. Only the temporary fixture
    // is mutated; the live actor, UI reference and global state are restored.
    sealed class CaptureSession
    {
        static readonly string[] Files = {
            "hud-opening.png", "hud-full.png", "hud-active-lost.png",
            "hud-active-regrown.png", "hud-passive-lost.png", "archive-lost-slot.png"
        };
        readonly RegrowthGame live;
        readonly RegrowthUI ui;
        readonly RegrowthGame previousGame;
        readonly Random.State random;
        readonly float timeScale;
        readonly Progress progress;
        readonly Dictionary<Renderer, bool> renderers = new Dictionary<Renderer, bool>();
        readonly bool previousCatalog;
        readonly string directory;
        readonly StringBuilder report = new StringBuilder();
        Fixture fixture;
        int stage, frame, activeLostSlot = -1, passiveLostSlot = -1;
        string previousActiveName;
        bool awaitingFile, finished;
        double deadline;
        DateTime requestedAt;

        public CaptureSession(RegrowthGame game, RegrowthUI liveUI)
        {
            live = game; ui = liveUI; previousGame = ui.game;
            random = Random.state; timeScale = Time.timeScale; progress = new Progress(live);
            previousCatalog = (bool)typeof(RegrowthUI).GetField("showCatalog", Flags).GetValue(ui);
            directory = Path.GetFullPath(Output);
        }
        public void Start()
        {
            try
            {
                Directory.CreateDirectory(directory);
                report.AppendLine("Actual Unity OnGUI skill capture / " + DateTime.UtcNow.ToString("o"));
                Random.InitState(17513);
                fixture = new Fixture(live, 60);
                fixture.game.actor.position = live.actor.position;
                fixture.game.gameCamera = live.gameCamera;
                fixture.game.world = live.world;
                fixture.game.deepBoundaryY = live.deepBoundaryY;
                fixture.game.explorationHint = live.explorationHint;
                foreach (var renderer in live.actor.GetComponentsInChildren<Renderer>(true))
                {
                    renderers[renderer] = renderer.enabled;
                    renderer.enabled = false;
                }
                ui.game = fixture.game;
                typeof(RegrowthUI).GetField("showCatalog", Flags).SetValue(ui, false);
                EditorApplication.update += Update;
                EditorApplication.playModeStateChanged += PlayModeChanged;
                AssemblyReloadEvents.beforeAssemblyReload += Reload;
                PrepareStage();
            }
            catch (Exception error) { Finish(error); }
        }
        void PrepareStage()
        {
            var g = fixture.game;
            if (stage == 1) fixture.GrowAll();
            if (stage == 2)
            {
                activeLostSlot = Lose(true);
                previousActiveName = RegrowthGame.Names[g.AbilityAt(activeLostSlot)];
                report.AppendLine("Lost active: " + previousActiveName);
            }
            if (stage == 3)
            {
                fixture.Heal(1);
                report.AppendLine("New active: " + g.SlotName(activeLostSlot));
            }
            if (stage == 4)
            {
                passiveLostSlot = Lose(false);
                report.AppendLine("Lost passive: " + RegrowthGame.Names[g.AbilityAt(passiveLostSlot)]);
            }
            if (stage == 5)
            {
                g.selectedSlot = passiveLostSlot;
                g.ToggleMenu();
            }
            // Let the screenshot focus on the owned list and the mature body.
            foreach (var remnant in g.remnants.ToArray()) if (remnant != null) Object.DestroyImmediate(remnant.gameObject);
            foreach (var effect in fixture.root.GetComponentsInChildren<RegrowthSkillEffect>(true))
                if (effect != null) Object.DestroyImmediate(effect.gameObject);
            g.noticeUntil = 0;
            g.newSkillAt = -10;
            g.actor.localScale = Vector3.one * g.CurrentBodyScale;
            for (int slot = 0; slot < 8; slot++) if (g.SlotAlive(slot)) g.regrewAt[slot] = Time.time - 5;
            if (g.PlayerVisual != null) g.PlayerVisual.RefreshVisual(Time.time + 5);
            Time.timeScale = 0;
            awaitingFile = false;
            frame = Time.frameCount + 3;
            deadline = EditorApplication.timeSinceStartup + 25;
        }
        int Lose(bool active)
        {
            int[] held = Held(fixture.game);
            // Seed the actual random Damage path so the illustrated example
            // loses the required type, without manually calling private Break.
            for (int seed = 0; seed < 2048; seed++)
            {
                Random.InitState(81021 + seed);
                int candidate = held[Random.Range(0, held.Length)];
                if (RegrowthGame.ActiveAbility(fixture.game.AbilityAt(candidate)) != active) continue;
                Random.InitState(81021 + seed);
                fixture.Damage(1);
                int lost = held.Single(slot => !fixture.game.SlotAlive(slot));
                if (RegrowthGame.ActiveAbility(fixture.game.AbilityAt(lost)) != active)
                    throw new InvalidOperationException("Capture damage unexpectedly selected the wrong slot type.");
                return lost;
            }
            throw new InvalidOperationException("Could not find a deterministic capture loss seed.");
        }
        void Update()
        {
            try
            {
                if (!EditorApplication.isPlaying) throw new InvalidOperationException("Play Mode ended during capture.");
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Timed out capturing " + Files[stage]);
                string path = Path.Combine(directory, Files[stage]);
                if (!awaitingFile)
                {
                    if (Time.frameCount < frame) return;
                    requestedAt = DateTime.UtcNow;
                    ScreenCapture.CaptureScreenshot(path);
                    awaitingFile = true;
                    return;
                }
                if (!ScreenshotReady(path)) return;
                report.AppendLine("Saved " + Files[stage] + " / " + fixture.game.LivingCount + " owned cards");
                stage++;
                if (stage == Files.Length) { Finish(null); return; }
                PrepareStage();
            }
            catch (Exception error) { Finish(error); }
        }
        bool ScreenshotReady(string path)
        {
            try
            {
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < requestedAt) return false;
                byte[] png = File.ReadAllBytes(path);
                return png.Length > 32 && png[0] == 137 && png[1] == 80 && png[2] == 78 && png[3] == 71;
            }
            catch (IOException) { return false; }
        }
        void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) Finish(new InvalidOperationException("Play Mode exited during capture."));
        }
        void Reload() { Finish(new InvalidOperationException("Scripts reloaded during capture.")); }
        void Finish(Exception error)
        {
            if (finished) return;
            finished = true;
            EditorApplication.update -= Update;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= Reload;
            if (ui != null)
            {
                ui.game = previousGame;
                typeof(RegrowthUI).GetField("showCatalog", Flags).SetValue(ui, previousCatalog);
            }
            foreach (var pair in renderers) if (pair.Key != null) pair.Key.enabled = pair.Value;
            if (fixture != null) fixture.Dispose();
            Random.state = random;
            Time.timeScale = timeScale;
            report.AppendLine(progress.Matches(live) ? "PASS Live progress preserved" : "FAIL Live progress changed");
            report.AppendLine(error == null ? "COMPLETE Six actual HUD/archive screenshots captured" : "FAIL " + error);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "capture-report.txt"), report.ToString());
            capture = null;
            if (error != null) Debug.LogError("Skill acquisition capture failed: " + error);
        }
    }
}
#endif
