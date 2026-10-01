#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

// Build the native mixer through Unity's editor-only authoring API. Runtime
// sources use the saved AudioMixerGroup; no reflection is used in a build.
public static class RegrowthAudioMixSetup
{
    public const string AssetPath = "Assets/Resources/RegrowthSkillMix.mixer";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Dictionary<string, float> Values = new Dictionary<string, float> {
        { "threshold", -6f }, { "ratio", 100f }, { "attack", 0f },
        { "release", 75f }, { "makeupgain", 0f }
    };

    [MenuItem("Tools/Codex/Audio/Install Native Skill Mix")]
    static void InstallFromMenu() { Install(); }

    public static AudioMixerGroup Install()
    {
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AssetPath);
        if (mixer == null)
        {
            var controller = FindType("AudioMixerController");
            mixer = (AudioMixer)controller.GetMethod("CreateMixerControllerAtPath", Flags)
                .Invoke(null, new object[] { AssetPath });
        }
        var master = (AudioMixerGroup)Get(mixer, "masterGroup");
        var effects = (Array)Get(master, "effects");
        Object compressor = null;
        foreach (Object effect in effects)
            if ((string)Get(effect, "effectName") == "Compressor") compressor = effect;
        if (compressor == null)
        {
            var type = FindType("AudioMixerEffectController");
            compressor = (Object)Activator.CreateInstance(type, Flags, null, new object[] { "Compressor" }, null);
            Invoke(compressor, "PreallocateGUIDs");
            AssetDatabase.AddObjectToAsset(compressor, mixer);
            Invoke(master, "InsertEffect", compressor, effects.Length);
        }
        Set(compressor, "bypass", false);
        Set(compressor, "enableWetMix", false);
        var definitions = Definitions();
        var snapshots = (Array)Get(mixer, "snapshots");
        var editMode = mixer.GetType().GetProperty("enableEditModeInPlay", Flags);
        if (editMode != null && editMode.CanWrite) editMode.SetValue(mixer, true, null);
        if (snapshots.Length != 0) Set(mixer, "TargetSnapshot", snapshots.GetValue(0));
        foreach (Object snapshot in snapshots)
        {
            foreach (var definition in definitions)
            {
                string name = (string)Field(definition, "name");
                float desired;
                if (!Values.TryGetValue(Normalize(name), out desired)) continue;
                float minimum = Convert.ToSingle(Field(definition, "minRange"));
                float maximum = Convert.ToSingle(Field(definition, "maxRange"));
                float value = Math.Max(minimum, Math.Min(maximum, desired));
                Invoke(compressor, "SetValueForParameter", mixer, snapshot, name, value);
                // Direct snapshot authoring persists defaults even when the
                // effect's convenience setter ignores edits during Play Mode.
                var parameter = Invoke(compressor, "GetGUIDForParameter", name);
                Invoke(snapshot, "SetValue", parameter, value);
            }
            EditorUtility.SetDirty(snapshot);
        }
        ExposeParameters(mixer, compressor, definitions);
        EditorUtility.SetDirty(master); EditorUtility.SetDirty(compressor); EditorUtility.SetDirty(mixer);
        AssetDatabase.SaveAssets();
        ApplyRuntimeValues(mixer, definitions);
        WriteInspection();

        foreach (var audio in Object.FindObjectsOfType<RegrowthPlayerAudio>()) audio.EnsureReady();
        Verify();
        return master;
    }

    [MenuItem("Tools/Codex/Audio/Verify Native Skill Mix")]
    public static void Verify()
    {
        // Preserve useful diagnostics before a configuration assertion fails.
        WriteInspection();
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AssetPath);
        if (mixer == null) throw new InvalidOperationException("Native skill mixer asset has not been installed.");
        var master = (AudioMixerGroup)Get(mixer, "masterGroup");
        Object compressor = null;
        foreach (Object effect in (Array)Get(master, "effects"))
            if ((string)Get(effect, "effectName") == "Compressor") compressor = effect;
        if (compressor == null || (bool)Get(compressor, "bypass") || (bool)Get(compressor, "enableWetMix"))
            throw new InvalidOperationException("Native compressor must be present, enabled and fully wet.");
        var snapshot = Get(mixer, "TargetSnapshot");
        int configured = 0;
        foreach (var definition in Definitions())
        {
            string name = (string)Field(definition, "name");
            float desired;
            if (!Values.TryGetValue(Normalize(name), out desired)) continue;
            float minimum = Convert.ToSingle(Field(definition, "minRange"));
            float maximum = Convert.ToSingle(Field(definition, "maxRange"));
            float expected = Math.Max(minimum, Math.Min(maximum, desired));
            var guid = Invoke(compressor, "GetGUIDForParameter", name);
            object[] args = { guid, 0f };
            bool stored = (bool)snapshot.GetType().GetMethod("GetValue", Flags).Invoke(snapshot, args);
            float actual = Convert.ToSingle(args[1]);
            float runtime;
            bool exposed = mixer.GetFloat(ParameterName(Normalize(name)), out runtime);
            bool runtimeValid = !EditorApplication.isPlaying || (exposed && Math.Abs(runtime - expected) <= .001f);
            if (!stored || Math.Abs(actual - expected) > .001f || !runtimeValid)
                throw new InvalidOperationException("Native compressor setting differs: " + name + " stored=" + actual + "; runtime=" + runtime);
            configured++;
        }
        if (configured < 4) throw new InvalidOperationException("Native compressor parameter definitions are incomplete.");
        Debug.Log("Native skill mixer configured; " + configured + " compressor parameters verified.");
    }

    public static string Inspect()
    {
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AssetPath);
        var result = new StringBuilder("Native skill audio mixer / " + DateTime.UtcNow.ToString("o") + "\n" + AssetPath + "\n");
        if (mixer == null) return result.AppendLine("MISSING").ToString();
        var master = (AudioMixerGroup)Get(mixer, "masterGroup");
        var snapshot = Get(mixer, "TargetSnapshot");
        result.AppendLine("TargetSnapshot=" + snapshot + "; startSnapshot=" + mixer.FindSnapshot("Snapshot"));
        foreach (Object effect in (Array)Get(master, "effects"))
        {
            string effectName = (string)Get(effect, "effectName");
            result.AppendLine("Effect: " + effectName);
            if (effectName != "Compressor") continue;
            result.AppendLine("bypass=" + Get(effect, "bypass") + "; parallel wet mix=" + Get(effect, "enableWetMix"));
            foreach (var definition in Definitions())
            {
                string name = (string)Field(definition, "name");
                result.AppendLine(name + " = " + Invoke(effect, "GetValueForParameter", mixer, snapshot, name) +
                    " [" + Field(definition, "minRange") + ", " + Field(definition, "maxRange") +
                    "] default=" + Field(definition, "defaultValue"));
                float runtime;
                bool exposed = mixer.GetFloat(ParameterName(Normalize(name)), out runtime);
                result.AppendLine("  exposed runtime " + ParameterName(Normalize(name)) + " = " + runtime + "; present=" + exposed);
                var guid = Invoke(effect, "GetGUIDForParameter", name);
                foreach (Object stored in (Array)Get(mixer, "snapshots"))
                {
                    object[] args = { guid, 0f };
                    bool has = (bool)stored.GetType().GetMethod("GetValue", Flags).Invoke(stored, args);
                    result.AppendLine("  stored " + stored.name + " = " + args[1] + "; present=" + has);
                }
            }
        }
        result.AppendLine("Controller members containing Edit/Play:");
        foreach (var member in mixer.GetType().GetMembers(Flags))
            if (member.Name.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                member.Name.IndexOf("play", StringComparison.OrdinalIgnoreCase) >= 0)
                result.AppendLine("  " + member.MemberType + " " + member.Name);
        return result.ToString();
    }

    static void WriteInspection()
    {
        var folder = Path.Combine(Directory.GetCurrentDirectory(), "ArtDirection/combat-audio-v02");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "native-mixer-config.txt"), Inspect(), new UTF8Encoding(false));
    }

    static void ExposeParameters(AudioMixer mixer, Object effect, Array definitions)
    {
        var previous = (Array)Get(mixer, "exposedParameters");
        var element = previous.GetType().GetElementType();
        var entries = new List<object>();
        foreach (var entry in previous)
            if (!((string)Field(entry, "name")).StartsWith("Regrowth", StringComparison.Ordinal)) entries.Add(entry);
        foreach (var definition in definitions)
        {
            string name = (string)Field(definition, "name");
            string normalized = Normalize(name);
            if (!Values.ContainsKey(normalized)) continue;
            var entry = Activator.CreateInstance(element);
            element.GetField("name", Flags).SetValue(entry, ParameterName(normalized));
            element.GetField("guid", Flags).SetValue(entry, Invoke(effect, "GetGUIDForParameter", name));
            entries.Add(entry);
        }
        var replacement = Array.CreateInstance(element, entries.Count);
        for (int i = 0; i < entries.Count; i++) replacement.SetValue(entries[i], i);
        Set(mixer, "exposedParameters", replacement);
    }

    static void ApplyRuntimeValues(AudioMixer mixer, Array definitions)
    {
        if (!EditorApplication.isPlaying) return;
        foreach (var definition in definitions)
        {
            string normalized = Normalize((string)Field(definition, "name"));
            float desired;
            if (!Values.TryGetValue(normalized, out desired)) continue;
            float minimum = Convert.ToSingle(Field(definition, "minRange"));
            float maximum = Convert.ToSingle(Field(definition, "maxRange"));
            if (!mixer.SetFloat(ParameterName(normalized), Math.Max(minimum, Math.Min(maximum, desired))))
                throw new InvalidOperationException("Unable to set exposed native compressor parameter: " + normalized);
        }
    }

    static string ParameterName(string normalized)
    {
        switch (normalized)
        {
            case "threshold": return "RegrowthThreshold";
            case "attack": return "RegrowthAttack";
            case "release": return "RegrowthRelease";
            case "makeupgain": return "RegrowthMakeupGain";
            case "ratio": return "RegrowthRatio";
            default: return "Regrowth" + normalized;
        }
    }

    static Array Definitions()
    { return (Array)FindType("MixerEffectDefinitions").GetMethod("GetEffectParameters", Flags).Invoke(null, new object[] { "Compressor" }); }
    static string Normalize(string name)
    { return Regex.Replace(name, "[^a-zA-Z0-9]", "").ToLowerInvariant(); }
    static object Field(object value, string name)
    { return value.GetType().GetField(name, Flags).GetValue(value); }
    static object Get(object value, string name)
    { return value.GetType().GetProperty(name, Flags).GetValue(value, null); }
    static void Set(object value, string name, object setting)
    { value.GetType().GetProperty(name, Flags).SetValue(value, setting, null); }
    static object Invoke(object value, string name, params object[] arguments)
    { return value.GetType().GetMethod(name, Flags).Invoke(value, arguments); }
    static Type FindType(string shortName)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!assembly.GetName().Name.StartsWith("UnityEditor", StringComparison.Ordinal)) continue;
            var found = assembly.GetType("UnityEditor.Audio." + shortName) ?? assembly.GetType("UnityEditor." + shortName);
            if (found != null) return found;
        }
        throw new InvalidOperationException("Unity editor audio API type not available: " + shortName);
    }
}
#endif
