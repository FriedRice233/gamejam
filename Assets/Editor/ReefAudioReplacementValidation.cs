#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Tests the selected recordings and the actual ability entry point. The existing
// ReefAudioValidation separately samples the entire map and depth crossfade.
public static class ReefAudioReplacementValidation
{
    public const string Output = "Logs/AudioReplacement/";
    internal static bool Running;

    [MenuItem("Tools/Codex/Audio/Verify Selected Audio Assets")]
    public static void VerifyInstalled()
    {
        var report = new StringBuilder("Selected audio assets - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        Action<bool, string> check = (pass, label) => {
            report.AppendLine((pass ? "PASS " : "FAIL ") + label);
            if (!pass) failures.Add(label);
        };
        var game = ReefAudioSetup.Components<RegrowthGame>().Single(g => g.gameObject.activeInHierarchy);
        var sound = ReefAudioSetup.Components<ReefSoundscape>().Single(s => s.gameObject.activeInHierarchy);
        var audio = game.actor.GetComponent<RegrowthPlayerAudio>();
        check(audio != null && audio.enabled && game.playerAudio == audio,
            "The current player owns the assigned skill audio controller");
        CheckAsset(sound.ambience, ReefAudioSetup.AmbientPath, true, check);
        CheckAsset(sound.shallowMusic, ReefAudioSetup.ShallowPath, true, check);
        CheckAsset(sound.deepMusic, ReefAudioSetup.DeepPath, true, check);
        CheckAsset(audio == null ? null : audio.dashSource, ReefAudioSetup.DashPath, false, check);
        CheckAsset(audio == null ? null : audio.hitSource, ReefAudioSetup.EatPath, false, check);
        if (audio != null && audio.dashSource != null)
        {
            var source = audio.dashSource;
            check(source.transform == game.actor || source.transform.IsChildOf(game.actor),
                "Jet skill audio belongs to the protagonist hierarchy");
            check(source != sound.ambience && source != sound.shallowMusic && source != sound.deepMusic,
                "Jet one-shot has an independent source from all three music layers");
        }
        check(sound.player == game.actor, "Depth music follows the playable character");
        check(ReefAudioSetup.Components<AudioListener>().Count(l => l.enabled && l.gameObject.activeInHierarchy) == 1,
            "Exactly one active audio listener");
        sound.GetMusicGains(sound.EvaluateDepth(sound.shallowEdgeY + 1), out float topShallow, out float topDeep);
        sound.GetMusicGains(sound.EvaluateDepth(sound.deepEdgeY - 1), out float bottomShallow, out float bottomDeep);
        check(Mathf.Abs(topShallow - sound.shallowVolume) < .0001f && topDeep < .0001f,
            "Shallow region selects shallow music without the deep recording");
        check(Mathf.Abs(bottomDeep - sound.deepVolume) < .0001f && bottomShallow < .0001f,
            "Deep region selects oceanic-depths without the shallow recording");
        check(sound.EvaluateDepth(game.bossPosition.y) > .99f, "Whale basin is inside the deep audio region");
        check(sound.ambienceVolume > 0, "Underwater global bed remains enabled at every depth");
        for (int i = 0; i <= 20; i++)
        {
            sound.GetMusicGains(i / 20f, out float shallow, out float deep);
            check(shallow >= 0 && deep >= 0 && shallow + deep > 0 &&
                shallow <= 1 && deep <= 1 && sound.ambienceVolume <= 1,
                "Depth blend " + i + "/20 has music coverage and valid source gains");
        }
        report.AppendLine("RESULT: " + (failures.Count == 0 ? "PASS" : "FAIL"));
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "installed-validation.txt", report.ToString());
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
    }

    static void CheckAsset(AudioSource source, string path, bool loop, Action<bool, string> check)
    {
        check(source != null, "Audio source exists for " + path);
        if (source == null) return;
        check(source.clip != null && AssetDatabase.GetAssetPath(source.clip) == path,
            "Exact selected recording: " + path);
        check(source.enabled && source.gameObject.activeInHierarchy && source.spatialBlend == 0 &&
            source.loop == loop && !source.playOnAwake && source.dopplerLevel == 0 &&
            !source.ignoreListenerVolume && !source.ignoreListenerPause,
            "2D " + (loop ? "loop" : "ability-only one-shot") + " respects listener controls: " + source.name);
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        check(importer != null, "Audio importer exists: " + path);
        if (importer == null) return;
        check(loop ? importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming &&
                     !importer.preloadAudioData && importer.loadInBackground :
                     importer.defaultSampleSettings.loadType == AudioClipLoadType.DecompressOnLoad && importer.preloadAudioData,
            loop ? "Long recording streams in background: " + path : "Short jet recording is preloaded for immediate playback");
        check(loop ? importer.defaultSampleSettings.sampleRateSetting == AudioSampleRateSetting.OverrideSampleRate &&
                     importer.defaultSampleSettings.sampleRateOverride == 48000 :
                     importer.defaultSampleSettings.compressionFormat == AudioCompressionFormat.PCM &&
                     !importer.loadInBackground && source.clip != null && source.clip.frequency >= 44100,
            loop ? "Long recording imports at the project 48 kHz rate: " + path :
                   "Short sound uses preloaded uncompressed PCM at its native rate: " + path);
        check(source.clip != null && source.clip.length > 0 && source.clip.samples > 0,
            "Imported recording contains audio samples: " + path);
    }

    [MenuItem("Tools/Codex/Audio/Verify Live Selected Audio")]
    public static void RunLive()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || SceneManager.GetActiveScene().name != "Level")
            throw new InvalidOperationException("Selected audio validation requires unpaused Play Mode in Level.");
        if (Running || ReefAudioValidation.Running)
            throw new InvalidOperationException("Another audio validation is already running.");
        VerifyInstalled();
        var host = new GameObject("Temporary selected audio validation") { hideFlags = HideFlags.HideAndDontSave };
        Running = true;
        try { host.AddComponent<ReefAudioReplacementValidationRunner>().Begin(); }
        catch { Running = false; UnityEngine.Object.DestroyImmediate(host); throw; }
    }
}

public sealed class ReefAudioReplacementValidationRunner : MonoBehaviour
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    readonly StringBuilder report = new StringBuilder();
    readonly List<ValueSnapshot> snapshots = new List<ValueSnapshot>();
    readonly Dictionary<Behaviour, bool> controllers = new Dictionary<Behaviour, bool>();
    readonly float[] samples = new float[1024], listenerSamples = new float[1024];
    RegrowthGame game;
    RegrowthPlayerAudio audio;
    RegrowthEnemy[] enemies;
    HashSet<RegrowthSkillEffect> effects;
    HashSet<RegrowthAbilityCast> casts;
    Vector3 actorPosition;
    float originalTimeScale;
    UnityEngine.Random.State randomState;
    bool captured, completed, hostDestroyed;
    double started;
    int checks, failures, skips;

    public void Begin()
    {
        started = EditorApplication.timeSinceStartup;
        report.AppendLine("Selected audio live validation - " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Tests call the real RegrowthGame.UseSkill and sample its assigned source; user volume/mute/pause and PlayerPrefs are not changed.");
        Directory.CreateDirectory(ReefAudioReplacementValidation.Output);
        File.WriteAllText(ReefAudioReplacementValidation.Output + "live-validation.txt", report + "RUNNING\n");
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Watchdog;
        AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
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
                catch (Exception error) { Fail(error.ToString()); break; }
                if (!more) break;
                yield return next;
            }
        }
        finally
        {
            try { (tests as IDisposable)?.Dispose(); }
            catch (Exception error) { Fail("Test cleanup: " + error); }
            Complete();
        }
    }

    IEnumerator Tests()
    {
        Capture();
        float deadline = Time.realtimeSinceStartup + 8;
        while (audio.dashSource.clip.loadState != AudioDataLoadState.Loaded && Time.realtimeSinceStartup < deadline) yield return null;
        Check(audio.dashSource.clip.loadState == AudioDataLoadState.Loaded, "Jet recording is loaded before the first skill press");
        int before = audio.DashPlayCount;
        bool playingBefore = audio.dashSource.isPlaying;
        game.MoveActor(Vector2.right * .05f);
        game.actor.position = actorPosition;
        yield return new WaitForSecondsRealtime(.12f);
        Check(audio.DashPlayCount == before && audio.dashSource.isPlaying == playingBefore,
            "Ordinary movement does not request the jet sound");
        ConfigureSlot(1);
        bool successful = game.UseSkill(0);
        bool listenerPaused = AudioListener.pause;
        Check(successful && game.readyAt[0] > Time.time, "Ready jet skill succeeds and enters its real cooldown");
        if (!listenerPaused)
        {
            Check(audio.DashPlayCount == before + 1, "One successful jet skill requests exactly one sound");
            Check(audio.dashSource.isPlaying, "Jet source starts playing on the successful skill press");
        }
        else { skips++; report.AppendLine("SKIP play-state/count expectation while listener audio is paused; user pause retained."); }
        int afterJet = audio.DashPlayCount;
        Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet, "Cooldown rejection does not replay the sound");
        Check(!game.UseSkill(-1) && !game.UseSkill(8) && audio.DashPlayCount == afterJet,
            "Invalid skill slots do not replay the sound");

        bool suppressed = AudioSuppressed();
        int blocks = 0; double energy = 0; float peak = 0, listenerPeak = 0;
        float end = Time.realtimeSinceStartup + Mathf.Max(.3f, audio.dashSource.clip.length + .1f);
        while (Time.realtimeSinceStartup < end)
        {
            suppressed |= AudioSuppressed();
            if (!suppressed)
            {
                audio.dashSource.GetOutputData(samples, 0);
                AudioListener.GetOutputData(listenerSamples, 0);
                blocks++;
                for (int i = 0; i < samples.Length; i++)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(samples[i])); energy += (double)samples[i] * samples[i];
                    listenerPeak = Mathf.Max(listenerPeak, Mathf.Abs(listenerSamples[i]));
                }
            }
            yield return null;
        }
        double rms = blocks > 0 ? Math.Sqrt(energy / (blocks * samples.Length)) : 0;
        report.AppendLine("Jet samples: blocks=" + blocks + "; source peak=" + peak.ToString("G6") +
            "; source RMS=" + rms.ToString("G6") + "; listener peak=" + listenerPeak.ToString("G6"));
        if (suppressed)
        {
            skips++; report.AppendLine("SKIP measured audibility: existing listener/source mute, volume or pause suppresses audio. No user audio controls were changed.");
        }
        else
        {
            Check(blocks >= 2 && peak > .000001f && rms > .0000001,
                "The successful jet skill produces nonzero measured source audio");
            Check(listenerPeak > .000001f, "The listener receives nonzero mixed audio during the skill");
            Check(peak < .98f, "Measured jet-source peak retains headroom without clipping");
            Check(listenerPeak < .98f, "Measured jet plus scene mix retains headroom without clipping");
        }
        if (!AudioListener.pause) Check(!audio.dashSource.isPlaying, "Short jet sound ends and does not loop");

        game.readyAt[0] = 0; game.intact[0] = false;
        Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet, "A severed jet arm cannot play its sound");
        game.intact[0] = true; game.unlocked[0] = false;
        Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet, "A locked jet arm cannot play its sound");
        ConfigureSlot(1); SetProperty(game, "MenuOpen", true);
        Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet, "The skill menu blocks the jet sound");
        SetProperty(game, "MenuOpen", false); SetProperty(game, "PendingUpgrades", 1);
        Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet, "A pending upgrade blocks the jet sound");
        SetProperty(game, "PendingUpgrades", 0); SetProperty(game, "Phase", RegrowthPhase.Dead);
        Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet, "A dead player cannot trigger the jet sound");
        SetProperty(game, "Phase", RegrowthPhase.Playing);
        foreach (int ability in new[] { 0, 4, 6, RegrowthAbilities.Saliva, RegrowthAbilities.Barrier })
        {
            ConfigureSlot(ability);
            Check(game.UseSkill(0) && audio.DashPlayCount == afterJet,
                "Other active skill has no jet sound: " + RegrowthAbilities.Names[ability]);
        }
        foreach (int ability in RegrowthAbilities.PassiveCandidates)
        {
            ConfigureSlot(ability);
            Check(!game.UseSkill(0) && audio.DashPlayCount == afterJet,
                "Passive ability has no jet sound: " + RegrowthAbilities.Names[ability]);
        }
        Check(Vector3.Distance(game.actor.position, actorPosition) < .0001f,
            "The real player remains at the original position after the skill probes");
    }

    void ConfigureSlot(int ability)
    {
        game.abilities[0] = ability; game.unlocked[0] = game.intact[0] = true; game.readyAt[0] = 0;
        if (RegrowthAbilities.IsActive(ability)) game.abilityKeys[ability] = 0;
    }
    bool AudioSuppressed()
    {
        return AudioListener.pause || AudioListener.volume <= 0 || EditorUtility.audioMasterMute ||
            audio.dashSource.mute || audio.dashSource.volume <= 0;
    }
    void Capture()
    {
        game = FindObjectOfType<RegrowthGame>();
        if (game == null || game.actor == null) throw new InvalidOperationException("Playable protagonist missing.");
        audio = game.actor.GetComponent<RegrowthPlayerAudio>();
        if (audio == null || audio.dashSource == null || audio.dashSource.clip == null)
            throw new InvalidOperationException("Jet audio source/clip missing.");
        if (audio.dashSource.isPlaying) throw new InvalidOperationException("Wait until the current jet sound finishes before validating.");
        snapshots.Add(new ValueSnapshot(game));
        if (game.PlayerVisual != null) snapshots.Add(new ValueSnapshot(game.PlayerVisual));
        if (game.SkillVisual != null) snapshots.Add(new ValueSnapshot(game.SkillVisual));
        enemies = game.enemies.ToArray();
        effects = new HashSet<RegrowthSkillEffect>(FindObjectsOfType<RegrowthSkillEffect>());
        casts = new HashSet<RegrowthAbilityCast>(FindObjectsOfType<RegrowthAbilityCast>());
        actorPosition = game.actor.position; originalTimeScale = Time.timeScale; randomState = UnityEngine.Random.state;
        captured = true;
        Freeze(game); foreach (RegrowthEnemy enemy in enemies) if (enemy != null) Freeze(enemy);
        if (game.PlayerVisual != null) Freeze(game.PlayerVisual);
        if (game.SkillVisual != null) Freeze(game.SkillVisual);
        Time.timeScale = 0; game.enemies.Clear();
        SetProperty(game, "Phase", RegrowthPhase.Playing); SetProperty(game, "MenuOpen", false); SetProperty(game, "PendingUpgrades", 0);
        // Keep any pre-test shield alive; GrantShield must only replace the test shield.
        typeof(RegrowthGame).GetField("shieldVisual", Fields).SetValue(game, null);
        typeof(RegrowthGame).GetField("shieldReduction", Fields).SetValue(game, 0f);
        report.AppendLine("User controls: listener volume=" + AudioListener.volume + "; pause=" + AudioListener.pause +
            "; Editor mute=" + EditorUtility.audioMasterMute + "; source mute=" + audio.dashSource.mute);
    }
    void Freeze(Behaviour behaviour) { controllers[behaviour] = behaviour.enabled; behaviour.enabled = false; }
    static void SetProperty(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField("<" + name + ">k__BackingField", Fields);
        if (field == null) throw new InvalidOperationException("Cannot set test state: " + name);
        field.SetValue(target, value);
    }
    void Restore()
    {
        if (!captured) return;
        try
        {
            if (audio != null && audio.dashSource != null) audio.dashSource.Stop();
            foreach (var cast in FindObjectsOfType<RegrowthAbilityCast>()) if (!casts.Contains(cast)) DestroyImmediate(cast.gameObject);
            foreach (var effect in FindObjectsOfType<RegrowthSkillEffect>()) if (!effects.Contains(effect)) DestroyImmediate(effect.gameObject);
            foreach (ValueSnapshot snapshot in snapshots) snapshot.Restore();
            if (game != null) { game.enemies.Clear(); game.enemies.AddRange(enemies.Where(e => e != null)); game.actor.position = actorPosition; }
            foreach (var state in controllers) if (state.Key != null) state.Key.enabled = state.Value;
        }
        finally { Time.timeScale = originalTimeScale; UnityEngine.Random.state = randomState; captured = false; }
    }
    sealed class ValueSnapshot
    {
        readonly object target;
        readonly Dictionary<FieldInfo, object> values = new Dictionary<FieldInfo, object>();
        public ValueSnapshot(object target)
        {
            this.target = target;
            foreach (var field in target.GetType().GetFields(Fields))
            {
                object value = field.GetValue(target);
                if (field.FieldType.IsArray) values[field] = value == null ? null : ((Array)value).Clone();
                else if (field.FieldType.IsValueType || field.FieldType == typeof(string) || typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType)) values[field] = value;
            }
        }
        public void Restore()
        {
            foreach (var pair in values)
            {
                if (pair.Key.IsInitOnly && pair.Value is Array source)
                    Array.Copy(source, (Array)pair.Key.GetValue(target), source.Length);
                else if (!pair.Key.IsInitOnly) pair.Key.SetValue(target, pair.Value);
            }
        }
    }
    void Check(bool pass, string label) { checks++; if (pass) report.AppendLine("PASS " + label); else Fail(label); }
    void Fail(string label) { failures++; report.AppendLine("FAIL " + label); }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Fail("Unity " + type + ": " + message + "\n" + stack);
    }
    void Watchdog()
    {
        if (!completed && (!EditorApplication.isPlaying || EditorApplication.isPaused || EditorApplication.timeSinceStartup - started > 30))
            Abort("Play Mode stopped/paused or the 30-second watchdog expired.");
    }
    void BeforeReload() { if (!completed) Abort("Assembly reload interrupted validation."); }
    void Abort(string message) { Fail(message); StopAllCoroutines(); Complete(); }
    void Complete()
    {
        if (completed) return; completed = true;
        try { Restore(); } catch (Exception error) { Fail("State restoration: " + error); }
        Application.logMessageReceived -= OnLog; EditorApplication.update -= Watchdog; AssemblyReloadEvents.beforeAssemblyReload -= BeforeReload;
        ReefAudioReplacementValidation.Running = false;
        report.AppendLine("Checks=" + checks + "; failures=" + failures + "; audio-output skips=" + skips);
        report.AppendLine("RESULT: " + (failures == 0 ? "PASS" : "FAIL"));
        report.AppendLine("Player state, effects, enemies, controllers, random state and time scale restored. No user volume, mute, pause or PlayerPrefs settings changed.");
        Directory.CreateDirectory(ReefAudioReplacementValidation.Output);
        File.WriteAllText(ReefAudioReplacementValidation.Output + "live-validation.txt", report.ToString());
        Debug.Log("Selected audio live validation " + (failures == 0 ? "PASS" : "FAIL") + ": " + ReefAudioReplacementValidation.Output + "live-validation.txt");
        if (!hostDestroyed && gameObject != null) Destroy(gameObject);
    }
    void OnDestroy() { hostDestroyed = true; if (!completed) { Fail("Validation host destroyed before completion."); Complete(); } }
}
#endif
