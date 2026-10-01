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

public static class RegrowthMeleeValidation
{
    const string Output = "ArtDirection/melee-whip-v01/";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static StringBuilder report;
    static int failures, checks;
    static void CleanProbes()
    {
        foreach (var obj in Resources.FindObjectsOfTypeAll<GameObject>())
            if (obj != null && obj.name == "Isolated melee verification") Object.DestroyImmediate(obj);
    }
    static void Check(bool pass, string text)
    {
        checks++; if (!pass) failures++;
        report.AppendLine((pass ? "PASS " : "FAIL ") + text);
    }
    static void Set(object obj, string name, object value)
    {
        var field = obj.GetType().GetField(name, Flags) ?? obj.GetType().GetField("<" + name + ">k__BackingField", Flags);
        field.SetValue(obj, value);
    }

    [MenuItem("Tools/Codex/Combat/Verify Tentacle Whip")]
    public static void Verify()
    {
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (!EditorApplication.isPlaying || live == null) throw new InvalidOperationException("Start Level play mode first.");
        CleanProbes();
        report = new StringBuilder("Tentacle whip integration checks - " + DateTime.UtcNow.ToString("o") + "\n");
        failures = checks = 0;
        float timescale = Time.timeScale;
        var random = UnityEngine.Random.state;
        try
        {
            using (var f = new Fixture(live))
            {
                var g = f.game;
                var e = f.Prey(Vector2.right * 1.9f, 4);
                g.GrantCamo(4); g.Bite();
                Check(e.health == 4 && !e.IsDefeated, "Anticipation does not damage the target");
                Check(g.CamoUntil == 0, "Starting the whip cancels camouflage");
                f.Tick(.07f);
                Check(e.health == 4 && f.Meals.Length == 0, "No damage or mouth before contact");
                f.Tick(.06f);
                Check(e.health == 2 && g.MeleeAttack.Connected, "One melee hit deals the original two damage at 120 ms");
                Check(f.Meals.Length == 0 && g.PlayerVisual.CurrentFaceSprite != g.playerArt.faceBite, "Nonlethal hit never starts feeding");
                g.Bite(); f.Tick(.03f);
                Check(e.health == 2, "Holding SPACE during the same strike cannot apply extra damage");
                f.Tick(.3f); f.Ready(); g.Bite(); f.Tick(.13f);
                Check(e.IsDefeated && !g.enemies.Contains(e), "Second strike confirms the kill before feeding");
                var meal = f.Meals.Single();
                Check(!meal.MouthOpen && g.Experience == 0, "The killed prey echo starts after contact and grants no duplicate XP");
                var nutrient = Resources.FindObjectsOfTypeAll<RegrowthNutrient>().Single(n =>
                    (RegrowthGame)typeof(RegrowthNutrient).GetField("game", Flags).GetValue(n) == g);
                Check(nutrient.GetComponent<RegrowthEffect>() == null, "Feeding replaces the pickup ring during the kill animation");
                nutrient.transform.position = g.actor.position;
                typeof(RegrowthNutrient).GetMethod("Update", Flags).Invoke(nutrient, null);
                Check(g.Experience == 5, "The original nutrient collector still grants exactly one kill reward");
                meal.Advance(.1f); g.PlayerVisual.RefreshVisual(Time.time);
                Check(meal.MouthOpen && g.PlayerVisual.CurrentFaceSprite == g.playerArt.faceBite, "Only a confirmed kill opens the mouth");
                Check(meal.GetComponentsInChildren<Collider2D>().Length == 0, "Feeding prey is visual only, without collision or extra damage");
                meal.Advance(.44f); g.PlayerVisual.RefreshVisual(Time.time);
                Check(g.PlayerVisual.CurrentFaceSprite != g.playerArt.faceBite, "Mouth closes after swallowing");
                Check(g.Experience == 5, "Finishing the swallow does not repeat the collected reward");
            }
            foreach (Vector2 direction in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down, new Vector2(1, 1).normalized })
            using (var f = new Fixture(live))
            {
                var g = f.game; g.facing = direction;
                var front = f.Prey(direction * 1.9f, 20); var back = f.Prey(-direction * 1.2f, 20);
                g.Bite(); f.Tick(.13f);
                Check(front.health == 18 && back.health == 20, "Directional melee hits in front only: " + direction);
            }
            using (var f = new Fixture(live))
            {
                var g = f.game;
                var far = f.Prey(Vector2.right * 2.21f, 20);
                g.Bite(); f.Tick(.13f);
                Check(far.health == 20 && f.Meals.Length == 0, "Whiff beyond the original 2.2-unit reach creates no mouth or damage");
                f.Tick(.3f); f.Ready(); far.transform.position = g.actor.position + Vector3.right * 2;
                g.Bite(); far.transform.position = g.actor.position + Vector3.right * 3; f.Tick(.13f);
                Check(far.health == 20, "Target leaving melee range during wind-up escapes the strike");
                f.Tick(.3f); f.Ready(); far.transform.position = g.actor.position + Vector3.right * 1.9f;
                g.Bite(); g.ToggleMenu(); f.Tick(.2f);
                Check(far.health == 20 && g.MeleeAttack.Age == 0, "Menu freezes both wind-up and damage");
                g.ToggleMenu(); f.Tick(.13f);
                Check(far.health == 18, "Closing menu resumes one pending strike");
                f.Tick(.3f); f.Ready(); g.Bite(); Set(g, "Phase", RegrowthPhase.Dead); f.Tick(.2f);
                Check(far.health == 18 && !g.MeleeAttack.IsStriking, "Death cancels the pending attack");
            }
            using (var f = new Fixture(live))
            {
                var g = f.game; var e = f.Prey(Vector2.right * 1.9f, 20);
                var wall = new GameObject("Melee occlusion probe"); wall.transform.SetParent(f.root.transform);
                wall.layer = 8; wall.transform.position = g.actor.position + Vector3.right;
                wall.AddComponent<BoxCollider2D>().size = new Vector2(.2f, 3);
                g.terrainLayers = 1 << 8; Physics2D.SyncTransforms(); g.Bite(); f.Tick(.13f);
                Check(e.health == 20, "Melee does not strike through terrain");
            }
            using (var f = new Fixture(live))
            {
                var g = f.game; g.Nutrition(0, 20);
                var prey = f.Prey(Vector2.right * 1.9f, 4);
                g.Bite(); f.Tick(.13f);
                Check(prey.IsDefeated && g.Experience == 5, "Larger octopus retains instant prey defeat and exactly one nutrition reward");
                f.Meals.Single().Advance(.3f);
                Check(g.Experience == 5, "Eating animation does not add a second reward");
                g.ToggleMenu(); var meal = f.Meals.Single(); float before = meal.Age; meal.Advance(.2f);
                Check(meal.Age == before, "Feeding freezes with the skill menu"); g.ToggleMenu();
            }
            using (var f = new Fixture(live))
            {
                var g = f.game; var boss = f.Prey(Vector2.right * 1.9f, 2); boss.kind = 6;
                g.Bite(); f.Tick(.13f);
                Check(g.Phase == RegrowthPhase.Won, "Lethal boss strike still triggers victory");
                var meal = f.Meals.Single(); meal.Advance(.2f); f.Tick(.2f);
                Check(meal.MouthOpen && g.MeleeAttack.Age > .3f, "Victory freeze allows the finishing animation to complete");
                meal.Advance(.4f); g.PlayerVisual.RefreshVisual(Time.time);
                Check(g.PlayerVisual.CurrentFaceSprite != g.playerArt.faceBite, "Victory finishing mouth closes");
            }
        }
        catch (Exception error) { failures++; report.AppendLine(error.ToString()); }
        finally
        {
            Check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o != null && o.name == "Isolated melee verification"), "All isolated test actors are destroyed immediately");
            Time.timeScale = timescale; UnityEngine.Random.state = random;
            report.AppendLine(checks + " checks; " + failures + " failures");
            Directory.CreateDirectory(Output); File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures > 0) throw new InvalidOperationException("Melee validation failed: " + failures + "; see " + Output + "validation.txt");
    }

    [MenuItem("Tools/Codex/Combat/Capture Tentacle Whip")]
    public static void Capture()
    {
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (!EditorApplication.isPlaying || live == null) throw new InvalidOperationException("Start Level play mode first.");
        CleanProbes();
        float timescale = Time.timeScale; var random = UnityEngine.Random.state;
        RenderTexture prior = RenderTexture.active;
        const int width = 800, height = 440, frames = 100;
        var rt = RenderTexture.GetTemporary(width, height, 24); rt.filterMode = FilterMode.Point;
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
        var sheet = new Texture2D(width * 3, height * 2, TextureFormat.RGBA32, false);
        int[] samples = { 6, 10, 14, 46, 55, 64 };
        try
        {
            Directory.CreateDirectory(Output + "frames");
            using (var f = new Fixture(live))
            {
                var g = f.game; var prey = f.Prey(Vector2.right * 1.65f, 4);
                var camera = g.gameCamera; camera.targetTexture = rt; camera.orthographicSize = 1.8f;
                camera.aspect = width / (float)height; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.02f, .09f, .14f); camera.allowHDR = camera.allowMSAA = false;
                camera.transform.position = g.actor.position + new Vector3(.6f, -.1f, -10);
                for (int frame = 0; frame < frames; frame++)
                {
                    if (frame == 6 || frame == 42) { f.Ready(); g.Bite(); }
                    foreach (var meal in f.Meals) if (meal.enabled) meal.Advance(1f / 60);
                    f.Tick(1f / 60);
                    camera.Render(); RenderTexture.active = rt;
                    image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                    File.WriteAllBytes(Output + "frames/frame-" + frame.ToString("D4") + ".png", image.EncodeToPNG());
                    int cell = Array.IndexOf(samples, frame);
                    if (cell >= 0) sheet.SetPixels((cell % 3) * width, (1 - cell / 3) * height, width, height, image.GetPixels());
                }
                sheet.Apply(); File.WriteAllBytes(Output + "attack-sequence.png", sheet.EncodeToPNG());
                if (!prey.IsDefeated) throw new InvalidOperationException("Capture must include a confirmed kill and feeding.");
            }
        }
        finally
        {
            RenderTexture.active = prior; RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image); Object.DestroyImmediate(sheet);
            Time.timeScale = timescale; UnityEngine.Random.state = random;
        }
    }

    internal sealed class Fixture : IDisposable
    {
        public readonly GameObject root;
        public readonly RegrowthGame game;
        readonly RegrowthTuning tuning;
        readonly HashSet<int> oldObjects;
        public RegrowthMealEffect[] Meals { get { return root.GetComponentsInChildren<RegrowthMealEffect>(true).Where(m => m.enabled).ToArray(); } }
        public Fixture(RegrowthGame live)
        {
            oldObjects = new HashSet<int>(Resources.FindObjectsOfTypeAll<GameObject>().Select(o => o.GetInstanceID()));
            root = new GameObject("Isolated melee verification") { hideFlags = HideFlags.HideAndDontSave };
            var logic = new GameObject("Inactive isolated game"); logic.transform.SetParent(root.transform); logic.SetActive(false);
            game = logic.AddComponent<RegrowthGame>(); game.enabled = false;
            tuning = Object.Instantiate(live.tuning); tuning.shallowPopulation = tuning.deepPopulation = 0;
            game.tuning = tuning; game.playerArt = live.playerArt; game.bodySprite = live.bodySprite;
            game.fishSprites = live.fishSprites; game.enemyArt = live.enemyArt; game.swimFrames = live.swimFrames;
            game.terrainLayers = 0; game.world = new Rect(9900, 9900, 200, 200); game.deepBoundaryY = 9990;
            var actor = new GameObject("Probe octopus"); actor.transform.SetParent(root.transform); actor.transform.position = new Vector3(10000, 10000);
            var body = actor.AddComponent<SpriteRenderer>(); body.sortingLayerName = "GameObjects"; body.sortingOrder = 10; game.actor = actor.transform;
            var camera = new GameObject("Probe camera"); camera.transform.SetParent(root.transform); game.gameCamera = camera.AddComponent<Camera>();
            game.gameCamera.enabled = false; game.gameCamera.orthographic = true;
            typeof(RegrowthGame).GetMethod("Awake", Flags).Invoke(game, null);
            // Isolate baseline whip behavior from the randomized starting pool.
            for(int i=0;i<8;i++)game.abilities[i]=i;
            foreach (var enemy in game.enemies.ToArray()) Object.DestroyImmediate(enemy.gameObject);
            game.enemies.Clear();
        }
        public RegrowthEnemy Prey(Vector2 offset, int health)
        {
            var enemy = game.SpawnEnemy(0, (Vector2)game.actor.position + offset);
            enemy.transform.SetParent(root.transform, true); enemy.enabled = false; enemy.health = health;
            if (enemy.EnemyVisual != null) enemy.EnemyVisual.enabled = false;
            return enemy;
        }
        public void Ready() { Set(game, "nextBite", 0f); }
        public void Tick(float seconds)
        {
            if (game.MeleeAttack != null) game.MeleeAttack.Advance(seconds);
            game.PlayerVisual.RefreshVisual(Time.time);
        }
        public void Dispose()
        {
            // HideAndDontSave objects can be outside an ordinary scene. Always
            // destroy the known fixture root instead of filtering by scene ID.
            if (root != null) Object.DestroyImmediate(root);
            foreach (var obj in Resources.FindObjectsOfTypeAll<GameObject>())
                if (obj != null && obj.scene.IsValid() && !oldObjects.Contains(obj.GetInstanceID()) && obj.transform.parent == null)
                    Object.DestroyImmediate(obj);
            Object.DestroyImmediate(tuning);
        }
    }
}
#endif
