#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ReefAudioValidation
{
    internal static bool Running;

    [MenuItem("Tools/Codex/Reference Reef/Verify Live Audio Coverage")]
    public static void RunLive()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Audio coverage validation requires unpaused Play Mode.");
        if (SceneManager.GetActiveScene().name != "Level")
            throw new InvalidOperationException("Audio coverage validation requires the running Level scene.");
        if (Running) throw new InvalidOperationException("Audio coverage validation is already running.");
        var host = new GameObject("Temporary reef audio validation");
        host.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Running = true;
            host.AddComponent<ReefAudioValidationRunner>().Begin();
        }
        catch
        {
            Running = false;
            UnityEngine.Object.DestroyImmediate(host);
            throw;
        }
    }
}

// Kept in the Editor assembly; this temporary behaviour is never saved in a scene.
public sealed class ReefAudioValidationRunner : MonoBehaviour
{
    const string Output = "Logs/AudioCoverage/live-validation.txt";
    readonly StringBuilder report = new StringBuilder();
    readonly List<EnemyState> enemies = new List<EnemyState>();
    readonly float[] sourceBuffer = new float[2048], listenerBuffer = new float[2048], shallowBuffer = new float[2048], deepBuffer = new float[2048];
    ReefSoundscape soundscape;
    RegrowthGame game;
    Camera view;
    Transform originalPlayer, probe;
    Vector3 cameraPosition, actorPosition;
    Quaternion cameraRotation;
    float cameraSize, originalTimeScale;
    bool gameEnabled, snapshotTaken, completed, hostDestroyed, reloadLocked;
    int checks, failures, audioSkips, pointsCompleted;
    double wallStarted;

    struct EnemyState { public RegrowthEnemy enemy; public bool enabled; }
    struct ProbePoint { public string name; public Vector2 position; }

    sealed class AudioStats
    {
        public int blocks, values;
        public double sourceSquares, listenerSquares, shallowSquares, deepSquares;
        public float sourcePeak, listenerPeak, shallowPeak, deepPeak;
        public float SourceRms { get { return values > 0 ? (float)Math.Sqrt(sourceSquares / values) : 0f; } }
        public float ListenerRms { get { return values > 0 ? (float)Math.Sqrt(listenerSquares / values) : 0f; } }
        public float ShallowRms { get { return values > 0 ? (float)Math.Sqrt(shallowSquares / values) : 0f; } }
        public float DeepRms { get { return values > 0 ? (float)Math.Sqrt(deepSquares / values) : 0f; } }
    }

    public void Begin()
    {
        wallStarted = EditorApplication.timeSinceStartup;
        report.AppendLine("Live reef audio coverage - " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Existing Level audio is sampled. Only a hidden audio-position probe and camera overview are moved; the real actor is not teleported.");
        Application.logMessageReceived += OnLog;
        EditorApplication.update += WatchForInterruption;
        AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, report + "RUNNING\n");
        // Keep this short live sample atomic if another editor task imports a
        // script. Any deferred reload resumes as soon as the probe restores state.
        EditorApplication.LockReloadAssemblies();
        reloadLocked = true;
        try { StartCoroutine(Guard()); }
        catch { Complete(); throw; }
    }

    IEnumerator Guard()
    {
        IEnumerator tests = Tests();
        try
        {
            while (true)
            {
                object next = null;
                bool hasNext;
                try { hasNext = tests.MoveNext(); if (hasNext) next = tests.Current; }
                catch (Exception error) { Fail("Validation exception: " + error); break; }
                if (!hasNext) break;
                yield return next;
            }
        }
        finally
        {
            try { (tests as IDisposable)?.Dispose(); }
            catch (Exception error) { Fail("Coroutine cleanup exception: " + error); }
            Complete();
        }
    }

    IEnumerator Tests()
    {
        try
        {
            CaptureAndFreeze();
            float readyDeadline = Time.realtimeSinceStartup + 8f;
            while (!ClipsReady() && Time.realtimeSinceStartup < readyDeadline) yield return null;
            Check(ClipsReady(), "All three streamed clips finished loading and are playing before coverage sampling");
            Rect bounds = game.world;
            var points = new[] {
                new ProbePoint { name = "Spawn/current actor", position = actorPosition },
                new ProbePoint { name = "Central depth transition", position = new Vector2(bounds.center.x, (soundscape.shallowEdgeY + soundscape.deepEdgeY) * .5f) },
                new ProbePoint { name = "Western deep edge", position = new Vector2(bounds.xMin + 1f, bounds.yMin + 3f) },
                new ProbePoint { name = "Eastern shallow edge", position = new Vector2(bounds.xMax - 1f, Mathf.Clamp(soundscape.shallowEdgeY + 3f, bounds.yMin + 1f, bounds.yMax - 1f)) },
                new ProbePoint { name = "Boss basin", position = game.bossPosition },
                new ProbePoint { name = "Central seabed", position = new Vector2(bounds.center.x, bounds.yMin + 1f) }
            };
            float overviewBlend = 0f, overviewShallow = 0f, overviewDeep = 0f, overviewBed = 0f;
            for (int index = 0; index <= points.Length; index++)
            {
                bool overview = index == points.Length;
                string label;
                if (!overview)
                {
                    label = points[index].name;
                    probe.position = points[index].position;
                    // Move only the audio listener camera to the sampled location.
                    // This exposes any accidentally retained distance attenuation.
                    view.transform.position = new Vector3(probe.position.x, probe.position.y, cameraPosition.z);
                    view.orthographicSize = cameraSize;
                }
                else
                {
                    label = "Overview camera; audio probe remains at seabed";
                    overviewBlend = soundscape.DeepBlend;
                    overviewShallow = soundscape.shallowMusic.volume;
                    overviewDeep = soundscape.deepMusic.volume;
                    overviewBed = soundscape.ambience.volume;
                    view.transform.position = new Vector3(bounds.center.x, bounds.center.y, cameraPosition.z);
                    view.orthographicSize = Mathf.Max(bounds.height * .5f, bounds.width * .5f / Mathf.Max(.01f, view.aspect));
                }
                yield return new WaitForSecondsRealtime(Mathf.Max(.1f, soundscape.crossfadeSeconds) + .15f);
                CheckSources(label);
                float target = soundscape.EvaluateDepth(probe.position.y);
                Check(Mathf.Abs(soundscape.DeepBlend - target) <= .025f,
                    label + " blend reaches depth target: actual=" + soundscape.DeepBlend.ToString("F4") + "; target=" + target.ToString("F4"));
                soundscape.GetMusicGains(soundscape.DeepBlend, out float shallow, out float deep);
                Check(Mathf.Abs(soundscape.shallowMusic.volume - shallow) < .01f &&
                    Mathf.Abs(soundscape.deepMusic.volume - deep) < .01f,
                    label + " source gains match the depth mix");
                if (overview)
                    Check(Mathf.Abs(soundscape.DeepBlend - overviewBlend) < .025f &&
                        Mathf.Abs(soundscape.shallowMusic.volume - overviewShallow) < .01f &&
                        Mathf.Abs(soundscape.deepMusic.volume - overviewDeep) < .01f &&
                        Mathf.Abs(soundscape.ambience.volume - overviewBed) < .01f,
                        "Moving/resizing only the camera for overview leaves the mix unchanged");

                var stats = new AudioStats();
                bool skipped = AudioListener.volume <= 0f || EditorUtility.audioMasterMute;
                float sampleEnd = Time.realtimeSinceStartup + .4f;
                while (Time.realtimeSinceStartup < sampleEnd)
                {
                    // Respect a user mute change at any point in this observation.
                    skipped |= AudioListener.volume <= 0f || EditorUtility.audioMasterMute;
                    if (!skipped) Sample(stats);
                    yield return new WaitForSecondsRealtime(.05f);
                }
                report.AppendLine("POINT " + label + ": probe=" + probe.position.ToString("F2") +
                    "; camera=" + view.transform.position.ToString("F2") + "; mix=" + soundscape.DeepBlend.ToString("F4") +
                    "; gains=" + soundscape.shallowMusic.volume.ToString("F4") + "/" + soundscape.deepMusic.volume.ToString("F4") +
                    "; output blocks=" + stats.blocks + "; bed peak/RMS=" + stats.sourcePeak.ToString("G6") + "/" + stats.SourceRms.ToString("G6") +
                    "; listener peak/RMS=" + stats.listenerPeak.ToString("G6") + "/" + stats.ListenerRms.ToString("G6") +
                    "; shallow/deep peaks=" + stats.shallowPeak.ToString("G6") + "/" + stats.deepPeak.ToString("G6"));
                if (skipped)
                {
                    audioSkips++;
                    report.AppendLine("SKIP output audibility: AudioListener.volume is zero or the Editor audio master mute is enabled. User audio settings were preserved.");
                }
                else
                {
                    Check(stats.blocks >= 3, label + " has multiple output samples");
                    Check(stats.sourcePeak > .000001f && stats.SourceRms > .0000001f,
                        label + " global ambience has nonzero measured output");
                    Check(stats.listenerPeak > .000001f && stats.ListenerRms > .0000001f,
                        label + " listener has nonzero measured output");
                    Check(stats.ListenerRms >= .008f * AudioListener.volume && stats.SourceRms >= .005f,
                        label + " retains the calibrated audible output floor instead of only nonzero data");
                    Check(stats.listenerPeak < .98f, label + " sampled mix retains headroom without clipping");
                    if (shallow > .01f) Check(stats.ShallowRms > .0025f, label + " assigned shallow track has usable measured level");
                    if (deep > .01f) Check(stats.DeepRms > .0025f, label + " assigned deep track has usable measured level");
                }
                CheckSources(label + " after output sampling");
                if (!overview) pointsCompleted++;
            }
            // Let the real player's mix settle while gameplay is still frozen.
            soundscape.player = originalPlayer;
            view.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
            view.orthographicSize = cameraSize;
            yield return new WaitForSecondsRealtime(Mathf.Max(.1f, soundscape.crossfadeSeconds) + .15f);
            Check(game.actor != null && Vector3.Distance(game.actor.position, actorPosition) < .0001f,
                "Real player position remained unchanged during the audio probe tests");
        }
        finally { Restore(); }
    }

    void CaptureAndFreeze()
    {
        soundscape = FindObjectOfType<ReefSoundscape>();
        game = FindObjectOfType<RegrowthGame>();
        if (soundscape == null || !soundscape.isActiveAndEnabled || game == null || game.actor == null)
            throw new InvalidOperationException("Active ReefSoundscape, RegrowthGame and actor are required.");
        view = game.gameCamera != null ? game.gameCamera : Camera.main;
        if (view == null || soundscape.ambience == null || soundscape.shallowMusic == null || soundscape.deepMusic == null)
            throw new InvalidOperationException("Camera and all three audio sources must be assigned.");
        originalPlayer = soundscape.player;
        cameraPosition = view.transform.position;
        cameraRotation = view.transform.rotation;
        cameraSize = view.orthographicSize;
        actorPosition = game.actor.position;
        gameEnabled = game.enabled;
        originalTimeScale = Time.timeScale;
        foreach (var enemy in FindObjectsOfType<RegrowthEnemy>())
            if (enemy.isActiveAndEnabled) enemies.Add(new EnemyState { enemy = enemy, enabled = enemy.enabled });
        snapshotTaken = true;
        Time.timeScale = 0f;
        game.enabled = false;
        foreach (var state in enemies) state.enemy.enabled = false;
        var target = new GameObject("Temporary audio position probe");
        target.hideFlags = HideFlags.HideAndDontSave;
        probe = target.transform;
        probe.position = actorPosition;
        soundscape.player = probe;
        report.AppendLine("Snapshot: enemy controllers=" + enemies.Count + "; original timeScale=" + originalTimeScale +
            "; listener volume=" + AudioListener.volume + "; Editor mute=" + EditorUtility.audioMasterMute +
            "; listener pause=" + AudioListener.pause + "; fade seconds=" + soundscape.crossfadeSeconds);
        Check(soundscape.ambience != soundscape.shallowMusic && soundscape.ambience != soundscape.deepMusic &&
            soundscape.shallowMusic != soundscape.deepMusic, "Three independent ambience/shallow/deep audio sources");
        for (int i = 0; i <= 4; i++)
        {
            soundscape.GetMusicGains(i * .25f, out float shallow, out float deep);
            bool finite = !float.IsNaN(shallow) && !float.IsInfinity(shallow) && !float.IsNaN(deep) && !float.IsInfinity(deep);
            Check(finite && shallow >= 0f && deep >= 0f, "Finite nonnegative fade gains at blend " + i * .25f);
            if (soundscape.shallowVolume > 0f && soundscape.deepVolume > 0f)
                Check(Mathf.Abs(Mathf.Pow(shallow / soundscape.shallowVolume, 2f) +
                    Mathf.Pow(deep / soundscape.deepVolume, 2f) - 1f) < .001f,
                    "Equal-power fade at blend " + i * .25f);
        }
    }

    void CheckSources(string label)
    {
        foreach (var source in new[] { soundscape.ambience, soundscape.shallowMusic, soundscape.deepMusic })
            Check(source != null && source.isActiveAndEnabled && source.clip != null && source.loop &&
                source.isPlaying && Mathf.Abs(source.spatialBlend) < .0001f && !source.mute,
                label + ": looping 2D source is playing: " + (source != null ? source.name : "missing"));
        Check(soundscape.ambience.volume > 0f && Mathf.Abs(soundscape.ambience.volume - soundscape.ambienceVolume) < .01f,
            label + ": global ambience retains its nonzero bed level");
    }

    bool ClipsReady()
    {
        foreach (var source in new[] { soundscape.ambience, soundscape.shallowMusic, soundscape.deepMusic })
            if (source == null || source.clip == null || source.clip.loadState != AudioDataLoadState.Loaded || !source.isPlaying) return false;
        return true;
    }

    void Sample(AudioStats stats)
    {
        soundscape.ambience.GetOutputData(sourceBuffer, 0);
        soundscape.shallowMusic.GetOutputData(shallowBuffer, 0);
        soundscape.deepMusic.GetOutputData(deepBuffer, 0);
        AudioListener.GetOutputData(listenerBuffer, 0);
        stats.blocks++;
        stats.values += sourceBuffer.Length;
        for (int i = 0; i < sourceBuffer.Length; i++)
        {
            stats.sourceSquares += (double)sourceBuffer[i] * sourceBuffer[i];
            stats.listenerSquares += (double)listenerBuffer[i] * listenerBuffer[i];
            stats.shallowSquares += (double)shallowBuffer[i] * shallowBuffer[i];
            stats.deepSquares += (double)deepBuffer[i] * deepBuffer[i];
            stats.sourcePeak = Mathf.Max(stats.sourcePeak, Mathf.Abs(sourceBuffer[i]));
            stats.listenerPeak = Mathf.Max(stats.listenerPeak, Mathf.Abs(listenerBuffer[i]));
            stats.shallowPeak = Mathf.Max(stats.shallowPeak, Mathf.Abs(shallowBuffer[i]));
            stats.deepPeak = Mathf.Max(stats.deepPeak, Mathf.Abs(deepBuffer[i]));
        }
    }

    void Check(bool passed, string message)
    {
        checks++;
        if (passed) report.AppendLine("PASS " + message); else Fail(message);
    }
    void Fail(string message) { failures++; report.AppendLine("FAIL " + message); }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            Fail("Unity " + type + ": " + message + "\n" + stack);
    }

    void Restore()
    {
        if (!snapshotTaken) return;
        try
        {
            if (soundscape != null) soundscape.player = originalPlayer;
            if (view != null) { view.transform.SetPositionAndRotation(cameraPosition, cameraRotation); view.orthographicSize = cameraSize; }
            if (game != null) game.enabled = gameEnabled;
            foreach (var state in enemies) if (state.enemy != null) state.enemy.enabled = state.enabled;
        }
        finally
        {
            Time.timeScale = originalTimeScale;
            snapshotTaken = false;
            if (probe != null) DestroyImmediate(probe.gameObject);
            probe = null;
        }
    }

    void WatchForInterruption()
    {
        if (completed) return;
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || EditorApplication.timeSinceStartup - wallStarted > 120)
            Abort("Playback stopped/paused or the 120-second watchdog expired.");
    }
    void BeforeReload() { if (!completed) Abort("Assembly reload interrupted the live audio validation."); }
    void Abort(string message)
    {
        Fail(message);
        StopAllCoroutines();
        Complete();
    }
    void Complete()
    {
        if (completed) return;
        completed = true;
        try { Restore(); } catch (Exception error) { Fail("State restoration error: " + error); }
        Application.logMessageReceived -= OnLog;
        EditorApplication.update -= WatchForInterruption;
        AssemblyReloadEvents.beforeAssemblyReload -= BeforeReload;
        ReefAudioValidation.Running = false;
        if (reloadLocked) { reloadLocked = false; EditorApplication.UnlockReloadAssemblies(); }
        if (pointsCompleted != 6) Fail("Only " + pointsCompleted + " of 6 location probes completed.");
        report.AppendLine("Checks=" + checks + "; failures=" + failures + "; audio-output skips=" + audioSkips);
        report.AppendLine(failures == 0 ? "PASS: audio routing/depth coverage checks completed." : "FAIL: see the recorded checks/errors above.");
        if (audioSkips > 0) report.AppendLine("Measured audibility was SKIPPED at muted points; PASS does not claim those points were heard.");
        report.AppendLine("Player reference, camera pose/size, controller enabled flags and original Time.timeScale restored. PlayerPrefs and user volume/mute settings were not changed by the validator.");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, report.ToString());
        Debug.Log("Reef audio coverage " + (failures == 0 ? "PASS" : "FAIL") + "; report: " + Output);
        if (!hostDestroyed && gameObject != null) Destroy(gameObject);
    }
    void OnDestroy()
    {
        hostDestroyed = true;
        if (!completed) { Fail("Validation host was destroyed before completion."); Complete(); }
    }
}
#endif
