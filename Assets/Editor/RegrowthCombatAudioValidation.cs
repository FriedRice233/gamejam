#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Exercise actual combat acceptance and feeding clocks with isolated actors.
// Playback probes use installed recordings and source settings. Synchronous
// fixtures never duck live music; async sampling exercises the actual music
// duck path and restores its preexisting state and all listener controls.
public static class RegrowthCombatAudioValidation
{
    public const string Output = "ArtDirection/combat-audio-v02/";
    internal const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static bool IsSampling { get; internal set; }
    internal static void Set(object target, string name, object value)
    {
        var property = target.GetType().GetProperty(name, Flags);
        if (property != null) property.SetValue(target, value, null);
        else target.GetType().GetField(name, Flags).SetValue(target, value);
    }
    internal static RegrowthGame Live()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Combat audio checks require unpaused Play Mode.");
        var live = Object.FindObjectOfType<RegrowthGame>();
        if (live == null || live.playerAudio == null) throw new InvalidOperationException("The live player needs its installed audio controller.");
        return live;
    }

    [MenuItem("Tools/Codex/Audio/Verify Combat and Skill Audio")]
    public static void Verify()
    {
        var live = Live();
        var progress = new Progress(live);
        var random = Random.state;
        float scale = Time.timeScale, listenerVolume = AudioListener.volume;
        bool listenerPause = AudioListener.pause;
        var report = new StringBuilder("Combat and skill audio / " + DateTime.UtcNow.ToString("o") + "\n");
        int checks = 0, failures = 0;
        Action<bool, string> check = (pass, text) => { checks++; if (!pass) failures++; report.AppendLine((pass ? "PASS " : "FAIL ") + text); };
        try
        {
            var audio = live.playerAudio;
            check(audio.enabled && audio.transform == live.actor, "Live audio controller belongs to the player");
            check(audio.swingSource != null && audio.hitSource != null && audio.skillSource != null && audio.dashSource != null && audio.castSource != null &&
                  new[] { audio.swingSource, audio.hitSource, audio.skillSource, audio.dashSource, audio.castSource }.Distinct().Count() == 5,
                  "Swing, eating, shared cast bus and retained skill/jet controls have distinct sources");
            check(audio.meleeSwingClip != null && audio.hitSource.clip != null && audio.meleeSwingClip != audio.hitSource.clip,
                  "SPACE uses its own swing recording rather than the retained eating recording");
            check(AssetHash(audio.meleeSwingClip) == "570b6d9fdd84f225c1512a7a86c5456e31cccafc1572c02b1145b26b9072941c",
                  "Approved basic swing recording is byte-for-byte unchanged");
            check(AssetHash(audio.hitSource.clip) == "eec3025470e03cdabfeff4bf4b2eb88884c2f5e615255a29440ce6f32cccc591",
                  "Original eating recording is byte-for-byte unchanged");
            check(audio.abilityClips != null && audio.abilityClips.Length == RegrowthAbilities.Count,
                  "Skill clip table covers all ten stable library IDs");
            var mixGroup = audio.mixGroup;
            check(mixGroup != null && mixGroup.audioMixer != null && mixGroup.audioMixer.name == "RegrowthSkillMix" &&
                  AssetDatabase.GetAssetPath(mixGroup.audioMixer) == "Assets/Resources/RegrowthSkillMix.mixer",
                  "Live combat audio uses the installed native RegrowthSkillMix mixer");
            foreach (var source in new[] { audio.swingSource, audio.hitSource, audio.skillSource, audio.dashSource, audio.castSource })
                check(source != null && mixGroup != null && source.outputAudioMixerGroup == mixGroup,
                      "Combat source routes through the shared protected native group: " + (source != null ? source.name : "missing"));
            check(audio.soundscape != null, "Live audio retains its reef music and ambience controller");
            if (audio.soundscape != null)
                foreach (var source in new[] { audio.soundscape.ambience, audio.soundscape.shallowMusic, audio.soundscape.deepMusic })
                    check(source != null && mixGroup != null && source.outputAudioMixerGroup == mixGroup,
                          "Music or ambience routes through the same protected native group: " + (source != null ? source.name : "missing"));
            foreach (var source in new[] { audio.castSource })
            {
                var sourceLimiter = source == null ? null : source.GetComponent<RegrowthSourceAudioLimiter>();
                check(sourceLimiter != null && sourceLimiter.isActiveAndEnabled,
                      "Shared cast bus has its enabled DSP peak limiter: " + (source != null ? source.name : "missing"));
            }
            var fingerprints = new HashSet<string>();
            foreach (int id in RegrowthAbilities.ActiveCandidates)
            {
                var clip = audio.ClipForAbility(id);
                CheckClip(clip, "Active " + id + " / " + RegrowthAbilities.Names[id], check, fingerprints, report, true, true);
                check(clip != audio.meleeSwingClip && clip != audio.hitSource.clip,
                      "Active skill does not reuse basic swing or eating: " + RegrowthAbilities.Names[id]);
            }
            check(fingerprints.Count == RegrowthAbilities.ActiveCandidates.Length, "All six active skills contain distinct PCM waveforms");
            CheckClip(audio.meleeSwingClip, "Basic tentacle swing", check, null, report);
            CheckClip(audio.hitSource.clip, "Retained eating recording", check, null, report, false);
            foreach (int id in RegrowthAbilities.PassiveCandidates)
                check(audio.ClipForAbility(id) == null, "Passive has no cast recording: " + RegrowthAbilities.Names[id]);
            foreach (var source in new[] { audio.swingSource, audio.skillSource, audio.dashSource, audio.hitSource, audio.castSource })
                check(source != null && source.enabled && !source.loop && !source.playOnAwake && source.spatialBlend == 0 &&
                      source.dopplerLevel == 0 && !source.ignoreListenerPause && !source.ignoreListenerVolume,
                      "Independent 2D one-shot respects player audio controls: " + (source != null ? source.name : "missing"));

            if (listenerPause) report.AppendLine("SKIP Combat sound-count probes retain the player's existing listener pause.");
            else
            {
            Time.timeScale = 1;
            using (var f = new Fixture(live, true))
            {
                var g = f.game; var a = f.audio;
                g.Bite();
                check(a.SwingPlayCount == 1 && a.EatPlayCount == 0 && g.MeleeAttack.IsStriking,
                      "An accepted empty SPACE strike immediately requests one swing");
                g.Bite(); f.Tick(.07f);
                check(a.SwingPlayCount == 1 && a.EatPlayCount == 0, "Held SPACE cannot replay audio during anticipation");
                f.Tick(.07f);
                check(!g.MeleeAttack.Connected && a.SwingPlayCount == 1 && a.EatPlayCount == 0,
                      "A missed SPACE strike retains its swing and never plays eating");
                f.Tick(.3f); f.Ready(); g.Bite();
                check(a.SwingPlayCount == 2 && a.EatPlayCount == 0, "The next ready empty strike gets a new swing");
            }
            using (var f = new Fixture(live, true))
            {
                var g = f.game; var prey = f.Prey(new Vector2(1.5f, 0), 100, 10);
                g.Bite(); f.Tick(.13f);
                check(prey.health == 100 - g.tuning.biteDamage && f.audio.SwingPlayCount == 1 && f.audio.EatPlayCount == 0 && f.Meals.Length == 0,
                      "A real nonlethal melee contact deals damage without an eating sound");
                f.Tick(.1f); g.Bite();
                check(f.audio.SwingPlayCount == 1 && f.audio.EatPlayCount == 0, "Neither contact nor repeated input duplicates the swing");
            }
            foreach (bool instantSwallow in new[] { true, false })
            using (var f = new Fixture(live, true))
            {
                var g = f.game; var prey = f.Prey(Vector2.right * 1.5f, instantSwallow ? 100 : 1, instantSwallow ? 3 : 4);
                g.Bite(); f.Tick(.13f);
                check(prey.IsDefeated && f.Meals.Length == 1 && f.audio.SwingPlayCount == 1 && f.audio.EatPlayCount == 0,
                      "Confirmed " + (instantSwallow ? "swallowed" : "lethal-hit") + " fish waits for actual feeding before food audio");
                var meal = f.Meals.Single(); meal.Advance(.32f);
                check(f.audio.EatPlayCount == 0, "Feeding anticipation remains food-silent; instant=" + instantSwallow);
                meal.Advance(.02f);
                check(f.audio.EatPlayCount == 1 && f.audio.HitPlayCount == 1,
                      "Eating plays once when the confirmed fish reaches the mouth; instant=" + instantSwallow);
                meal.Advance(.4f); meal.Advance(1);
                check(f.audio.EatPlayCount == 1, "The swallow finish never repeats its food audio; instant=" + instantSwallow);
            }
            using (var f = new Fixture(live, true))
            {
                var prey = f.Prey(Vector2.right * 1.5f, 1, 4); f.game.Bite(); f.Tick(.13f);
                f.Meals.Single().Advance(1);
                check(prey.IsDefeated && f.audio.EatPlayCount == 1, "A large feeding step crossing both sound cue and finish still plays once");
            }
            using (var f = new Fixture(live, true))
            {
                var fish = f.Prey(Vector2.right, 100, 3); fish.Defeat(true); fish.Defeat(true);
                check(f.audio.EatPlayCount == 1, "A confirmed normal swallow outside a melee resolution retains exactly one fallback food sound");
                f.game.Nutrition(0, 0); f.game.Nutrition(1, 5);
                check(f.audio.EatPlayCount == 1, "Generic nutrition and reward collection do not request eating audio");
            }
            using (var f = new Fixture(live, true))
            {
                f.Equip(0);
                var fish = new[] { f.Prey(new Vector2(1.3f, -.2f), 1, 4), f.Prey(new Vector2(1.6f, .2f), 1, 4), f.Prey(new Vector2(2.1f, 0), 1, 4) };
                bool cast = f.game.UseSkill(0);
                check(cast && fish.All(e => e.IsDefeated) && f.audio.AbilityPlayCount(0) == 1 && f.audio.EatPlayCount == 0 && f.audio.SwingPlayCount == 0,
                      "A sweep killing three fish plays its unique cast once, with no feeding or basic swing sound");
            }
            using (var f = new Fixture(live, true))
            {
                var boss = f.Prey(Vector2.right * 1.5f, 1, 9); boss.kind = 6;
                f.game.Bite(); f.Tick(.13f);
                foreach (var meal in f.Meals) meal.Advance(.5f);
                check(f.game.Phase == RegrowthPhase.Won && f.audio.EatPlayCount == 0,
                      "Defeating the whale keeps victory behavior and never plays fish eating");
                Time.timeScale = 1;
            }

            foreach (int id in RegrowthAbilities.ActiveCandidates)
            using (var f = new Fixture(live, true))
            {
                var g = f.game; var a = f.audio; f.Equip(id);
                bool accepted = g.UseSkill(0);
                check(accepted && a.AbilityPlayCount(id) == 1 && a.EatPlayCount == 0 && a.SwingPlayCount == 0,
                      "A ready cast with no targets plays its own recording exactly once: " + RegrowthAbilities.Names[id]);
                check(!g.UseSkill(0) && a.AbilityPlayCount(id) == 1, "Cooldown refusal remains silent: " + RegrowthAbilities.Names[id]);
                check(RegrowthAbilities.ActiveCandidates.Where(other => other != id).All(other => a.AbilityPlayCount(other) == 0),
                      "No other skill sound leaks into the cast: " + RegrowthAbilities.Names[id]);
                check(a.DashPlayCount == (id == 1 ? 1 : 0), "Jet legacy counter belongs only to the accepted jet cast: " + RegrowthAbilities.Names[id]);
                g.readyAt[0] = 0; g.intact[0] = false;
                check(!g.UseSkill(0) && a.AbilityPlayCount(id) == 1, "A severed limb is audio-silent: " + RegrowthAbilities.Names[id]);
                g.intact[0] = true; g.unlocked[0] = false;
                check(!g.UseSkill(0) && a.AbilityPlayCount(id) == 1, "A locked limb is audio-silent: " + RegrowthAbilities.Names[id]);
                g.unlocked[0] = true; Set(g, "MenuOpen", true);
                check(!g.UseSkill(0) && a.AbilityPlayCount(id) == 1, "Open skill menu blocks sound: " + RegrowthAbilities.Names[id]);
                Set(g, "MenuOpen", false); Set(g, "PendingUpgrades", 1);
                check(!g.UseSkill(0) && a.AbilityPlayCount(id) == 1, "Pending upgrade blocks sound: " + RegrowthAbilities.Names[id]);
                Set(g, "PendingUpgrades", 0); Set(g, "Phase", RegrowthPhase.Dead);
                check(!g.UseSkill(0) && a.AbilityPlayCount(id) == 1, "Death blocks sound: " + RegrowthAbilities.Names[id]);
                Set(g, "Phase", RegrowthPhase.Playing);
                check(!g.UseSkill(-1) && !g.UseSkill(8) && a.AbilityPlayCount(id) == 1, "Invalid slots block sound: " + RegrowthAbilities.Names[id]);
                check(g.UseSkill(0) && a.AbilityPlayCount(id) == 2, "A ready repeat cast gets its next sound: " + RegrowthAbilities.Names[id]);
            }
            using (var f = new Fixture(live, true))
            {
                foreach (int id in RegrowthAbilities.PassiveCandidates)
                {
                    f.Equip(id);
                    check(!f.game.UseSkill(0) && RegrowthAbilities.ActiveCandidates.All(active => f.audio.AbilityPlayCount(active) == 0) &&
                          f.audio.EatPlayCount == 0 && f.audio.SwingPlayCount == 0,
                          "Passive skill presses cannot request cast audio: " + RegrowthAbilities.Names[id]);
                }
                Set(f.game, "MenuOpen", true); f.game.Bite();
                Set(f.game, "MenuOpen", false); Set(f.game, "Phase", RegrowthPhase.Dead); f.game.Bite();
                check(f.audio.SwingPlayCount == 0, "Menu and death also block SPACE swing audio");
            }
            }
        }
        catch (Exception error) { failures++; report.AppendLine("FAIL " + error); }
        finally
        {
            Random.state = random; Time.timeScale = scale;
            check(progress.Matches(live), "Validation preserves live position, health, rewards, loadout and audio counters");
            check(AudioListener.volume == listenerVolume && AudioListener.pause == listenerPause, "Validation preserves user listener volume and pause");
            check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o != null && o.name == Fixture.Name), "All isolated combat audio fixtures are cleaned up");
            report.AppendLine(checks + " checks; " + failures + " failures");
            report.AppendLine(failures == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            Directory.CreateDirectory(Output); File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures > 0) throw new InvalidOperationException("Combat audio validation failed; see " + Output + "validation.txt");
    }

    static string AssetHash(AudioClip clip)
    {
        if (clip == null) return "";
        string path = AssetDatabase.GetAssetPath(clip);
        if (!File.Exists(path)) return "";
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
    }

    static void CheckClip(AudioClip clip, string label, Action<bool, string> check, HashSet<string> signatures, StringBuilder report,
                          bool requireAuthoredHeadroom = true, bool requireSkillQuality = false)
    {
        check(clip != null && clip.samples > 0 && clip.length > .05f && clip.length < 3 && clip.frequency >= 44100,
              "Short, useful-rate recording exists: " + label);
        if (clip == null) return;
        string path = AssetDatabase.GetAssetPath(clip);
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        check(importer != null && importer.defaultSampleSettings.loadType == AudioClipLoadType.DecompressOnLoad &&
              importer.defaultSampleSettings.compressionFormat == AudioCompressionFormat.PCM && importer.preloadAudioData && !importer.loadInBackground,
              "Immediately available preloaded PCM import: " + label);
        clip.LoadAudioData();
        var data = new float[clip.samples * clip.channels];
        bool readable = clip.GetData(data, 0);
        double energy = 0; float peak = 0; ulong hash = 1469598103934665603UL;
        foreach (float sample in data)
        {
            energy += (double)sample * sample; peak = Mathf.Max(peak, Mathf.Abs(sample));
            unchecked { hash ^= (uint)Mathf.RoundToInt(sample * 32767); hash *= 1099511628211UL; }
        }
        double rms = Math.Sqrt(energy / Math.Max(1, data.Length));
        check(readable && peak > .02f && rms > .003 && peak < (requireAuthoredHeadroom ? .995f : 1.001f),
              "PCM contains a valid useful signal" + (requireAuthoredHeadroom ? " with authored headroom" : "") + ": " + label);
        if (requireSkillQuality)
        {
            check(clip.frequency == 48000 && clip.channels == 2, "Reauthored skill has full-rate stereo PCM: " + label);
            check(readable && peak >= .75f && rms >= .18 && rms <= .34 && peak < .995f,
                  "Skill master has useful loudness with unclipped headroom: " + label);
        }
        if (signatures != null) signatures.Add(data.Length + ":" + hash.ToString("X16"));
        report.AppendLine("  " + path + "; seconds=" + clip.length.ToString("F3") + "; peak=" + peak.ToString("F5") + "; RMS=" + rms.ToString("F5"));
    }

    [MenuItem("Tools/Codex/Audio/Sample Installed Combat Audio")]
    public static void Sample()
    {
        Live();
        if (IsSampling) throw new InvalidOperationException("Combat audio playback sampling is already running.");
        var host = new GameObject("Combat audio playback sampler") { hideFlags = HideFlags.HideAndDontSave };
        IsSampling = true;
        try { host.AddComponent<RegrowthCombatAudioSampleRunner>().Begin(); }
        catch { IsSampling = false; Object.DestroyImmediate(host); throw; }
    }

    internal sealed class Progress
    {
        readonly Vector3 position;
        readonly int health, xp, score, unlockedCount, swings, meals, jets;
        readonly RegrowthPhase phase;
        readonly bool menu, pause;
        readonly int[] abilities, pool, keys, plays;
        readonly bool[] unlocked, intact;
        readonly float[] ready, grew;
        readonly ReefSoundscape soundscape;
        readonly float duckUntil;
        public Progress(RegrowthGame g)
        {
            position = g.actor.position; health = g.Health; xp = g.Experience; score = g.Score; unlockedCount = g.UnlockedCount;
            phase = g.Phase; menu = g.MenuOpen; pause = g.PauseScreen;
            abilities = (int[])g.abilities.Clone(); pool = (int[])g.runAbilityPool.Clone(); keys = (int[])g.abilityKeys.Clone();
            unlocked = (bool[])g.unlocked.Clone(); intact = (bool[])g.intact.Clone(); ready = (float[])g.readyAt.Clone(); grew = (float[])g.regrewAt.Clone();
            swings = g.playerAudio.SwingPlayCount; meals = g.playerAudio.EatPlayCount; jets = g.playerAudio.DashPlayCount;
            plays = Enumerable.Range(0, RegrowthAbilities.Count).Select(g.playerAudio.AbilityPlayCount).ToArray();
            soundscape = g.playerAudio.soundscape;
            duckUntil = soundscape != null ? (float)typeof(ReefSoundscape).GetField("duckUntil", Flags).GetValue(soundscape) : 0;
        }
        public bool Matches(RegrowthGame g)
        {
            return g != null && g.actor.position == position && g.Health == health && g.Experience == xp && g.Score == score && g.UnlockedCount == unlockedCount &&
                   g.Phase == phase && g.MenuOpen == menu && g.PauseScreen == pause && g.abilities.SequenceEqual(abilities) && g.runAbilityPool.SequenceEqual(pool) &&
                   g.abilityKeys.SequenceEqual(keys) && g.unlocked.SequenceEqual(unlocked) && g.intact.SequenceEqual(intact) && g.readyAt.SequenceEqual(ready) &&
                   g.regrewAt.SequenceEqual(grew) && g.playerAudio.SwingPlayCount == swings && g.playerAudio.EatPlayCount == meals && g.playerAudio.DashPlayCount == jets &&
                   Enumerable.Range(0, RegrowthAbilities.Count).Select(g.playerAudio.AbilityPlayCount).SequenceEqual(plays) &&
                   g.playerAudio.soundscape == soundscape && (soundscape == null || (float)typeof(ReefSoundscape).GetField("duckUntil", Flags).GetValue(soundscape) == duckUntil);
        }
        public string Differences(RegrowthGame g)
        {
            if (g == null) return "MISMATCH live game no longer exists";
            var differences = new StringBuilder();
            Action<string, object, object> scalar = (name, expected, actual) =>
            {
                if (!Equals(expected, actual)) differences.AppendLine("MISMATCH " + name + "; expected=" + expected + "; actual=" + actual);
            };
            scalar("position", position, g.actor.position); scalar("Health", health, g.Health);
            scalar("Experience", xp, g.Experience); scalar("Score", score, g.Score);
            scalar("UnlockedCount", unlockedCount, g.UnlockedCount); scalar("Phase", phase, g.Phase);
            scalar("MenuOpen", menu, g.MenuOpen); scalar("PauseScreen", pause, g.PauseScreen);
            ArrayDifference(differences, "abilities", abilities, g.abilities); ArrayDifference(differences, "runAbilityPool", pool, g.runAbilityPool);
            ArrayDifference(differences, "abilityKeys", keys, g.abilityKeys); ArrayDifference(differences, "unlocked", unlocked, g.unlocked);
            ArrayDifference(differences, "intact", intact, g.intact); ArrayDifference(differences, "readyAt", ready, g.readyAt);
            ArrayDifference(differences, "regrewAt", grew, g.regrewAt);
            scalar("SwingPlayCount", swings, g.playerAudio.SwingPlayCount); scalar("EatPlayCount", meals, g.playerAudio.EatPlayCount);
            scalar("DashPlayCount", jets, g.playerAudio.DashPlayCount);
            ArrayDifference(differences, "AbilityPlayCounts", plays, Enumerable.Range(0, RegrowthAbilities.Count).Select(g.playerAudio.AbilityPlayCount));
            scalar("soundscape reference", soundscape, g.playerAudio.soundscape);
            if (soundscape != null) scalar("duckUntil", duckUntil, (float)typeof(ReefSoundscape).GetField("duckUntil", Flags).GetValue(soundscape));
            return differences.Length == 0 ? "No recorded progress fields changed." : differences.ToString();
        }
        static void ArrayDifference<T>(StringBuilder differences, string label, IEnumerable<T> expected, IEnumerable<T> actual)
        {
            if (actual != null && actual.SequenceEqual(expected)) return;
            differences.AppendLine("MISMATCH " + label + "; expected=[" + string.Join(",", expected.Select(value => value.ToString()).ToArray()) +
                                   "]; actual=[" + (actual == null ? "null" : string.Join(",", actual.Select(value => value.ToString()).ToArray())) + "]");
        }
    }

    internal sealed class Fixture : IDisposable
    {
        internal const string Name = "Isolated combat audio fixture";
        public readonly GameObject root;
        public readonly RegrowthGame game;
        public readonly RegrowthPlayerAudio audio;
        readonly RegrowthTuning tuning;
        public RegrowthMealEffect[] Meals { get { return root.GetComponentsInChildren<RegrowthMealEffect>(true); } }
        public Fixture(RegrowthGame live, bool muted)
        {
            root = new GameObject(Name) { hideFlags = HideFlags.HideAndDontSave };
            var logic = new GameObject("Inactive combat audio logic"); logic.transform.SetParent(root.transform); logic.SetActive(false);
            game = logic.AddComponent<RegrowthGame>(); game.enabled = false;
            tuning = Object.Instantiate(live.tuning); tuning.shallowPopulation = tuning.deepPopulation = 0;
            game.tuning = tuning; game.playerArt = live.playerArt; game.bodySprite = live.bodySprite;
            game.fishSprites = live.fishSprites; game.enemyArt = live.enemyArt; game.swimFrames = live.swimFrames;
            game.world = new Rect(39000, 39000, 200, 200); game.deepBoundaryY = 39000; game.terrainLayers = 0;
            var actor = new GameObject("Combat audio probe octopus"); actor.transform.SetParent(root.transform); actor.transform.position = new Vector3(39100, 39100);
            actor.AddComponent<SpriteRenderer>(); game.actor = actor.transform;
            var camera = new GameObject("Inactive combat audio camera"); camera.transform.SetParent(root.transform);
            game.gameCamera = camera.AddComponent<Camera>(); game.gameCamera.enabled = false; game.gameCamera.orthographic = true;
            typeof(RegrowthGame).GetMethod("Awake", Flags).Invoke(game, null);
            foreach (var enemy in game.enemies.ToArray()) Object.DestroyImmediate(enemy.gameObject);
            game.enemies.Clear();
            audio = actor.AddComponent<RegrowthPlayerAudio>();
            audio.meleeSwingClip = live.playerAudio.meleeSwingClip; audio.abilityClips = (AudioClip[])live.playerAudio.abilityClips.Clone();
            audio.activeSkillGain = live.playerAudio.activeSkillGain;
            audio.mixGroup = live.playerAudio.mixGroup;
            audio.swingSource = CopySource(live.playerAudio.swingSource, "Probe swing", muted);
            audio.hitSource = CopySource(live.playerAudio.hitSource, "Probe eating", muted);
            audio.dashSource = CopySource(live.playerAudio.dashSource, "Probe jet", muted);
            audio.skillSource = CopySource(live.playerAudio.skillSource, "Probe skill", muted);
            audio.castSource = CopySource(live.playerAudio.castSource, "Probe shared skill bus", muted);
            audio.soundscape = null; game.playerAudio = audio;
            audio.EnsureReady();
            if (game.PlayerVisual != null) game.PlayerVisual.enabled = false;
            if (game.SkillVisual != null) game.SkillVisual.enabled = false;
        }
        AudioSource CopySource(AudioSource installed, string name, bool muted)
        {
            if (installed == null) throw new InvalidOperationException("Missing installed source for " + name);
            var node = new GameObject(name); node.transform.SetParent(root.transform);
            var source = node.AddComponent<AudioSource>();
            source.clip = installed.clip; source.outputAudioMixerGroup = installed.outputAudioMixerGroup;
            source.volume = muted ? 0 : installed.volume; source.pitch = installed.pitch; source.mute = muted ? false : installed.mute;
            source.loop = false; source.playOnAwake = false; source.spatialBlend = installed.spatialBlend; source.dopplerLevel = installed.dopplerLevel;
            source.ignoreListenerPause = installed.ignoreListenerPause; source.ignoreListenerVolume = installed.ignoreListenerVolume;
            source.priority = installed.priority;
            return source;
        }
        public void Equip(int id)
        {
            game.abilities[0] = id; game.abilities[1] = 2; game.abilities[2] = 3; game.abilities[3] = 5;
            for (int i = 0; i < 8; i++) { game.unlocked[i] = game.intact[i] = i < 4; game.readyAt[i] = 0; }
            for (int i = 0; i < game.abilityKeys.Length; i++) game.abilityKeys[i] = -1;
            if (RegrowthGame.ActiveAbility(id)) game.abilityKeys[id] = 0;
        }
        public void EquipFour(int[] ids)
        {
            if (ids == null || ids.Length != 4 || ids.Distinct().Count() != 4 || !ids.All(RegrowthAbilities.IsActive))
                throw new ArgumentException("The overlap probe requires four different legal active skills.");
            for (int slot = 0; slot < 8; slot++)
            {
                game.abilities[slot] = slot < 4 ? ids[slot] : -1;
                game.unlocked[slot] = game.intact[slot] = slot < 4;
                game.readyAt[slot] = 0;
            }
            for (int id = 0; id < game.abilityKeys.Length; id++) game.abilityKeys[id] = -1;
            for (int slot = 0; slot < 4; slot++) game.abilityKeys[ids[slot]] = slot;
            Set(game, "Phase", RegrowthPhase.Playing);
            Set(game, "MenuOpen", false);
            Set(game, "PendingUpgrades", 0);
            Tick(1); Ready();
        }
        public RegrowthEnemy Prey(Vector2 offset, int hp, int size)
        {
            var enemy = game.SpawnEnemy(0, (Vector2)game.actor.position + offset);
            enemy.transform.SetParent(root.transform, true); enemy.enabled = false; enemy.health = enemy.maxHealth = hp; enemy.sizeTier = size;
            if (enemy.EnemyVisual != null) enemy.EnemyVisual.enabled = false;
            Physics2D.SyncTransforms(); return enemy;
        }
        public void Ready() { Set(game, "nextBite", 0f); }
        public void Tick(float dt) { if (game.MeleeAttack != null) game.MeleeAttack.Advance(dt); }
        public void Dispose()
        {
            foreach (var nutrient in Resources.FindObjectsOfTypeAll<RegrowthNutrient>())
                if (nutrient != null && ReferenceEquals(typeof(RegrowthNutrient).GetField("game", Flags).GetValue(nutrient), game))
                    Object.DestroyImmediate(nutrient.gameObject);
            foreach (var remnant in Resources.FindObjectsOfTypeAll<RegrowthRemnant>())
                if (remnant != null && ReferenceEquals(typeof(RegrowthRemnant).GetField("game", Flags).GetValue(remnant), game))
                    Object.DestroyImmediate(remnant.gameObject);
            if (root != null) Object.DestroyImmediate(root);
            if (tuning != null) Object.DestroyImmediate(tuning);
        }
    }
}

public sealed class RegrowthCombatAudioSampleRunner : MonoBehaviour
{
    readonly StringBuilder report = new StringBuilder();
    readonly float[] buffer = new float[2048], mix = new float[2048], rightMix = new float[2048], rightSource = new float[2048];
    RegrowthCombatAudioValidation.Fixture fixture;
    RegrowthCombatAudioValidation.Progress progress;
    RegrowthGame live;
    ReefSoundscape productionSoundscape;
    readonly FieldInfo duckField = typeof(ReefSoundscape).GetField("duckUntil", RegrowthCombatAudioValidation.Flags);
    readonly MethodInfo applyGains = typeof(ReefSoundscape).GetMethod("ApplyGains", RegrowthCombatAudioValidation.Flags);
    UnityEngine.Random.State random;
    float scale, volume, originalDuckUntil;
    bool pause, completed, liveEnabled, duckStateCaptured, autoRefreshSuppressed, assemblyReloadLocked;
    int checks, failures, skips;
    double deadline;

    public void Begin()
    {
        live = RegrowthCombatAudioValidation.Live(); progress = new RegrowthCombatAudioValidation.Progress(live);
        random = Random.state; scale = Time.timeScale; volume = AudioListener.volume; pause = AudioListener.pause;
        productionSoundscape = live.playerAudio.soundscape;
        if (productionSoundscape != null)
        {
            originalDuckUntil = (float)duckField.GetValue(productionSoundscape);
            duckStateCaptured = true;
        }
        liveEnabled = live.enabled;
        AssetDatabase.DisallowAutoRefresh();
        autoRefreshSuppressed = true;
        EditorApplication.LockReloadAssemblies();
        assemblyReloadLocked = true;
        live.enabled = false;
        report.AppendLine("Installed combat audio playback / " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Real accepted cast entry points; isolated combat sources; actual live production music ducking; preexisting duck state and user controls restored.");
        Directory.CreateDirectory(RegrowthCombatAudioValidation.Output);
        File.WriteAllText(RegrowthCombatAudioValidation.Output + "playback-validation.txt", report + "RUNNING\n");
        deadline = EditorApplication.timeSinceStartup + 90;
        AssemblyReloadEvents.beforeAssemblyReload += OnReload;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        EditorApplication.update += Watchdog;
        fixture = new RegrowthCombatAudioValidation.Fixture(live, false);
        fixture.audio.soundscape = productionSoundscape;
        Check(productionSoundscape != null && ReferenceEquals(fixture.audio.soundscape, live.playerAudio.soundscape),
              "Async playback uses the actual live production music duck path");
        Time.timeScale = 0;
        StartCoroutine(Guard());
    }
    IEnumerator Guard()
    {
        var tests = Tests();
        try
        {
            while (true)
            {
                bool more; object next = null;
                try { more = tests.MoveNext(); if (more) next = tests.Current; }
                catch (Exception error) { failures++; report.AppendLine("FAIL " + error); break; }
                if (!more) break;
                yield return next;
            }
        }
        finally { (tests as IDisposable)?.Dispose(); Complete(); }
    }
    IEnumerator Tests()
    {
        var g = fixture.game; var a = fixture.audio;
        foreach (int id in RegrowthAbilities.ActiveCandidates)
        {
            fixture.Equip(id);
            var control = id == 1 ? a.dashSource : a.skillSource;
            var source = a.castSource;
            bool soundEnabled = !AudioListener.pause && !control.mute && control.isActiveAndEnabled && !source.mute && source.isActiveAndEnabled;
            bool accepted = g.UseSkill(0);
            Check(accepted && a.AbilityPlayCount(id) == (soundEnabled ? 1 : 0), "Actual accepted skill respects current playback controls: " + RegrowthAbilities.Names[id]);
            if (accepted && soundEnabled) CheckProductionDuck(a.ClipForAbility(id), RegrowthAbilities.Names[id]);
            var sampler = Measure(source, a.ClipForAbility(id), RegrowthAbilities.Names[id], true, control);
            while (sampler.MoveNext()) yield return sampler.Current;
        }
        fixture.Ready(); g.Bite();
        Check(a.SwingPlayCount == (!AudioListener.pause && !a.swingSource.mute ? 1 : 0) && a.EatPlayCount == 0, "Actual empty SPACE respects playback controls with no eating");
        var swing = Measure(a.swingSource, a.meleeSwingClip, "SPACE / tentacle swing");
        while (swing.MoveNext()) yield return swing.Current;
        var prey = fixture.Prey(Vector2.right, 100, 3); prey.Defeat(true);
        Check(a.EatPlayCount == (!AudioListener.pause && !a.hitSource.mute ? 1 : 0), "Actual confirmed swallowed fish respects eating playback controls");
        var food = Measure(a.hitSource, a.hitSource.clip, "Confirmed fish eating");
        while (food.MoveNext()) yield return food.Current;
        foreach (var ids in LegalQuartets())
        {
            var overlap = MeasureLegalOverlap(ids);
            while (overlap.MoveNext()) yield return overlap.Current;
        }
    }
    static IEnumerable<int[]> LegalQuartets()
    {
        var ids = RegrowthAbilities.ActiveCandidates;
        for (int first = 0; first < ids.Length - 3; first++)
            for (int second = first + 1; second < ids.Length - 2; second++)
                for (int third = second + 1; third < ids.Length - 1; third++)
                    for (int fourth = third + 1; fourth < ids.Length; fourth++)
                        yield return new[] { ids[first], ids[second], ids[third], ids[fourth] };
    }
    IEnumerator MeasureLegalOverlap(int[] ids)
    {
        // Every legal four-skill loadout uses actual H/J/K/L cast entry points.
        // Jet and normal skill controls feed the same protected cast bus.
        var g = fixture.game; var a = fixture.audio;
        fixture.EquipFour(ids);
        var sources = new[] { a.castSource };
        var controls = ids.Select(id => id == 1 ? a.dashSource : a.skillSource).Distinct().ToArray();
        var mixGroup = live.playerAudio.mixGroup;
        Check(mixGroup != null && mixGroup.audioMixer != null && mixGroup.audioMixer.name == "RegrowthSkillMix" &&
              sources.All(source => source.outputAudioMixerGroup == mixGroup) && a.swingSource.outputAudioMixerGroup == mixGroup,
              "Actual overlap sources use the installed protected native mixer group");
        if (mixGroup == null || mixGroup.audioMixer == null) yield break;
        var sourceLimiters = sources.Select(source => source.GetComponent<RegrowthSourceAudioLimiter>()).ToArray();
        Check(sourceLimiters.All(value => value != null && value.isActiveAndEnabled),
              "Every actual overlap skill source has an enabled DSP limiter");
        if (sourceLimiters.Any(value => value == null || !value.isActiveAndEnabled)) yield break;
        long[] processedBefore = sourceLimiters.Select(value => value.ProcessedBlocks).ToArray();
        float[] inputBefore = sourceLimiters.Select(value => value.PeakInput).ToArray();
        int[] playsBefore = ids.Select(a.AbilityPlayCount).ToArray();
        int swingsBefore = a.SwingPlayCount, foodBefore = a.EatPlayCount;
        bool[] skillEnabled = ids.Select(id =>
        {
            var control = id == 1 ? a.dashSource : a.skillSource;
            return !AudioListener.pause && !control.mute && control.isActiveAndEnabled && !a.castSource.mute && a.castSource.isActiveAndEnabled;
        }).ToArray();
        bool swingEnabled = !AudioListener.pause && !a.swingSource.mute;
        Check(ids.Select((id, key) => g.SlotForKey(key) == key && g.abilities[key] == id).All(value => value),
              "Overlap loadout has four unique owned active skills on H/J/K/L");
        for (int slot = 0; slot < ids.Length; slot++)
        {
            bool accepted = g.UseSkill(slot);
            Check(accepted && a.AbilityPlayCount(ids[slot]) == playsBefore[slot] + (skillEnabled[slot] ? 1 : 0),
                  "Actual rapid overlap cast plays exactly once: " + RegrowthAbilities.Names[ids[slot]]);
            if (accepted && skillEnabled[slot]) CheckProductionDuck(a.ClipForAbility(ids[slot]), RegrowthAbilities.Names[ids[slot]]);
        }
        g.Bite();
        Check(a.SwingPlayCount == swingsBefore + (swingEnabled ? 1 : 0) && a.EatPlayCount == foodBefore,
              "Four-skill overlap accepts SPACE with no extra eating sound");

        bool suppressed = AudioListener.pause || AudioListener.volume <= .000001f || sources.Any(source => source.mute || source.volume <= .000001f) ||
                          controls.Any(control => control.mute || !control.isActiveAndEnabled || control.volume <= .000001f) ||
                          a.swingSource.mute || a.swingSource.volume <= .000001f;
        int blocks = 0, sourceActiveBlocks = 0, duckBlocks = 0;
        bool duckGainsValid = true;
        float sourcePeak = 0, listenerPeak = 0;
        double sourceEnergy = 0;
        int dspFrames, dspCount;
        AudioSettings.GetDSPBufferSize(out dspFrames, out dspCount);
        double bufferGrace = Math.Max(.15, dspFrames * (double)dspCount / Math.Max(1, AudioSettings.outputSampleRate) * 3);
        double duration = ids.Max(id => a.ClipForAbility(id).length / Mathf.Max(.1f, Mathf.Abs(a.castSource.pitch)));
        double dspStart = AudioSettings.dspTime, dspEnd = dspStart + duration + bufferGrace;
        double realtimeDeadline = EditorApplication.timeSinceStartup + duration + Math.Max(2, bufferGrace * 4);
        bool stereo = AudioSettings.speakerMode != AudioSpeakerMode.Mono;
        Action collect = () =>
        {
            suppressed |= AudioListener.pause || AudioListener.volume <= .000001f || sources.Any(source => source.mute) ||
                          controls.Any(control => control.mute || !control.isActiveAndEnabled) || a.swingSource.mute;
            if (suppressed) return;
            if (productionSoundscape != null && Time.unscaledTime <= (float)duckField.GetValue(productionSoundscape))
            {
                duckBlocks++;
                duckGainsValid &= HasDuckedGains();
            }
            AudioListener.GetOutputData(mix, 0);
            if (stereo) AudioListener.GetOutputData(rightMix, 1);
            blocks++;
            double blockEnergy = 0;
            for (int sample = 0; sample < buffer.Length; sample++)
            {
                listenerPeak = Mathf.Max(listenerPeak, Mathf.Abs(mix[sample]));
                if (stereo) listenerPeak = Mathf.Max(listenerPeak, Mathf.Abs(rightMix[sample]));
            }
            foreach (var source in sources)
            {
                source.GetOutputData(buffer, 0);
                if (stereo) source.GetOutputData(rightSource, 1);
                for (int sample = 0; sample < buffer.Length; sample++)
                {
                    sourcePeak = Mathf.Max(sourcePeak, Mathf.Abs(buffer[sample]));
                    blockEnergy += (double)buffer[sample] * buffer[sample];
                    if (stereo)
                    {
                        sourcePeak = Mathf.Max(sourcePeak, Mathf.Abs(rightSource[sample]));
                        blockEnergy += (double)rightSource[sample] * rightSource[sample];
                    }
                }
            }
            double count = buffer.Length * (stereo ? 2 : 1);
            if (Math.Sqrt(blockEnergy / count) > .002 * Mathf.Min(1f, AudioListener.volume / .7071f))
            {
                sourceActiveBlocks++;
                sourceEnergy += blockEnergy / (stereo ? 2 : 1);
            }
        };
        while (AudioSettings.dspTime < dspEnd && EditorApplication.timeSinceStartup < realtimeDeadline)
        {
            collect(); yield return null;
        }
        double finishDeadline = EditorApplication.timeSinceStartup + Math.Max(1, bufferGrace * 4);
        while (!AudioListener.pause && (sources.Any(source => source.isPlaying) || a.swingSource.isPlaying) && EditorApplication.timeSinceStartup < finishDeadline)
        {
            collect(); yield return null;
        }
        double activeRms = Math.Sqrt(sourceEnergy / Math.Max(1, sourceActiveBlocks * buffer.Length));
        report.AppendLine("  Legal four skills " + string.Join(",", ids.Select(value => value.ToString()).ToArray()) + " + SPACE; blocks=" + blocks + "; source peak=" + sourcePeak.ToString("F6") +
                          "; active RMS=" + activeRms.ToString("F6") + "; stereo listener peak=" + listenerPeak.ToString("F6") +
                          "; native mixer=" + mixGroup.audioMixer.name + "; master volume=" + AudioListener.volume.ToString("F6") +
                          "; production duck blocks=" + duckBlocks + "; duck gains valid=" + duckGainsValid);
        for (int index = 0; index < sources.Length; index++)
            report.AppendLine("  " + sources[index].name + "; source DSP block delta=" + (sourceLimiters[index].ProcessedBlocks - processedBefore[index]) +
                              "; limiter input peak before=" + inputBefore[index].ToString("F6") + "; limiter input peak after=" + sourceLimiters[index].PeakInput.ToString("F6") +
                              "; limiter output peak=" + sourceLimiters[index].PeakOutput.ToString("F6"));
        if (suppressed)
        {
            skips++; report.AppendLine("SKIP Legal overlap playback retains existing player mute/volume/pause.");
        }
        else
        {
            Check(blocks >= 2 && sourceActiveBlocks >= 2 && sourcePeak > .15f * Mathf.Min(1f, AudioListener.volume / .7071f) &&
                  activeRms > .04 * Mathf.Min(1f, AudioListener.volume / .7071f),
                  "Legal simultaneous skills have meaningful measured source energy");
            Check(sourceLimiters.Select((value, index) => value.ProcessedBlocks > processedBefore[index] && value.PeakOutput <= RegrowthSourceAudioLimiter.Ceiling + .0001f).All(value => value),
                  "Every actual skill source DSP callback processes the overlap with bounded output");
            Check(duckBlocks >= 1 && duckGainsValid, "All three production music and ambience gains stay at the duck floor during the actual overlap cue");
            Check(listenerPeak > .00001f && listenerPeak < .98f,
                  "Actual four skills plus SPACE and live music reach both listener channels without clipping");
            if (AudioListener.volume >= .999f && sourcePeak > 1f)
                Check(sourcePeak > 1f && sourceLimiters.Any(value => value.PeakInput > 1f),
                      "This full-master overlap has measured pre-filter source output above full scale and bounded DSP output");
            else if (AudioListener.volume >= .999f)
                report.AppendLine("INFO This quartet's measured source peak stays within full scale; bounded DSP output and listener headroom are still required.");
            else report.AppendLine("INFO Lower user master volume retained; above-full-scale input requirement applies only at full master.");
        }
        if (!AudioListener.pause)
            Check(sources.All(source => !source.isPlaying && !source.loop) && !a.swingSource.isPlaying && !a.swingSource.loop,
                  "All simultaneous skill and SPACE one-shots finish without loops");
        Check(a.EatPlayCount == foodBefore && ids.Select((id, index) => a.AbilityPlayCount(id) == playsBefore[index] + (skillEnabled[index] ? 1 : 0)).All(value => value),
              "Overlap playback does not retrigger casts or the feeding recording");
    }
    IEnumerator Measure(AudioSource source, AudioClip clip, string label, bool requireSkillOutput = false, AudioSource control = null)
    {
        Check(source != null && clip != null && (source.clip == clip || source == fixture.audio.castSource), "Installed source and clip mapped: " + label);
        if (source == null || clip == null) yield break;
        var sourceLimiter = requireSkillOutput ? source.GetComponent<RegrowthSourceAudioLimiter>() : null;
        long processedBefore = sourceLimiter == null ? 0 : sourceLimiter.ProcessedBlocks;
        bool suppressed = AudioListener.pause || AudioListener.volume <= .000001f || source.mute || !source.isActiveAndEnabled || source.volume <= .000001f ||
                          (control != null && (control.mute || !control.isActiveAndEnabled || control.volume <= .000001f));
        int blocks = 0, activeBlocks = 0, duckBlocks = 0;
        bool duckGainsValid = true;
        double energy = 0, activeEnergy = 0, maximumBlockRms = 0;
        float peak = 0, listenerPeak = 0;
        // Respect a lowered user master level. Silence in the bounded DSP
        // completion grace must not dilute the audible part of a one-shot.
        float listenerScale = Mathf.Min(1f, AudioListener.volume / .7071f);
        double activeFloor = .002 * listenerScale;
        int bufferFrames, bufferCount;
        AudioSettings.GetDSPBufferSize(out bufferFrames, out bufferCount);
        double queuedSeconds = bufferFrames * (double)bufferCount / Math.Max(1, AudioSettings.outputSampleRate);
        double bufferGrace = Math.Max(.15, queuedSeconds * 3);
        double duration = clip.length / Mathf.Max(.1f, Mathf.Abs(source.pitch));
        double dspStart = AudioSettings.dspTime;
        double dspEnd = dspStart + duration + bufferGrace;
        double realtimeDeadline = EditorApplication.timeSinceStartup + duration + Math.Max(2, bufferGrace * 4);
        Action collect = () =>
        {
            suppressed |= AudioListener.pause || AudioListener.volume <= .000001f || source.mute || !source.isActiveAndEnabled || source.volume <= .000001f ||
                          (control != null && (control.mute || !control.isActiveAndEnabled || control.volume <= .000001f));
            if (!suppressed)
            {
                if (requireSkillOutput && productionSoundscape != null && Time.unscaledTime <= (float)duckField.GetValue(productionSoundscape))
                {
                    duckBlocks++;
                    duckGainsValid &= HasDuckedGains();
                }
                source.GetOutputData(buffer, 0); AudioListener.GetOutputData(mix, 0); blocks++;
                double blockEnergy = 0;
                for (int i = 0; i < buffer.Length; i++)
                {
                    blockEnergy += (double)buffer[i] * buffer[i]; peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
                    listenerPeak = Mathf.Max(listenerPeak, Mathf.Abs(mix[i]));
                }
                energy += blockEnergy;
                double blockRms = Math.Sqrt(blockEnergy / buffer.Length);
                maximumBlockRms = Math.Max(maximumBlockRms, blockRms);
                if (blockRms > activeFloor)
                {
                    activeBlocks++;
                    activeEnergy += blockEnergy;
                }
            }
        };
        // Clip playback follows the DSP clock. An editor test can block the
        // main thread after PlayOneShot was queued, so wall time alone cannot
        // establish that the audio thread consumed the clip and its buffers.
        while (AudioSettings.dspTime < dspEnd && EditorApplication.timeSinceStartup < realtimeDeadline)
        {
            collect();
            yield return null;
        }
        // isPlaying is published back to the game thread. Give the queued
        // voice a bounded completion window after a delayed editor frame;
        // continue measuring its output instead of forcibly stopping it.
        double finishDeadline = EditorApplication.timeSinceStartup + Math.Max(1, bufferGrace * 4);
        while (!AudioListener.pause && source.isPlaying && EditorApplication.timeSinceStartup < finishDeadline)
        {
            collect();
            yield return null;
        }
        double rms = Math.Sqrt(energy / Math.Max(1, blocks * buffer.Length));
        double activeRms = Math.Sqrt(activeEnergy / Math.Max(1, activeBlocks * buffer.Length));
        report.AppendLine("  " + label + "; blocks=" + blocks + "; source peak=" + peak.ToString("F6") + "; RMS=" + rms.ToString("F6") + "; listener peak=" + listenerPeak.ToString("F6") +
                          "; active blocks=" + activeBlocks + "; active RMS=" + activeRms.ToString("F6") + "; maximum block RMS=" + maximumBlockRms.ToString("F6") +
                          "; DSP seconds=" + (AudioSettings.dspTime - dspStart).ToString("F3") + "; buffer grace=" + bufferGrace.ToString("F3") +
                          "; production duck blocks=" + duckBlocks + "; duck gains valid=" + duckGainsValid);
        if (sourceLimiter != null)
            report.AppendLine("  Source DSP / " + label + "; block delta=" + (sourceLimiter.ProcessedBlocks - processedBefore) +
                              "; input peak=" + sourceLimiter.PeakInput.ToString("F6") + "; output peak=" + sourceLimiter.PeakOutput.ToString("F6"));
        if (suppressed) { skips++; report.AppendLine("SKIP Playback measurement retains existing player mute/volume/pause: " + label); }
        else
        {
            Check(blocks >= 2 && peak > .00001f && rms > .000001, "Installed recording has measured source output: " + label);
            if (requireSkillOutput)
            {
                Check(activeBlocks >= 2 && peak >= .15f * listenerScale && activeRms >= .04 * listenerScale,
                      "Skill is measurably audible above a nonzero-only signal: " + label);
                Check(sourceLimiter != null && sourceLimiter.isActiveAndEnabled && sourceLimiter.ProcessedBlocks > processedBefore && sourceLimiter.PeakOutput <= RegrowthSourceAudioLimiter.Ceiling + .0001f,
                      "Installed skill source DSP callback runs with bounded output: " + label);
                Check(duckBlocks >= 1 && duckGainsValid, "Actual production music and ambience stay ducked during the skill cue: " + label);
            }
            Check(peak < .98f && listenerPeak < .995f && listenerPeak > .00001f, "Recording reaches listener with sampled headroom: " + label);
        }
        if (!AudioListener.pause) Check(!source.isPlaying && !source.loop, "One-shot finishes without looping: " + label);
    }
    void CheckProductionDuck(AudioClip clip, string label)
    {
        Check(productionSoundscape != null && clip != null &&
              (float)duckField.GetValue(productionSoundscape) >= Time.unscaledTime + clip.length + .05f && HasDuckedGains(),
              "Accepted cast ducks the actual three production sources for its full cue and tail: " + label);
    }
    bool HasDuckedGains()
    {
        if (productionSoundscape == null || productionSoundscape.ambience == null || productionSoundscape.shallowMusic == null || productionSoundscape.deepMusic == null)
            return false;
        productionSoundscape.GetMusicGains(productionSoundscape.DeepBlend, out float shallow, out float deep);
        return Mathf.Abs(productionSoundscape.ambience.volume - productionSoundscape.ambienceVolume * .45f) <= .001f &&
               Mathf.Abs(productionSoundscape.shallowMusic.volume - shallow * .45f) <= .001f &&
               Mathf.Abs(productionSoundscape.deepMusic.volume - deep * .45f) <= .001f;
    }
    void Check(bool pass, string label) { checks++; if (!pass) failures++; report.AppendLine((pass ? "PASS " : "FAIL ") + label); }
    void Watchdog()
    {
        if (EditorApplication.timeSinceStartup <= deadline) return;
        failures++; report.AppendLine("FAIL Playback sampling timed out."); Complete();
    }
    void OnReload() { failures++; report.AppendLine("FAIL Scripts reloaded during playback sampling."); Complete(); }
    void PlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingPlayMode) return;
        failures++; report.AppendLine("FAIL Play Mode exited during playback sampling."); Complete();
    }
    void OnDestroy() { Complete(); }
    void Complete()
    {
        if (completed) return; completed = true;
        try
        {
        StopAllCoroutines();
        AssemblyReloadEvents.beforeAssemblyReload -= OnReload;
        EditorApplication.playModeStateChanged -= PlayModeChanged;
        EditorApplication.update -= Watchdog;
        try { fixture?.Dispose(); }
        catch (Exception error) { failures++; report.AppendLine("FAIL Cleaning playback fixture: " + error); }
        finally { fixture = null; }
        if (duckStateCaptured && productionSoundscape != null)
        {
            try
            {
                duckField.SetValue(productionSoundscape, originalDuckUntil);
                applyGains.Invoke(productionSoundscape, null);
                Check((float)duckField.GetValue(productionSoundscape) == originalDuckUntil,
                      "Playback sampling restores the preexisting production music duck state");
            }
            catch (Exception error) { failures++; report.AppendLine("FAIL Restoring production music duck state: " + error); }
        }
        Random.state = random; Time.timeScale = scale;
        if (live != null)
        {
            // OnEnable now rebuilds keys for editor reload recovery. Preserve
            // the state immediately before this callback, so restoration does
            // not itself change key history or hide mutations during sampling.
            var beforeEnableKeys = (int[])live.abilityKeys.Clone();
            live.enabled = liveEnabled;
            if (!live.abilityKeys.SequenceEqual(beforeEnableKeys))
            {
                Array.Copy(beforeEnableKeys, live.abilityKeys, beforeEnableKeys.Length);
                report.AppendLine("INFO Restored skill keys changed solely by re-enabling the live controller.");
            }
        }
        if (progress != null && !progress.Matches(live)) report.AppendLine(progress.Differences(live));
        Check(progress != null && progress.Matches(live), "Playback sampling preserves live gameplay, skill assignment and counters");
        Check(AudioListener.volume == volume && AudioListener.pause == pause, "Playback sampling preserves user listener controls");
        report.AppendLine(checks + " checks; " + failures + " failures; " + skips + " suppressed measurements");
        report.AppendLine(failures == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        Directory.CreateDirectory(RegrowthCombatAudioValidation.Output);
        File.WriteAllText(RegrowthCombatAudioValidation.Output + "playback-validation.txt", report.ToString());
        }
        finally
        {
            RegrowthCombatAudioValidation.IsSampling = false;
            try
            {
                if (autoRefreshSuppressed)
                {
                    autoRefreshSuppressed = false;
                    AssetDatabase.AllowAutoRefresh();
                }
            }
            finally
            {
                if (assemblyReloadLocked)
                {
                    assemblyReloadLocked = false;
                    EditorApplication.UnlockReloadAssemblies();
                }
                if (gameObject != null) Destroy(gameObject);
            }
        }
    }
}
#endif
