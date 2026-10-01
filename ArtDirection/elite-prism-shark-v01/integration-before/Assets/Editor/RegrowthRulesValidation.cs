#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Synchronous integration checks use an inactive logic object and an isolated
// actor 10,000 units away. No live actor, enemy, progress, scene or asset is edited.
public static class RegrowthRulesValidation
{
    const string Output = "Logs/RulesUpdate/rules-validation.txt";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static bool running;
    static int checks, failures;
    static StringBuilder report;

    [MenuItem("Tools/Codex/Regrowth/Verify Current Gameplay Rules")]
    public static void RunLive()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || running)
            throw new InvalidOperationException("Rule validation requires unpaused Play Mode and no other rule validation.");
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (live == null || live.gameObject.scene.name != "Level")
            throw new InvalidOperationException("Start the Level scene before verifying gameplay rules.");
        running = true; checks = failures = 0;
        report = new StringBuilder("Current gameplay rules - " + DateTime.UtcNow.ToString("o") + "\n");
        float timeScale = Time.timeScale;
        Random.State random = Random.state;
        int liveHealth = live.Health, liveExperience = live.Experience, liveLimbs = live.LivingCount;
        Vector3 livePosition = live.actor.position;
        RegrowthPhase livePhase = live.Phase;
        var enemyPositions = live.enemies.Where(e => e != null).ToDictionary(e => e, e => e.transform.position);
        Fixture fixture = null;
        Application.logMessageReceived += Log;
        try
        {
            fixture = new Fixture(live);
            Time.timeScale = 1;
            InitialAndFatalDamage(fixture);
            GrowthAndRandomLoss(fixture);
            AbilitiesAndRemnants(fixture);
            WaterSafety(fixture);
            Layout(live);
        }
        catch (Exception exception)
        {
            failures++;
            report.AppendLine("FAIL " + exception);
        }
        finally
        {
            try { if (fixture != null) fixture.Dispose(); }
            catch (Exception exception) { failures++; report.AppendLine("FAIL fixture cleanup: " + exception); }
            Random.state = random;
            Time.timeScale = timeScale;
            bool preserved = live != null && live.Health == liveHealth && live.Experience == liveExperience &&
                live.LivingCount == liveLimbs && live.Phase == livePhase && live.actor.position == livePosition &&
                enemyPositions.All(pair => pair.Key != null && pair.Key.transform.position == pair.Value);
            checks++;
            if (!preserved) failures++;
            report.AppendLine((preserved ? "PASS " : "FAIL ") + "Live player health, experience, limbs, phase and all actor/enemy positions preserved");
            Application.logMessageReceived -= Log;
            running = false;
            report.AppendLine("Checks=" + checks + "; failures=" + failures);
            report.AppendLine(failures == 0 ? "PASS: current gameplay rules verified in isolated objects." : "FAIL: see checks above.");
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllText(Output, report.ToString());
        }
        if (failures != 0) throw new InvalidOperationException("Gameplay rule validation failed; see " + Output);
    }

    static void Log(string message, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        failures++; report.AppendLine("RUNTIME ERROR " + message + "\n" + stack);
    }
    static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
        report.AppendLine("PASS " + message);
    }
    static void Field(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Fields);
        if (field == null) throw new MissingFieldException(target.GetType().Name, name);
        field.SetValue(target, value);
    }
    static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, Fields).GetValue(target); }
    static void State(RegrowthGame game, string name, object value)
    { typeof(RegrowthGame).GetProperty(name, Fields).SetValue(game, value, null); }
    static void Call(object target, string name)
    { target.GetType().GetMethod(name, Fields).Invoke(target, null); }

    static void InitialAndFatalDamage(Fixture f)
    {
        var g = f.game;
        Check(g.Health == 12 && g.MaxHealth == 12 && g.UnlockedCount == 4 && g.LivingCount == 4,
            "Actual Awake starts with 12 HP and four living/unlocked tentacles");
        Check(Enumerable.Range(0, 4).All(i => g.abilities[i] == i) &&
            RegrowthGame.Keys[0] == "H" && RegrowthGame.Keys[1] == "J" &&
            RegrowthGame.Keys[4] == "K" && RegrowthGame.Keys[6] == "L", "Initial abilities and fixed H/J/K/L slot keys");
        g.Damage(1, true);
        Check(g.Health == 11 && g.LivingCount == 4 && g.Phase == RegrowthPhase.Playing, "First HP lost does not sever a tentacle");
        g.Damage(1, true);
        Check(g.Health == 10 && g.LivingCount == 4 && g.Phase == RegrowthPhase.Playing, "Second HP lost stays above the three-HP limb threshold");
        g.Damage(1, true);
        Check(g.Health == 9 && g.LivingCount == 3 && g.Phase == RegrowthPhase.Dead, "Third HP lost severs one random tentacle and immediately ends a four-limb run");
        g.Nutrition(3, 80);
        Check(g.Health == 9 && g.UnlockedCount == 4 && g.Phase == RegrowthPhase.Dead, "Nutrition cannot revive or upgrade a defeated player");
        f.Reset(4);
        int health = g.Health, remnantCount = g.remnants.Count;
        for (int slot = -1; slot <= 8; slot++) Check(!g.Detach(slot), "Manual detach is disabled for slot " + slot);
        Check(g.Health == health && g.LivingCount == 4 && g.remnants.Count == remnantCount, "Disabled detach has no health or remnant side effects");
        g.Nutrition(0, 80);
        Check(g.Health == 24 && g.MaxHealth == 24 && g.UnlockedCount == 8 && g.LivingCount == 8 &&
            g.PendingUpgrades == 0 && Time.timeScale == 1, "Four XP thresholds add four new limbs and 12 HP without an upgrade-choice pause");
        for (int slot = 0; slot < 8; slot++) Check(!g.Detach(slot), "Manual detach remains disabled after full growth, slot " + slot);
        Check(g.Health == 24 && g.LivingCount == 8, "Full-grown player cannot sacrifice a limb manually");
    }

    static void GrowthAndRandomLoss(Fixture f)
    {
        var g = f.game;
        var brokenSlots = new HashSet<int>();
        bool reassigned = false;
        for (int seed = 0; seed < 32; seed++)
        {
            f.Reset(8); Random.InitState(104729 + seed);
            float originalScale = g.CurrentBodyScale;
            g.Damage(3, true);
            int[] broken = Enumerable.Range(0, 8).Where(i => !g.intact[i]).ToArray();
            Check(g.Health == 21 && g.LivingCount == 7 && broken.Length == 1, "Threshold damage selects exactly one living slot, seed " + seed);
            brokenSlots.Add(broken[0]);
            Check(g.CurrentBodyScale < originalScale, "Body size follows living tentacles after damage, seed " + seed);
            g.Heal(1);
            Check(g.Health == 22 && g.LivingCount == 8 && g.abilities.Distinct().Count() == 8,
                "One HP across the threshold regrows an unused ability without duplicates, seed " + seed);
            f.Reset(5); Random.InitState(65537 + seed);
            g.Damage(3, true);
            int slot = Enumerable.Range(0, 5).First(i => !g.intact[i]);
            int previousAbility = g.abilities[slot];
            Check(!g.UseSkill(slot), "A broken slot cannot cast, seed " + seed);
            g.Heal(1);
            reassigned |= g.abilities[slot] != previousAbility;
            Check(RegrowthGame.ActiveAbility(g.abilities[slot]) == RegrowthGame.ActiveAbility(slot) &&
                Enumerable.Range(0, 5).Where(g.SlotAlive).Select(i => g.abilities[i]).Distinct().Count() == g.LivingCount,
                "Regrowth preserves the slot's active/passive type and excludes all living abilities, seed " + seed);
        }
        Check(brokenSlots.Count > 1, "Damage chooses different living slots across deterministic seeds");
        Check(reassigned, "Regrowth can assign a different unused ability");
        f.Reset(6); g.Damage(3, true);
        int oldBroken = Enumerable.Range(0, 6).First(i => !g.intact[i]);
        g.Nutrition(0, 20);
        Check(g.UnlockedCount == 7 && g.MaxHealth == 21 && g.Health == 18 && g.LivingCount == 6 && !g.intact[oldBroken],
            "An XP upgrade adds only its new slot and preserves an old broken slot");
        f.Reset(6); g.Damage(6, true); g.Nutrition(1, 20);
        Check(g.Health == 16 && g.MaxHealth == 21 && g.LivingCount == 6 && g.UnlockedCount == 7,
            "Nutrition heals across the 12-to-13 HP threshold before adding the XP-growth limb");
        f.Reset(8); g.Nutrition(0, 100);
        Check(g.Experience == 0 && g.UnlockedCount == 8, "Maximum growth no longer accumulates XP");
        f.Reset(8); g.Damage(3, true); var first = g.remnants[0];
        g.Damage(3, true); var second = g.remnants[1];
        g.Damage(3, true); var third = g.remnants[1];
        Check(g.remnants.Count == 2 && !g.remnants.Contains(first) && g.remnants[0] == second,
            "A third damage remnant replaces the oldest; the live list is capped at two");
        Check(Mathf.Abs(third.expires - Time.time - 6) < .01f, "Damage remnant lifetime is six seconds");
        g.Heal(1);
        Check(g.remnants.Count == 1 && g.remnants[0] == third, "Each regrowth consumes the oldest remaining remnant");
        f.Reset(5);
        RegrowthEnemy ordinary = f.Enemy(0);
        Check(g.CanSwallowEnemy(ordinary), "Five living tentacles can swallow an ordinary four-tier animal");
        g.Damage(3, true);
        Check(!g.CanSwallowEnemy(ordinary) && !g.CanSwallowEnemy(f.Enemy(4)) && !g.CanSwallowEnemy(f.Enemy(6)),
            "Damage can remove the swallow advantage; elites and the whale are never edible");
    }

    static void AbilitiesAndRemnants(Fixture f)
    {
        f.Reset(8);
        var g = f.game;
        RegrowthEnemy prey = f.Enemy(0);
        foreach (int passive in new[] { 2, 3, 5, 7 })
            Check(g.Has(passive) && !g.UseSkill(passive), "Passive ability " + passive + " is owned and cannot be manually cast");
        g.intact[3] = false;
        Check(!g.Has(3), "Quick swimming passive is removed while its tentacle is absent");
        g.intact[3] = true;
        f.PlacePrey(prey, 3.5f);
        Check(g.UseSkill(0) && prey.health == 100 - g.tuning.sweepDamage && prey.slowedUntil > Time.time,
            "H sweep reaches extended range and applies the sticky passive");
        g.intact[2] = false; g.readyAt[0] = 0; f.PlacePrey(prey, 3.5f);
        Check(g.UseSkill(0) && prey.health == 100, "Losing the long-tentacle passive removes extended sweep reach");
        g.intact[2] = true; g.intact[5] = false; g.readyAt[0] = 0; f.PlacePrey(prey, 3.5f);
        Check(g.UseSkill(0) && prey.health < 100 && prey.slowedUntil <= Time.time, "Losing the sticky passive removes the slow");
        g.intact[5] = true;
        f.Reset(8); g.facing = Vector2.right;
        Check(g.UseSkill(1) && Field<float>(g, "dashUntil") > Time.time && Field<Vector2>(g, "dashDirection") == Vector2.right,
            "J starts jet propulsion along the committed facing");
        Check(!g.UseSkill(1), "Jet propulsion respects cooldown");
        g.Damage(1, true);
        Check(g.Health == 23, "Jet propulsion does not grant invulnerability");
        Check(g.UseSkill(4) && g.InkUntil > Time.time && g.HiddenFrom((Vector2)g.actor.position + Vector2.right * 5),
            "K ink hides the actor within the ink cloud");
        State(g, "InkUntil", 0f);
        Check(g.UseSkill(6) && g.CamoUntil > Time.time, "L camouflage activates");
        g.Bite(); Check(g.CamoUntil == 0, "Biting cancels camouflage");
        g.readyAt[6] = 0; g.UseSkill(6); g.Damage(1, true);
        Check(g.CamoUntil == 0, "Taking damage cancels camouflage");
        f.Reset(8); g.Damage(2, true); g.Nutrition(1, 0);
        Check(g.Health == 24, "Intact digestion adds exactly one extra point to nutrition healing");
        f.Reset(8); g.Damage(2, true); g.intact[7] = false; g.Nutrition(1, 0);
        Check(g.Health == 23, "Missing digestion does not grant the additional healing point");
        f.Reset(8); f.PlacePrey(prey, 1.5f);
        g.ToggleMenu();
        Check(g.MenuOpen && Time.timeScale == 0 && !g.UseSkill(0), "The skills menu pauses and blocks active casts");
        g.Bite(); Check(prey.health == 100, "Biting cannot damage enemies through the paused menu");
        g.ToggleMenu(); Check(!g.MenuOpen && Time.timeScale == 1, "Closing the menu restores gameplay time");
        f.Reset(8); f.PlacePrey(prey, 1.5f);
        var remnantObject = new GameObject("Rules probe sweep remnant");
        remnantObject.transform.position = g.actor.position;
        var remnant = remnantObject.AddComponent<RegrowthRemnant>();
        remnant.Initialize(g, 0, false, false);
        Check(prey.health == 100 - g.tuning.remnantSweepDamage && g.tuning.remnantSweepDamage < g.tuning.sweepDamage,
            "Detached sweep remnant deals the weaker residual damage rather than a full active sweep");
    }

    static void WaterSafety(Fixture f)
    {
        var g = f.game;
        for (int kind = 0; kind < 4; kind++)
        {
            f.Reset(8); g.actor.position = f.origin + Vector3.up * 10;
            var enemy = f.Enemy(kind); enemy.transform.position = g.actor.position;
            enemy.state = "冲锋"; Field(enemy, "nextAttack", 0f); Field(enemy, "heading", Vector2.zero);
            Field(enemy, "swimVelocity", Vector2.zero); Field(enemy, "nextDecision", Time.time + 100);
            Physics2D.SyncTransforms(); Call(enemy, "Update");
            Check(g.Health == 24 && enemy.state == "游弋" && !enemy.IsHostile,
                "Shallow species " + kind + " never attacks or damages on body overlap");
        }
        foreach (int kind in new[] { 4, 5, 6 })
        {
            f.Reset(8); g.actor.position = f.origin + Vector3.up * .1f;
            var enemy = f.Enemy(kind); enemy.transform.position = f.origin + Vector3.down * .1f;
            Field(enemy, "nextAttack", 0f); enemy.state = "游弋"; Call(enemy, "Update");
            Check(enemy.state == "游弋", "Hostile kind " + kind + " does not acquire a shallow-water target");
            enemy.state = kind == 5 ? "巨蟹预警" : "冲锋";
            Field(enemy, "stateUntil", kind == 5 ? Time.time - 1 : Time.time + 5);
            Field(enemy, "attackCenter", (Vector2)g.actor.position); Field(enemy, "committedDirection", Vector2.up);
            Physics2D.SyncTransforms(); Call(enemy, "Update");
            Check(g.Health == 24 && enemy.transform.position.y < g.deepBoundaryY,
                "Committed attack kind " + kind + " cannot hit a shallow player or cross the boundary");
            if (kind == 6)
            {
                enemy.state = "深渊巨口"; Field(enemy, "stateUntil", Time.time + 3);
                Vector3 before = g.actor.position; Call(enemy, "Update");
                Check(g.actor.position == before && g.Health == 24, "Whale suction cannot drag or damage a shallow-water player");
            }
            f.Reset(8); g.actor.position = f.origin + Vector3.down * 10;
            enemy.transform.position = g.actor.position;
            enemy.state = kind == 5 ? "巨蟹预警" : "冲锋";
            Field(enemy, "stateUntil", kind == 5 ? Time.time - 1 : Time.time + 5);
            Field(enemy, "committedDirection", Vector2.zero); Field(enemy, "attackCenter", (Vector2)g.actor.position);
            Physics2D.SyncTransforms(); Call(enemy, "Update");
            int damage = kind == 4 ? g.tuning.chargeEliteDamage : kind == 5 ? g.tuning.slowEliteDamage : g.tuning.bossDamage;
            Check(g.Health == 24 - damage, "Hostile kind " + kind + " still deals configured attack damage in deep water");
        }
    }

    static void Layout(RegrowthGame live)
    {
        Vector2 boss = live.bossPosition;
        Check(live.world.Contains(boss) && boss.x < live.world.xMin + live.world.width * .35f &&
            boss.y < live.world.yMin + live.world.height * .35f && boss.y < live.deepBoundaryY,
            "Whale spawn lies in the lower-left deep-water part of the actual Level");
        Check(Physics2D.OverlapCircle(boss, 1.3f, live.terrainLayers) == null, "Whale spawn clears its terrain movement radius");
        Check(live.tuning.normalDamage == 0, "Live shallow-animal damage tuning is zero");
        var normal = live.enemies.Where(e => e != null && e.kind < 4).ToArray();
        Check(live.tuning.shallowPopulation == 32 && normal.Length == 32,
            "Actual Level spawns the configured 32 shallow-water animals");
        Check(Enumerable.Range(0, 4).All(kind => normal.Any(e => e.kind == kind)),
            "All four ordinary species are represented in the live shallow population");
        Check(normal.All(e => !e.IsHostile && e.transform.position.y >= live.deepBoundaryY), "All live ordinary animals stay passive and in shallow water");
        Check(live.enemies.Count(e => e != null && e.kind == 4) == 1 &&
            live.enemies.Count(e => e != null && e.kind == 5) == 1 && live.enemies.Count(e => e != null && e.kind == 6) == 1,
            "Live Level retains two distinct elites and one whale boss");
    }

    sealed class Fixture : IDisposable
    {
        public readonly Vector3 origin = new Vector3(10000, 10000, 0);
        public readonly RegrowthGame game;
        readonly GameObject root;
        readonly RegrowthTuning tuning;
        readonly HashSet<int> existingEffects;
        readonly Dictionary<int, RegrowthEnemy> enemies = new Dictionary<int, RegrowthEnemy>();

        public Fixture(RegrowthGame live)
        {
            existingEffects = new HashSet<int>(Resources.FindObjectsOfTypeAll<RegrowthEffect>().Select(e => e.GetInstanceID()));
            root = new GameObject("Isolated gameplay rule probes") { hideFlags = HideFlags.HideAndDontSave };
            var controller = new GameObject("Inactive probe logic"); controller.transform.SetParent(root.transform); controller.SetActive(false);
            game = controller.AddComponent<RegrowthGame>(); game.enabled = false;
            tuning = Object.Instantiate(live.tuning); tuning.shallowPopulation = 0; tuning.deepPopulation = 0;
            game.tuning = tuning; game.bodySprite = live.bodySprite; game.playerArt = null;
            game.fishSprites = live.fishSprites; game.swimFrames = live.swimFrames; game.enemyArt = live.enemyArt;
            game.fishPixelMaterial = live.fishPixelMaterial; game.normalEnemyWorldSize = live.normalEnemyWorldSize;
            game.world = new Rect(origin.x - 100, origin.y - 100, 200, 200); game.deepBoundaryY = origin.y; game.terrainLayers = 0;
            game.chargeElitePosition = origin + new Vector3(30, -25);
            game.slowElitePosition = origin + new Vector3(40, -25);
            game.bossPosition = origin + new Vector3(50, -25);
            var actor = new GameObject("Isolated rule actor"); actor.transform.SetParent(root.transform); actor.transform.position = origin + Vector3.down * 10;
            actor.AddComponent<SpriteRenderer>().sprite = game.bodySprite; game.actor = actor.transform;
            var camera = new GameObject("Disabled probe camera"); camera.transform.SetParent(root.transform);
            game.gameCamera = camera.AddComponent<Camera>(); game.gameCamera.enabled = false; game.gameCamera.orthographic = true;
            Call(game, "Awake");
            foreach (var enemy in game.enemies) { enemy.transform.SetParent(root.transform, true); enemy.enabled = false; enemies[enemy.kind] = enemy; }
        }

        public void Reset(int count)
        {
            CleanEffects(); game.remnants.Clear();
            State(game, "Phase", RegrowthPhase.Playing); State(game, "Health", count * 3); State(game, "UnlockedCount", count);
            State(game, "Experience", 0); State(game, "PendingUpgrades", 0); State(game, "MenuOpen", false);
            State(game, "CamoUntil", 0f); State(game, "InkUntil", 0f);
            Field(game, "nextHit", 0f); Field(game, "nextBite", 0f); Field(game, "dashUntil", 0f);
            game.damageBonus = game.speedBonus = game.cooldownBonus = game.fastWaterUntil = 0;
            game.actor.position = origin + Vector3.down * 10; game.actor.localScale = Vector3.one; game.facing = Vector2.right;
            for (int i = 0; i < 8; i++) { game.unlocked[i] = game.intact[i] = i < count; game.abilities[i] = i; game.readyAt[i] = 0; }
            foreach (var enemy in enemies.Values)
            {
                enemy.transform.position = origin + new Vector3(30 + enemy.kind * 5, -30);
                enemy.health = enemy.maxHealth = 100; enemy.state = "游弋";
                Field(enemy, "nextAttack", Time.time + 100); Field(enemy, "swimVelocity", Vector2.zero);
            }
            Time.timeScale = 1;
        }

        public RegrowthEnemy Enemy(int kind)
        {
            RegrowthEnemy enemy;
            if (enemies.TryGetValue(kind, out enemy)) return enemy;
            enemy = game.SpawnEnemy(kind, origin + new Vector3(30 + kind * 5, kind < 4 ? 20 : -20));
            enemy.transform.SetParent(root.transform, true); enemy.enabled = false; enemies.Add(kind, enemy); return enemy;
        }
        public void PlacePrey(RegrowthEnemy enemy, float distance)
        {
            enemy.transform.position = game.actor.position + Vector3.right * distance;
            enemy.health = enemy.maxHealth = 100; enemy.slowedUntil = 0;
            game.facing = Vector2.right; Field(game, "nextBite", 0f);
        }
        void CleanEffects()
        {
            // Some remnants (the short-lived slime field) own their visual as a
            // child. Destroy their gameplay root by owner identity first; clearing
            // only RegrowthEffect leaves the parent updating a destroyed actor.
            // Resource scans also include remnants already removed from the FIFO
            // list but still waiting for Unity's deferred Destroy at frame end.
            DestroyOwned<RegrowthRemnant>();
            DestroyOwned<RegrowthNutrient>();
            DestroyOwned<RegrowthBubble>();
            foreach (var effect in Resources.FindObjectsOfTypeAll<RegrowthEffect>())
                if (effect != null && effect.gameObject.scene.IsValid() && !existingEffects.Contains(effect.GetInstanceID())) Object.DestroyImmediate(effect.gameObject);
        }
        T[] Owned<T>() where T : MonoBehaviour
        {
            return Resources.FindObjectsOfTypeAll<T>().Where(component => component != null && component.gameObject.scene.IsValid() &&
                ReferenceEquals(Field<RegrowthGame>(component, "game"), game)).ToArray();
        }
        void DestroyOwned<T>() where T : MonoBehaviour
        {
            foreach (var component in Owned<T>())
                if (component != null) { component.enabled = false; Object.DestroyImmediate(component.gameObject); }
        }
        public void Dispose()
        {
            CleanEffects();
            DestroyOwned<RegrowthEnemy>();
            if (root != null) Object.DestroyImmediate(root);
            if (tuning != null) Object.DestroyImmediate(tuning);
            Check(Owned<RegrowthRemnant>().Length == 0, "No fixture-owned remnant survives cleanup, including child-only slime visuals");
            Check(Owned<RegrowthEnemy>().Length == 0, "No fixture-owned enemy survives cleanup");
            Check(Owned<RegrowthNutrient>().Length == 0, "No fixture-owned nutrient survives cleanup");
            Check(Owned<RegrowthBubble>().Length == 0, "No fixture-owned boss bubble survives cleanup");
            Check(!Resources.FindObjectsOfTypeAll<RegrowthEffect>().Any(effect => effect != null && effect.gameObject.scene.IsValid() &&
                !existingEffects.Contains(effect.GetInstanceID())), "No fixture-created visual effect survives cleanup");
        }
    }
}
#endif
