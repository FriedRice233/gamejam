#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public static class RegrowthLocalizationValidation
{
    const string Output = "ArtDirection/localization-v01/";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static CaptureSession capture;
    public static bool IsCapturing { get { return capture != null; } }
    sealed class Preference : IDisposable
    {
        readonly bool exists = PlayerPrefs.HasKey(RegrowthLocalization.PreferenceKey);
        readonly int saved = PlayerPrefs.GetInt(RegrowthLocalization.PreferenceKey);
        readonly RegrowthLanguage language = RegrowthLocalization.Language;
        public void Dispose()
        {
            RegrowthLocalization.SetLanguage(language);
            if (exists) PlayerPrefs.SetInt(RegrowthLocalization.PreferenceKey, saved);
            else PlayerPrefs.DeleteKey(RegrowthLocalization.PreferenceKey);
            PlayerPrefs.Save();
            RegrowthLocalization.ReloadPreference();
        }
    }
    [MenuItem("Tools/Codex/Localization/Verify Bilingual Game")]
    public static void Verify()
    {
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (!EditorApplication.isPlaying || live == null) throw new InvalidOperationException("Requires Play Mode and the game.");
        var random = Random.state;
        float scale = Time.timeScale;
        string before = JsonUtility.ToJson(live);
        var report = new StringBuilder("Bilingual runtime verification / " + DateTime.UtcNow.ToString("o") + "\n");
        int checks = 0, failures = 0;
        Action<bool, string> check = (ok, label) => { checks++; if (!ok) failures++; report.AppendLine((ok ? "PASS " : "FAIL ") + label); };
        using (var preference = new Preference())
        try
        {
            PlayerPrefs.DeleteKey(RegrowthLocalization.PreferenceKey);
            RegrowthLocalization.ReloadPreference();
            check(RegrowthLocalization.Language == RegrowthLanguage.English, "New installations default to English");
            PlayerPrefs.SetInt(RegrowthLocalization.PreferenceKey, 99);
            RegrowthLocalization.ReloadPreference();
            check(RegrowthLocalization.Language == RegrowthLanguage.English, "Invalid preferences fall back to English");
            foreach (var entry in RegrowthLocalization.AllEntries)
            {
                check(!string.IsNullOrWhiteSpace(entry.en) && !Regex.IsMatch(entry.en, "[\\u3400-\\u9fff]"), "Complete English entry / " + entry.key);
                check(!string.IsNullOrWhiteSpace(entry.zh), "Complete Chinese entry / " + entry.key);
                string[] en = Regex.Matches(entry.en, @"\{\d+(?::[^}]+)?\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToArray();
                string[] zh = Regex.Matches(entry.zh, @"\{\d+(?::[^}]+)?\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToArray();
                check(en.SequenceEqual(zh), "Matching format placeholders / " + entry.key);
            }
            Random.InitState(5031);
            using (var fixture = new RegrowthSkillAcquisitionValidation.Fixture(live, 130))
            {
                fixture.GrowAll();
                var g = fixture.game;
                int slot = g.HeldSkillSlots(true)[0];
                g.readyAt[slot] = Time.time + 1.75f; g.cooldownDuration[slot] = 2;
                g.newSkillAbilityId = g.AbilityAt(slot); g.newSkillName = g.SlotName(slot); g.newSkillAt = Time.time;
                g.SayLocalized("notice.newSkill", 5, RegrowthLocalization.AbilityArgument(g.AbilityAt(slot)));
                g.TogglePause();
                string progress = JsonUtility.ToJson(g);
                foreach (RegrowthLanguage language in new[] { RegrowthLanguage.Chinese, RegrowthLanguage.English })
                {
                    RegrowthLocalization.SetLanguage(language);
                    bool chinese = language == RegrowthLanguage.Chinese;
                    check(PlayerPrefs.GetInt(RegrowthLocalization.PreferenceKey) == (int)language, "Language saved / " + language);
                    RegrowthLocalization.ReloadPreference();
                    check(RegrowthLocalization.Language == language, "Saved language reloads / " + language);
                    check(JsonUtility.ToJson(g) == progress && g.MenuOpen && g.PauseScreen && Time.timeScale == 0,
                        "Switch preserves progress, skill IDs, key assignments, cooldowns and pause / " + language);
                    check(g.CurrentNotice.Contains(g.SlotName(slot)) && Regex.IsMatch(g.CurrentNotice, "[\\u3400-\\u9fff]") == chinese,
                        "Active formatted notice updates its nested skill name / " + language);
                    check(g.NewSkillDisplayName == g.SlotName(slot) && g.Has(g.newSkillAbilityId),
                        "New-skill metadata retains its owned ability ID / " + language);
                    foreach (int id in Enumerable.Range(0, RegrowthAbilities.Count))
                        check(new[] { g.SlotName(Array.IndexOf(g.abilities, id)), RegrowthGame.Names[id], RegrowthGame.Effects[id], RegrowthGame.RemnantEffects[id] }
                            .Skip(1).All(value => Regex.IsMatch(value, "[\\u3400-\\u9fff]") == chinese), "Name, description and remnant switch / " + language + "/" + id);
                    foreach (int passive in g.HeldSkillSlots(false))
                        check(g.SlotKey(passive) == RegrowthLocalization.Text("status.passive") && fixture.ui.HeldSkillStatus(passive) == RegrowthLocalization.Text("status.passiveHeld"), "Passive presentation is localized / " + language + "/" + passive);
                    check(RegrowthLocalization.EnemyState("棱镜凝聚") == (chinese ? "棱镜凝聚" : "Prism Focus"), "Prism AI state is translated only for display / " + language);
                    check(RegrowthLocalization.Font.HasCharacter(chinese ? '触' : 'W'), "Font contains the selected language's glyphs / " + language);
                    check(RegrowthLocalization.Matches("legacy.controls", "WASD  SWIM     SPACE  BOOST     CLICK  BUBBLES     M  MAP     F  FIND ME"),
                        "Serialized legacy controls are recognized in either selected language / " + language);
                    var small = new GUIStyle { font=RegrowthLocalization.Font, fontSize=14, wordWrap=true };
                    var armName = new GUIStyle(small) { fontSize=13 };
                    foreach(int id in Enumerable.Range(0,RegrowthAbilities.Count))
                    {
                        check(small.CalcHeight(new GUIContent(RegrowthGame.Effects[id]),337)<=91 &&
                              small.CalcHeight(new GUIContent(RegrowthGame.RemnantEffects[id]),332)<=65,
                              "Archive description and remnant fit their actual bounds / "+language+"/"+id);
                        check(armName.CalcHeight(new GUIContent(RegrowthGame.Names[id]),116)<=40,
                              "Skill name fits its arm card / "+language+"/"+id);
                    }
                }
                g.TogglePause();
                fixture.Damage(1); fixture.Heal(1);
                check(g.LivingCount == 8 && g.HeldSkillSlots(true).Length == 4 && g.HeldSkillSlots(false).Length == 4,
                    "Damage and random regrowth still work after language changes");
            }
        }
        catch(Exception error) { failures++;report.AppendLine("FAIL "+error); }
        finally { Random.state = random; Time.timeScale = scale; }
        check(JsonUtility.ToJson(live) == before, "Live gameplay state preserved by verification");
        check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o=>o!=null&&o.name=="Skill acquisition fixture 130"),
            "This localization verification cleans up its own temporary actor and game");
        report.AppendLine("Checks: " + checks + "; failures: " + failures);
        Directory.CreateDirectory(Output); File.WriteAllText(Output + "validation.txt", report.ToString());
        if (failures != 0) throw new InvalidOperationException("Localization verification failed: " + failures);
        Debug.Log("Localization verification passed " + checks + " checks.");
    }
    [MenuItem("Tools/Codex/Localization/Capture Both Languages")]
    public static void Capture()
    {
        var live = Object.FindObjectOfType<RegrowthGame>();
        var ui = Object.FindObjectsOfType<RegrowthUI>().FirstOrDefault(candidate => candidate.game == live && candidate.enabled);
        if (!EditorApplication.isPlaying || live == null || ui == null) throw new InvalidOperationException("Requires unpaused Play Mode and the HUD.");
        if (capture != null) throw new InvalidOperationException("Localization capture already running.");
        capture = new CaptureSession(live, ui); capture.Start();
    }
    sealed class CaptureSession
    {
        readonly RegrowthGame live;
        readonly RegrowthUI ui;
        readonly Preference preference = new Preference();
        readonly Random.State random = Random.state;
        readonly float timeScale = Time.timeScale, volume = AudioListener.volume;
        readonly Dictionary<Renderer, bool> renderers = new Dictionary<Renderer, bool>();
        readonly string[] screens = { "hud", "archive", "guide", "guide-bottom", "pause", "elite", "boss", "end", "menu", "options" };
        readonly StringBuilder report = new StringBuilder();
        readonly bool liveEnabled, catalog;
        readonly Vector2 catalogScroll;
        RegrowthSkillAcquisitionValidation.Fixture fixture;
        GameObject menuObject;
        MainMenuController menu;
        RegrowthEnemy enemy;
        int stage, frame;
        bool waiting, finished, locked;
        DateTime requested;
        double deadline;
        public CaptureSession(RegrowthGame game, RegrowthUI hud)
        {
            live = game; ui = hud; liveEnabled = game.enabled;
            catalog = (bool)typeof(RegrowthUI).GetField("showCatalog", Flags).GetValue(ui);
            catalogScroll = (Vector2)typeof(RegrowthUI).GetField("catalogScroll", Flags).GetValue(ui);
        }
        public void Start()
        {
            try
            {
                EditorApplication.LockReloadAssemblies(); locked = true;
                Directory.CreateDirectory(Output); Random.InitState(5031);
                fixture = new RegrowthSkillAcquisitionValidation.Fixture(live, 131); fixture.GrowAll();
                var g = fixture.game;
                g.world = live.world; g.gameCamera = live.gameCamera; g.actor.position = live.actor.position;
                g.deepBoundaryY = g.actor.position.y + 10;
                g.selectedSlot = Array.IndexOf(g.abilities, RegrowthAbilities.Saliva);
                if (g.selectedSlot < 0)
                {
                    g.selectedSlot=g.HeldSkillSlots(true)[0];g.abilities[g.selectedSlot]=RegrowthAbilities.Saliva;
                    typeof(RegrowthGame).GetMethod("RebuildSkillKeys",Flags).Invoke(g,new object[]{-1});
                }
                foreach (var renderer in live.actor.GetComponentsInChildren<Renderer>(true)) { renderers[renderer] = renderer.enabled; renderer.enabled = false; }
                foreach (var e in live.enemies) if (e != null) foreach (var renderer in e.GetComponentsInChildren<Renderer>(true)) { renderers[renderer] = renderer.enabled; renderer.enabled = false; }
                live.enabled = false; ui.game = g;
                CreateMenu();
                EditorApplication.update += Update; EditorApplication.playModeStateChanged += PlayChanged;
                Prepare();
            }
            catch (Exception error) { Finish(error); }
        }
        void CreateMenu()
        {
            // Use the current scene's text-free menu layers, rather than the
            // obsolete composite image with baked-in smooth English labels.
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Graphics/button.png");
            menuObject = new GameObject("Localization menu capture"); menuObject.SetActive(false);
            var renderer = menuObject.AddComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.sortingLayerName = "GameObjects"; renderer.sortingOrder = 32760;
            var camera = live.gameCamera;
            menuObject.transform.position = new Vector3(camera.transform.position.x, camera.transform.position.y, 0);
            menuObject.transform.localScale = Vector3.one * (camera.orthographicSize * 2 / sprite.bounds.size.y);
            var backgroundObject = new GameObject("Menu background");
            backgroundObject.transform.SetParent(menuObject.transform, false);
            var background = backgroundObject.AddComponent<SpriteRenderer>();
            background.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Graphics/StartScence.png");
            background.sortingLayerName = renderer.sortingLayerName; background.sortingOrder = renderer.sortingOrder - 1;
            menu = menuObject.AddComponent<MainMenuController>();
        }
        void Prepare()
        {
            var g = fixture.game;
            if (enemy != null) Object.DestroyImmediate(enemy.gameObject); enemy = null;
            Set(g, "Phase", RegrowthPhase.Playing); Set(g, "MenuOpen", false); Set(g, "PauseScreen", false);
            typeof(RegrowthUI).GetField("showCatalog", Flags).SetValue(ui, false);
            g.noticeUntil = 0; g.newSkillAt = -10;
            foreach (int slot in g.HeldSkillSlots(true)) { g.cooldownDuration[slot] = 10; g.readyAt[slot] = Time.time + (slot % 3) * 2; }
            int screen = stage / 2; bool chinese = stage % 2 == 1;
            RegrowthLocalization.SetLanguage(chinese ? RegrowthLanguage.Chinese : RegrowthLanguage.English);
            ui.enabled = screen < 8; menuObject.SetActive(screen >= 8);
            if(screen>=8)foreach(var renderer in Object.FindObjectsOfType<Renderer>())
            {
                if(renderer.gameObject==menuObject||renderer.transform.IsChildOf(menuObject.transform))continue;
                if(!renderers.ContainsKey(renderer))renderers[renderer]=renderer.enabled;
                renderer.enabled=false;
            }
            if (screen == 1 || screen == 2 || screen == 3)
            {
                Set(g, "MenuOpen", true); typeof(RegrowthUI).GetField("showCatalog", Flags).SetValue(ui, screen != 1);
                typeof(RegrowthUI).GetField("catalogScroll", Flags).SetValue(ui, screen==3?new Vector2(0,342):Vector2.zero);
            }
            if (screen == 4) { Set(g, "MenuOpen", true); Set(g, "PauseScreen", true); }
            if (screen == 5 || screen == 6)
            {
                int kind = screen == 5 ? 7 : 6;
                enemy = (RegrowthEnemy)typeof(RegrowthGame).GetMethod("SpawnEnemy", Flags).Invoke(g, new object[] { kind, (Vector2)g.actor.position + new Vector2(4, 0) });
                enemy.enabled = false; enemy.transform.SetParent(fixture.root.transform, true);
                enemy.health = enemy.maxHealth / 2; enemy.state = screen == 5 ? "棱镜凝聚" : "巨浪预警";
                if (enemy.PrismShark != null) enemy.PrismShark.enabled = false;
            }
            if (screen == 7) Set(g, "Phase", RegrowthPhase.Dead);
            if (screen >= 8) typeof(MainMenuController).GetField("showOptions", Flags).SetValue(menu, screen == 9);
            g.actor.localScale = Vector3.one * g.CurrentBodyScale;
            for (int slot = 0; slot < 8; slot++) g.regrewAt[slot] = Time.time - 10;
            if (g.PlayerVisual != null) g.PlayerVisual.RefreshVisual(Time.time + 10);
            Time.timeScale = 0; Physics2D.SyncTransforms();
            waiting = false; frame = Time.frameCount + 3; deadline = EditorApplication.timeSinceStartup + 25;
        }
        void Update()
        {
            try
            {
                if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup > deadline) throw new InvalidOperationException("Localization capture interrupted or timed out.");
                string name = screens[stage / 2] + (stage % 2 == 0 ? "-en.png" : "-zh.png");
                string path = Path.GetFullPath(Output + name);
                if (!waiting) { if (Time.frameCount < frame) return; requested = DateTime.UtcNow; ScreenCapture.CaptureScreenshot(path); waiting = true; return; }
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < requested || new FileInfo(path).Length < 32) return;
                report.AppendLine("Saved " + name);
                if (++stage == screens.Length * 2) Finish(null); else Prepare();
            }
            catch (Exception error) { Finish(error); }
        }
        void PlayChanged(PlayModeStateChange state) { if (state == PlayModeStateChange.ExitingPlayMode) Finish(new InvalidOperationException("Play Mode ended.")); }
        void Finish(Exception error)
        {
            if (finished) return; finished = true;
            EditorApplication.update -= Update; EditorApplication.playModeStateChanged -= PlayChanged;
            if (ui != null) { ui.game = live; ui.enabled = true; typeof(RegrowthUI).GetField("showCatalog", Flags).SetValue(ui, catalog); }
            if(ui!=null)typeof(RegrowthUI).GetField("catalogScroll",Flags).SetValue(ui,catalogScroll);
            if (menuObject != null) Object.DestroyImmediate(menuObject);
            if (enemy != null) Object.DestroyImmediate(enemy.gameObject);
            if (fixture != null) fixture.Dispose();
            foreach (var renderer in renderers) if (renderer.Key != null) renderer.Key.enabled = renderer.Value;
            if (live != null) live.enabled = liveEnabled;
            Random.state = random; Time.timeScale = timeScale; AudioListener.volume = volume; preference.Dispose();
            if (locked) EditorApplication.UnlockReloadAssemblies();
            report.AppendLine(error == null ? "PASS: both languages captured; live game and preferences restored." : "FAIL: " + error);
            File.WriteAllText(Output + "capture.txt", report.ToString()); capture = null;
            if (error != null) Debug.LogException(error); else Debug.Log("Bilingual screenshots saved to " + Output);
        }
    }
    static void Set(RegrowthGame game, string property, object value) { typeof(RegrowthGame).GetField("<" + property + ">k__BackingField", Flags).SetValue(game, value); }
}
#endif
