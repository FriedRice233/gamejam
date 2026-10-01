#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ReefAudioSetup
{
    public const string Output = "Logs/AudioCoverage/";
    public const string AmbientPath = "Assets/Audio/UserSelected/Playback/Global Underwater.wav";
    public const string ShallowPath = "Assets/Audio/UserSelected/Playback/Shallow Water.wav";
    public const string DeepPath = "Assets/Audio/UserSelected/Playback/Deep Water.wav";
    public const string CombatFolder = "Assets/Resources/RegrowthAudio/";
    public const string DashPath = CombatFolder + "ability-dash.wav";
    public const string EatPath = "Assets/Sounds/Chomp.mp3";
    // Keep the old diagnostics entry point; this clip is now food only.
    public const string HitPath = EatPath;
    [Serializable] public class SourceInfo
    {
        public string path, clip, loadState;
        public Vector3 position;
        public bool active, enabled, playing, mute, loop, playOnAwake;
        public float volume, spatialBlend, minDistance, maxDistance, time, duration, rms;
    }
    [Serializable] public class AuditReport
    {
        public string scene, utc;
        public bool playing, listenerPaused, editorMuted;
        public float listenerVolume;
        public string[] listeners;
        public SourceInfo[] sources;
    }
    public static string PathOf(Transform t)
    {
        return t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;
    }
    public static T[] Components<T>() where T : Component
    {
        return SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
    }
    public static float Rms(AudioSource source)
    {
        if (!Application.isPlaying || !source.isPlaying) return 0;
        var data = new float[2048];
        source.GetOutputData(data, 0);
        double sum = 0;
        foreach (float sample in data) sum += sample * sample;
        return (float)Math.Sqrt(sum / data.Length);
    }
    [MenuItem("Tools/Codex/Audio/Inspect Scene Audio")]
    public static void Inspect()
    {
        var report = new AuditReport
        {
            scene = SceneManager.GetActiveScene().path,
            utc = DateTime.UtcNow.ToString("o"), playing = Application.isPlaying,
            listenerVolume = AudioListener.volume, listenerPaused = AudioListener.pause,
            editorMuted = EditorUtility.audioMasterMute,
            listeners = Components<AudioListener>().Select(a => PathOf(a.transform) +
                " | enabled=" + a.enabled + " | active=" + a.gameObject.activeInHierarchy).ToArray(),
            sources = Components<AudioSource>().Select(a => new SourceInfo
            {
                path = PathOf(a.transform), clip = a.clip == null ? "none" : a.clip.name,
                loadState = a.clip == null ? "none" : a.clip.loadState.ToString(),
                position = a.transform.position, active = a.gameObject.activeInHierarchy,
                enabled = a.enabled, playing = a.isPlaying, mute = a.mute,
                loop = a.loop, playOnAwake = a.playOnAwake, volume = a.volume,
                spatialBlend = a.spatialBlend, minDistance = a.minDistance,
                maxDistance = a.maxDistance, time = a.time,
                duration = a.clip == null ? 0 : a.clip.length, rms = Rms(a)
            }).ToArray()
        };
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + (Application.isPlaying ? "live-audit.json" : "edit-audit.json"),
            JsonUtility.ToJson(report, true));
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static AudioClip StreamingClip(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        Require(importer != null, "Missing audio asset: " + path);
        var settings = importer.defaultSampleSettings;
        if (settings.loadType != AudioClipLoadType.Streaming || importer.preloadAudioData || !importer.loadInBackground ||
            settings.sampleRateSetting != AudioSampleRateSetting.OverrideSampleRate || settings.sampleRateOverride != 48000)
        {
            Directory.CreateDirectory(Output + "before");
            string backup = Output + "before/" + Path.GetFileName(path) + ".meta";
            if (!File.Exists(backup)) File.Copy(path + ".meta", backup);
            settings.loadType = AudioClipLoadType.Streaming;
            settings.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            settings.sampleRateOverride = 48000;
            importer.defaultSampleSettings = settings;
            importer.preloadAudioData = false;
            importer.loadInBackground = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    static AudioSource ChildSource(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null) return existing.GetComponent<AudioSource>() ?? existing.gameObject.AddComponent<AudioSource>();
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.AddComponent<AudioSource>();
    }

    static AudioClip SkillClip(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        Require(importer != null, "Missing skill audio asset: " + path);
        var settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        settings.compressionFormat = AudioCompressionFormat.PCM;
        importer.defaultSampleSettings = settings;
        importer.preloadAudioData = true;
        importer.loadInBackground = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    [MenuItem("Tools/Codex/Audio/Install Combat Sounds")]
    public static void InstallCombat()
    {
        string[] clips = { "melee-swing", "ability-sweep", "ability-dash", "ability-ink",
            "ability-camouflage", "ability-saliva", "ability-barrier" };
        foreach (string clip in clips) SkillClip(CombatFolder + clip + ".wav");
        var game = Components<RegrowthGame>().Single(g => g.gameObject.activeInHierarchy);
        var audio = game.playerAudio != null ? game.playerAudio : game.actor.GetComponent<RegrowthPlayerAudio>();
        Require(audio != null, "The playable character needs its audio controller.");
        audio.meleeSwingClip = AssetDatabase.LoadAssetAtPath<AudioClip>(CombatFolder + "melee-swing.wav");
        audio.EnsureReady();
        // Resources also initializes old scenes and player builds. Existing
        // listener, music and assigned source levels remain user controlled.
        Require(audio.meleeSwingClip != null && RegrowthAbilities.ActiveCandidates.All(id => audio.ClipForAbility(id) != null),
            "All attack and active ability clips must import successfully.");
        if (audio.hitSource != null) audio.hitSource.gameObject.name = "Fish feeding sound";
        game.playerAudio = audio;
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.SetDirty(audio); EditorUtility.SetDirty(game);
            EditorUtility.SetDirty(audio.swingSource); EditorUtility.SetDirty(audio.skillSource);
            if (audio.dashSource != null) EditorUtility.SetDirty(audio.dashSource);
            if (audio.hitSource != null) EditorUtility.SetDirty(audio.hitSource);
            var scene = game.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }
    }

    static void Configure(AudioSource source, AudioClip clip, float volume, int priority)
    {
        source.enabled = true;
        source.clip = clip;
        source.playOnAwake = false;
        source.loop = true;
        source.mute = false;
        source.spatialBlend = 0f;
        source.spatialize = false;
        source.dopplerLevel = 0f;
        source.panStereo = 0f;
        source.pitch = 1f;
        source.volume = volume;
        source.priority = priority;
        source.reverbZoneMix = 0f;
        source.ignoreListenerVolume = false;
        source.ignoreListenerPause = false;
        EditorUtility.SetDirty(source);
    }

    [MenuItem("Tools/Codex/Audio/Install Reef Soundscape")]
    public static void Install()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play mode before installing scene audio.");
        var scene = SceneManager.GetActiveScene();
        Require(scene.path == "Assets/Scenes/Level.unity", "Open the current Level scene.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            Require(!SceneManager.GetSceneAt(i).isDirty, "Save pending scene edits before installing audio.");
        var game = Components<RegrowthGame>().Single(g => g.gameObject.activeInHierarchy);
        Require(game.actor != null, "The soundscape needs the current playable character.");
        var music = Components<AudioSource>().Single(a => a.gameObject.name == "Music" && a.gameObject.activeInHierarchy);
        Directory.CreateDirectory(Output + "before");
        if (!File.Exists(Output + "before/Level.unity")) File.Copy(scene.path, Output + "before/Level.unity");
        AudioClip ambient = StreamingClip(AmbientPath), shallow = StreamingClip(ShallowPath), deep = StreamingClip(DeepPath);
        Require(ambient != null && shallow != null && deep != null, "Soundscape clips must all import successfully.");
        var soundscape = music.GetComponent<ReefSoundscape>() ?? music.gameObject.AddComponent<ReefSoundscape>();
        soundscape.player = game.actor;
        soundscape.shallowEdgeY = game.deepBoundaryY + 6f;
        soundscape.deepEdgeY = game.deepBoundaryY - 6f;
        // Playback copies are calibrated in loudness; source recordings remain
        // unchanged. Regional tracks now have the same audible reference level.
        soundscape.ambienceVolume = .70f;
        soundscape.shallowVolume = .75f;
        soundscape.deepVolume = .75f;
        soundscape.ambience = ChildSource(music.transform, "Water ambience - entire reef");
        soundscape.shallowMusic = music;
        soundscape.deepMusic = ChildSource(music.transform, "Deep water music");
        Configure(soundscape.ambience, ambient, soundscape.ambienceVolume, 16);
        Configure(music, shallow, soundscape.shallowVolume, 32);
        Configure(soundscape.deepMusic, deep, 0f, 32);
        var playerAudio = game.actor.GetComponent<RegrowthPlayerAudio>() ?? game.actor.gameObject.AddComponent<RegrowthPlayerAudio>();
        playerAudio.dashSource = ChildSource(game.actor, "Jet dash sound");
        Configure(playerAudio.dashSource, SkillClip(DashPath), .60f, 24);
        playerAudio.dashSource.loop = false;
        playerAudio.hitSource = playerAudio.hitSource != null ? playerAudio.hitSource : ChildSource(game.actor, "Fish feeding sound");
        playerAudio.hitSource.gameObject.name = "Fish feeding sound";
        Configure(playerAudio.hitSource, SkillClip(HitPath), .65f, 20);
        playerAudio.hitSource.loop = false;
        playerAudio.soundscape = soundscape;
        game.playerAudio = playerAudio;
        EditorUtility.SetDirty(playerAudio.dashSource);
        EditorUtility.SetDirty(playerAudio.hitSource);
        EditorUtility.SetDirty(playerAudio);
        EditorUtility.SetDirty(game);
        var oldStarter = music.GetComponent<MusicPlayer>();
        if (oldStarter != null) { oldStarter.enabled = false; EditorUtility.SetDirty(oldStarter); }
        EditorUtility.SetDirty(soundscape);
        InstallCombat();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Verify();
        Inspect();
    }

    [MenuItem("Tools/Codex/Audio/Verify Soundscape Coverage")]
    public static void Verify()
    {
        var report = new System.Collections.Generic.List<string>();
        var soundscape = Components<ReefSoundscape>().Single(s => s.gameObject.activeInHierarchy);
        Require(soundscape.enabled && soundscape.player != null, "Soundscape/player link is missing.");
        Require(soundscape.shallowEdgeY > soundscape.deepEdgeY && soundscape.crossfadeSeconds >= .1f, "Invalid depth transition.");
        var sources = new[] { soundscape.ambience, soundscape.shallowMusic, soundscape.deepMusic };
        Require(sources.All(s => s != null) && sources.Distinct().Count() == 3, "Expected three distinct audio layers.");
        Require(sources.All(s => s.gameObject.scene == soundscape.gameObject.scene), "Audio must belong to the current scene.");
        string[] expectedPaths = { AmbientPath, ShallowPath, DeepPath };
        for (int i = 0; i < sources.Length; i++)
            Require(AssetDatabase.GetAssetPath(sources[i].clip) == expectedPaths[i], "Incorrect supplied clip assignment: " + sources[i].name);
        var oldStarter = soundscape.GetComponent<MusicPlayer>();
        Require(oldStarter == null || !oldStarter.enabled, "The old music starter must not compete with the soundscape.");
        Require(Components<AudioListener>().Count(l => l.enabled && l.gameObject.activeInHierarchy) == 1, "Expected exactly one active listener.");
        foreach (var source in sources)
        {
            Require(source.enabled && source.gameObject.activeInHierarchy && source.clip != null && source.loop &&
                !source.mute && source.spatialBlend == 0f && !source.ignoreListenerVolume && !source.ignoreListenerPause,
                "Missing full-map coverage or listener controls: " + source.name);
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(source.clip)) as AudioImporter;
            Require(importer != null && importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming &&
                !importer.preloadAudioData && importer.loadInBackground, "Long audio must stream: " + source.name);
            report.Add("PASS: " + PathOf(source.transform) + " | clip=" + source.clip.name + " | 2D loop, streaming");
        }
        Require(soundscape.ambienceVolume >= .05f, "Full-map ambience floor is inaudible.");
        int samples = 0;
        for (float x = -20f; x <= 84.5f; x += 2f)
        for (float y = -44.75f; y <= 14.0625f; y += 2f)
        {
            float depth = soundscape.EvaluateDepth(y);
            soundscape.GetMusicGains(depth, out float shallow, out float deep);
            Require(shallow >= 0 && deep >= 0 && shallow + deep >= .2f && shallow <= 1 && deep <= 1 &&
                soundscape.ambienceVolume <= 1, "Music gap or invalid source gain at " + new Vector2(x, y));
            samples++;
        }
        report.Add("PASS: " + samples + " full-map positions retain an ambience floor and continuous music gain.");
        report.Add("PASS: one listener; music blends follow the character rather than camera position.");
        report.Add("PASS: all audio layers belong to this scene; the old music starter is disabled.");
        report.Add("RESULT: PASS");
        Directory.CreateDirectory(Output);
        File.WriteAllLines(Output + "coverage-validation.txt", report);
    }
}
#endif
