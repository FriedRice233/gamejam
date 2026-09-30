using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// One-time art migration and validation; never included in a player build.
public static class SelectedSpriteInstaller
{
    private const string ArtRoot = "ArtDirection/selected-sprites-v02/";
    private const string MelvinPrefab = "Assets/Prefabs/Melvin.prefab";
    [Serializable] private class Manifest { public Atlas[] atlases; }
    [Serializable] private class Atlas { public string name, source, destination; public float pixelsPerUnit; public Frame[] frames; }
    [Serializable] private class Frame { public string name; public int x, y, width, height; public float pivotX, pivotY; }
    private static readonly List<string> Changed = new List<string>();
    private static readonly List<string> Report = new List<string>();
    private static string Full(string path) { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", path)); }
    private static void Backup(string path)
    {
        foreach (string item in new[] { path, path + ".meta" })
        {
            if (!File.Exists(Full(item))) continue;
            string backup = Full(ArtRoot + "originals/" + item);
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            if (!File.Exists(backup)) File.Copy(Full(item), backup);
            if (!Changed.Contains(item)) Changed.Add(item);
        }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static Sprite[] Sprites(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
            .OrderBy(s => int.Parse(s.name.Substring(s.name.LastIndexOf('_') + 1))).ToArray();
    }
    private static string Identity(Sprite sprite)
    {
        string guid; long id;
        Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out guid, out id), "Missing sprite identity.");
        return guid + ":" + id;
    }
    private static string Number(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }

    [MenuItem("Tools/Codex/Install Selected Fish Art")]
    public static void Install()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop play mode before replacing art.");
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            Require(!UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty, "Save scene changes before replacing art.");
        Changed.Clear(); Report.Clear();
        Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Full(ArtRoot + "import-manifest.json")));
        try
        {
            foreach (Atlas atlas in manifest.atlases)
            {
                Require(File.Exists(Full(atlas.source)), "Missing source: " + atlas.source);
                if (atlas.name == "Crab") InstallCrab(atlas);
                else ReplaceAtlas(atlas);
            }
            ConnectMelvin();
            AssetDatabase.SaveAssets();
            Validate();
            Report.Add("Installed UTC: " + DateTime.UtcNow.ToString("o"));
            File.WriteAllLines(Full(ArtRoot + "installation-report.txt"), Report);
            File.WriteAllLines(Full(ArtRoot + "changed-original-files.txt"), Changed);
            Debug.Log("Selected fish art installed. Validation report: " + Full(ArtRoot + "installation-report.txt"));
        }
        catch
        {
            foreach (string path in Changed) File.Copy(Full(ArtRoot + "originals/" + path), Full(path), true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            throw;
        }
    }

    private static void ReplaceAtlas(Atlas atlas)
    {
        var identities = Sprites(atlas.destination).ToDictionary(s => s.name, Identity);
        Require(identities.Count == atlas.frames.Length, "Frame count mismatch: " + atlas.name);
        Backup(atlas.destination);
        string meta = File.ReadAllText(Full(atlas.destination + ".meta"));
        foreach (Frame frame in atlas.frames)
        {
            string pattern = @"(      name: " + Regex.Escape(frame.name) + @"\r?\n      rect:\r?\n        serializedVersion: 2\r?\n)" +
                @"        x: [^\r\n]*\r?\n        y: [^\r\n]*\r?\n        width: [^\r\n]*\r?\n        height: [^\r\n]*\r?\n      alignment: [^\r\n]*\r?\n      pivot: [^\r\n]*";
            var regex = new Regex(pattern);
            Require(regex.Matches(meta).Count == 1, "Cannot find unique slice: " + frame.name);
            meta = regex.Replace(meta, m => m.Groups[1].Value +
                "        x: " + frame.x + "\n        y: " + frame.y + "\n        width: " + frame.width +
                "\n        height: " + frame.height + "\n      alignment: 9\n      pivot: {x: " + Number(frame.pivotX) + ", y: " + Number(frame.pivotY) + "}");
        }
        meta = Regex.Replace(meta, @"  spritePixelsToUnits: [^\r\n]*", "  spritePixelsToUnits: " + Number(atlas.pixelsPerUnit));
        File.Copy(Full(atlas.source), Full(atlas.destination), true);
        File.WriteAllText(Full(atlas.destination + ".meta"), meta);
        AssetDatabase.ImportAsset(atlas.destination, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        Sprite[] updated = Sprites(atlas.destination);
        Require(updated.Length == identities.Count, "Import lost frames: " + atlas.name);
        foreach (Sprite sprite in updated) Require(identities[sprite.name] == Identity(sprite), "Sprite reference changed: " + sprite.name);
        Report.Add(atlas.name + ": " + updated.Length + " sprites; all original GUID/fileID references preserved.");
    }

    public static void UpdateCrabArt()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop play mode before updating crab art.");
        Changed.Clear(); Report.Clear();
        Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Full("ArtDirection/selected-sprites-v03/import-manifest.json")));
        Require(manifest.atlases.Length == 1 && manifest.atlases[0].name == "Crab", "Expected the new crab atlas only.");
        ReplaceAtlas(manifest.atlases[0]);
        AssetDatabase.SaveAssets();
        File.WriteAllLines(Full("ArtDirection/selected-sprites-v03/crab-import-report.txt"), Report);
    }

    private static void SetFrames(AnimationClip clip, Sprite[] sprites, float fps, bool loop)
    {
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        var keys = new ObjectReferenceKeyframe[sprites.Length + (loop && sprites.Length > 1 ? 1 : 0)];
        for (int i = 0; i < keys.Length; i++) keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = sprites[i % sprites.Length] };
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        clip.frameRate = fps;
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        settings.startTime = 0;
        settings.stopTime = sprites.Length / fps;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
    }

    private static void ConnectMelvin()
    {
        Sprite[] sprites = Sprites("Assets/Graphics/Whole/Melvin Orange.png");
        string[] normal = { "Right", "Left", "RightUp", "LeftUp", "RightDown", "LeftDown" };
        string[] bites = { "Bite Right", "BiteLeft", "BiteRightUp", "BiteLeftUp", "BiteRightDown", "BiteLeftDown" };
        for (int row = 0; row < 6; row++)
        {
            string path = "Assets/Animations/Melvin/Face/" + normal[row] + ".anim";
            Backup(path);
            SetFrames(AssetDatabase.LoadAssetAtPath<AnimationClip>(path), sprites.Skip(row * 6).Take(5).ToArray(), 6, true);
            path = "Assets/Animations/Melvin/Face/Bite/" + bites[row] + ".anim";
            Backup(path);
            SetFrames(AssetDatabase.LoadAssetAtPath<AnimationClip>(path), new[] { sprites[row * 6 + 5] }, 6, true);
        }
        Backup(MelvinPrefab);
        GameObject prefab = PrefabUtility.LoadPrefabContents(MelvinPrefab);
        try
        {
            var head = prefab.transform.Find("Melvin Head").GetComponent<SpriteRenderer>();
            var tail = prefab.transform.Find("Melvin Tail").GetComponent<SpriteRenderer>();
            head.sprite = sprites[0];
            tail.enabled = false; // New head frames contain the entire fish. Keep both Animator references alive.
            Require(head.GetComponent<Animator>().enabled && tail.GetComponent<Animator>().enabled, "Melvin animators must stay enabled.");
            PrefabUtility.SaveAsPrefabAsset(prefab, MelvinPrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
        Report.Add("Melvin: 6 swim + 6 bite clips connected to full-body frames; existing controllers/gameplay retained.");
    }

    private static void InstallCrab(Atlas atlas)
    {
        File.Copy(Full(atlas.source), Full(atlas.destination), true);
        AssetDatabase.ImportAsset(atlas.destination, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(atlas.destination);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.spritePixelsPerUnit = atlas.pixelsPerUnit;
        importer.spritesheet = atlas.frames.Select(f => new SpriteMetaData { name = f.name, rect = new Rect(f.x, f.y, f.width, f.height), alignment = 9, pivot = new Vector2(f.pivotX, f.pivotY) }).ToArray();
        importer.SaveAndReimport();
        Sprite[] sprites = Sprites(atlas.destination);
        Require(sprites.Length == 30, "Crab must contain 30 frames.");
        const string folder = "Assets/Animations/Crab";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Animations", "Crab");
        string controllerPath = folder + "/Crab.controller";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        string[] names = { "Idle", "Walk Left", "Walk Right", "Claw Attack", "Turn Left", "Turn Right" };
        for (int row = 0; row < 6; row++)
        {
            string path = folder + "/" + names[row] + ".anim";
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) { clip = new AnimationClip { name = names[row] }; AssetDatabase.CreateAsset(clip, path); }
            SetFrames(clip, sprites.Skip(row * 5).Take(5).ToArray(), 6, row != 3);
            var machine = controller.layers[0].stateMachine;
            AnimatorState state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == names[row]);
            if (state == null) state = machine.AddState(names[row]);
            state.motion = clip;
            if (row == 0) machine.defaultState = state;
        }
        var crab = new GameObject("Crab Art Preview");
        try
        {
            crab.AddComponent<SpriteRenderer>().sprite = sprites[0];
            crab.AddComponent<Animator>().runtimeAnimatorController = controller;
            PrefabUtility.SaveAsPrefabAsset(crab, "Assets/Prefabs/Crab Art Preview.prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(crab); }
        Report.Add("Crab: 30 sprites, 6 preview clips and standalone art prefab; no existing fish replaced.");
    }

    [MenuItem("Tools/Codex/Validate Selected Fish Art")]
    public static void Validate()
    {
        int clips = 0, keys = 0;
        foreach (string folder in new[] { "Assets/Animations/Melvin/Face", "Assets/Animations/Phillip", "Assets/Animations/Crab" })
        foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, binding))
            {
                Require(key.value is Sprite, "Missing sprite in " + path);
                keys++;
            }
            clips++;
        }
        Require(clips == 24, "Expected 24 selected animation clips, got " + clips);
        GameObject melvin = AssetDatabase.LoadAssetAtPath<GameObject>(MelvinPrefab);
        Require(melvin.transform.Find("Melvin Head").GetComponent<SpriteRenderer>().sprite != null, "Missing Melvin sprite.");
        Require(!melvin.transform.Find("Melvin Tail").GetComponent<SpriteRenderer>().enabled, "Duplicate Melvin tail renderer.");
        GameObject phillip = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Phillip.prefab");
        Require(phillip.GetComponentsInChildren<SpriteRenderer>(true).Any(r => r.sprite != null), "Missing Phillip sprite.");
        Report.Add("Validation: " + clips + " animation clips, " + keys + " non-null sprite keyframes; prefab sprite references valid.");
        Debug.Log("Selected fish art validated: " + clips + " clips, " + keys + " sprite keyframes; prefab references valid.");
    }

    [MenuItem("Tools/Codex/Restore Original Selected Fish Art")]
    public static void Restore()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop play mode before restoring art.");
        foreach (string path in File.ReadAllLines(Full(ArtRoot + "changed-original-files.txt")))
            File.Copy(Full(ArtRoot + "originals/" + path), Full(path), true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("Original Melvin and Phillip art and animation restored. New crab preview assets retained.");
    }
}
