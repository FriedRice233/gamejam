using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum RegrowthLanguage { English = 0, Chinese = 1 }

// Translation keys are presentation data. Ability IDs and combat state remain
// independent of the selected language, including during a running game.
public static class RegrowthLocalization
{
    public const string PreferenceKey = "Regrowth.Language";
    [Serializable] public class Entry { public string key, en, zh; }
    [Serializable] class Table { public Entry[] entries; }
    static Dictionary<string, Entry> entries;
    static RegrowthLanguage? language;
    static Font font;
    static readonly string[][] names = new string[2][], effects = new string[2][], remnants = new string[2][];
    public static event Action Changed;

    public static RegrowthLanguage Language
    {
        get { if (!language.HasValue) ReloadPreference(); return language.Value; }
    }
    public static bool IsChinese { get { return Language == RegrowthLanguage.Chinese; } }
    public static Font Font
    {
        get
        {
            if (font == null)
            {
                font = Resources.Load<Font>("RegrowthUIFonts/Silkscreen-Regular");
                if (font != null)
                {
                    // Latin always comes from the bundled pixel font, including
                    // Latin inside Chinese labels. Missing glyphs use the same
                    // CJK families as the original bilingual interface.
                    font.fontNames = new[] { "Silkscreen", "Microsoft YaHei", "SimHei", "PingFang SC", "Heiti SC", "Noto Sans CJK SC", "Arial" };
                    UnityEngine.Font.textureRebuilt -= FontTextureRebuilt;
                    UnityEngine.Font.textureRebuilt += FontTextureRebuilt;
                    font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 /.-:()", 16, FontStyle.Normal);
                    FontTextureRebuilt(font);
                }
                else font = UnityEngine.Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Heiti SC", "Noto Sans CJK SC", "Arial" }, 20);
            }
            return font;
        }
    }
    static void FontTextureRebuilt(Font rebuilt)
    {
        if (rebuilt == font && rebuilt.material != null && rebuilt.material.mainTexture != null)
            rebuilt.material.mainTexture.filterMode = FilterMode.Point;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize() { ReloadPreference(); }
    public static void ReloadPreference()
    {
        int saved = PlayerPrefs.GetInt(PreferenceKey, 0);
        language = saved == 1 ? RegrowthLanguage.Chinese : RegrowthLanguage.English;
    }
    public static void SetLanguage(RegrowthLanguage value)
    {
        value = value == RegrowthLanguage.Chinese ? value : RegrowthLanguage.English;
        bool changed = Language != value;
        language = value;
        PlayerPrefs.SetInt(PreferenceKey, (int)value);
        PlayerPrefs.Save();
        if (changed && Changed != null) Changed();
    }
    static void Load()
    {
        if (entries != null) return;
        var asset = Resources.Load<TextAsset>("RegrowthLocalization/Strings");
        if (asset == null) throw new InvalidOperationException("Missing bilingual game text: RegrowthLocalization/Strings");
        var table = JsonUtility.FromJson<Table>(asset.text);
        entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var entry in table.entries) entries.Add(entry.key, entry);
        for (int lang = 0; lang < 2; lang++)
        {
            names[lang] = new string[RegrowthAbilities.Count];
            effects[lang] = new string[RegrowthAbilities.Count];
            remnants[lang] = new string[RegrowthAbilities.Count];
            for (int id = 0; id < RegrowthAbilities.Count; id++)
            {
                names[lang][id] = Value("skill." + id + ".name", lang);
                effects[lang][id] = Value("skill." + id + ".effect", lang);
                remnants[lang][id] = Value("skill." + id + ".remnant", lang);
            }
        }
    }
    static string Value(string key, int lang)
    {
        Entry entry;
        if (!entries.TryGetValue(key, out entry)) throw new KeyNotFoundException("Missing game translation: " + key);
        return lang == 1 ? entry.zh : entry.en;
    }
    public static string Text(string key, params object[] arguments)
    {
        Load();
        string value = Value(key, (int)Language);
        return arguments.Length == 0 ? value : string.Format(CultureInfo.InvariantCulture, value, arguments);
    }
    public static string[] AbilityNames { get { Load(); return names[(int)Language]; } }
    public static string[] AbilityEffects { get { Load(); return effects[(int)Language]; } }
    public static string[] AbilityRemnants { get { Load(); return remnants[(int)Language]; } }
    public static bool Matches(string key,string value)
    {
        Load();Entry entry;
        return entries.TryGetValue(key,out entry)&&(entry.en==value||entry.zh==value);
    }
    public static string AbilityArgument(int id) { return "@ability:" + id; }
    public static object ResolveArgument(string value)
    {
        int id;
        if (value != null && value.StartsWith("@ability:", StringComparison.Ordinal) &&
            int.TryParse(value.Substring(9), out id) && id >= 0 && id < RegrowthAbilities.Count)
            return AbilityNames[id];
        return value;
    }
    public static string EnemyName(int kind) { return Text("enemy." + kind); }
    public static string EnemyState(string state) { return TranslateKnown(state); }
    // Handles live text created before an editor reload and legacy scene labels.
    public static string TranslateKnown(string value)
    {
        Load();
        foreach (var entry in entries.Values)
            if (entry.en == value || entry.zh == value) return IsChinese ? entry.zh : entry.en;
        return value ?? "";
    }
    public static IEnumerable<Entry> AllEntries { get { Load(); return entries.Values; } }
}
