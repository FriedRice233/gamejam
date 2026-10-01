#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class RegrowthPrismSharkSetup
{
    public const string Output = "ArtDirection/elite-prism-shark-v01/";
    public const string Graphics = "Assets/Graphics/RegrowthMonsters/PrismShark/";
    public const string ArtPath = "Assets/Regrowth/MonsterArt/PrismShark.asset";

    [MenuItem("Tools/Codex/Prism Shark/Install")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode to install the elite.");
        var game = Object.FindObjectOfType<RegrowthGame>();
        if (game == null || game.gameObject.scene.path != "Assets/Scenes/Level.unity") throw new InvalidOperationException("Open the Level scene first.");
        Directory.CreateDirectory(Output + "integration-before");
        if (!File.Exists(Output + "integration-before/Level.unity")) File.Copy(game.gameObject.scene.path, Output + "integration-before/Level.unity");
        string tuningPath = AssetDatabase.GetAssetPath(game.tuning);
        if (!File.Exists(Output + "integration-before/LevelTuning.asset")) File.Copy(tuningPath, Output + "integration-before/LevelTuning.asset");
        var report = new StringBuilder("Prism shark installation - " + DateTime.UtcNow.ToString("o") + "\n");
        var existing = game.enemyArt.Take(7).ToArray();
        Sprite[] poses = Pack(report);
        var art = AssetDatabase.LoadAssetAtPath<RegrowthEnemyArt>(ArtPath);
        if (art == null) { art = ScriptableObject.CreateInstance<RegrowthEnemyArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
        art.poses = poses; art.worldSize = 4.4f; art.facesLeft = true; art.nativeWidth = 128;
        art.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Regrowth/MonsterArt/NativePixels.mat");
        if (art.material == null) throw new InvalidOperationException("Missing shared native pixel material.");
        art.bodySize = new Vector2(.62f, .30f); art.bodyOffset = new Vector2(-.105f, -.135f);
        art.mouthOffset = new Vector2(-.38f, -.13f);
        EditorUtility.SetDirty(art);
        Array.Resize(ref game.enemyArt, Mathf.Max(8, game.enemyArt.Length));
        Array.Resize(ref game.fishSprites, Mathf.Max(8, game.fishSprites.Length));
        game.enemyArt[RegrowthPrismShark.Kind] = art; game.fishSprites[RegrowthPrismShark.Kind] = poses[0];
        game.prismElitePosition = FindSpawn(game);
        EditorUtility.SetDirty(game.tuning); EditorUtility.SetDirty(game);
        if (!existing.SequenceEqual(game.enemyArt.Take(7))) throw new InvalidOperationException("Existing monster bindings changed.");
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        if (!EditorSceneManager.SaveScene(game.gameObject.scene)) throw new IOException("Could not save the Level scene.");
        report.AppendLine("Existing seven monster bindings preserved. Kind 7 added as the third elite; kind 6 remains the whale boss.");
        report.AppendLine("Deep spawn: " + game.prismElitePosition + "; health=" + game.tuning.prismEliteHealth + "; damage=" + game.tuning.prismEliteDamage);
        report.AppendLine("Player artwork, background and camera unchanged.");
        File.WriteAllText(Output + "installation.txt", report.ToString());
        ValidateAssets();
    }

    static Vector2 FindSpawn(RegrowthGame game)
    {
        Physics2D.SyncTransforms();
        Vector2 preferred = new Vector2(42, -28);
        var candidates = new System.Collections.Generic.List<Vector2> { preferred };
        if (game.deepSpawnPoints != null) candidates.AddRange(game.deepSpawnPoints);
        for (float y = game.deepBoundaryY - 4; y > game.world.yMin + 3; y -= 2)
            for (float x = game.world.xMin + 3; x < game.world.xMax - 3; x += 2) candidates.Add(new Vector2(x, y));
        foreach (Vector2 point in candidates.OrderBy(p => Vector2.SqrMagnitude(p - preferred)))
        {
            if (!game.world.Contains(point) || point.y >= game.deepBoundaryY - 2 || point.y <= game.world.yMin + 2) continue;
            if (Vector2.Distance(point, game.chargeElitePosition) < 10 || Vector2.Distance(point, game.slowElitePosition) < 10 || Vector2.Distance(point, game.bossPosition) < 12) continue;
            if (Physics2D.OverlapBox(point, new Vector2(5.6f, 3.2f), 0, game.terrainLayers) != null) continue;
            return point;
        }
        throw new InvalidOperationException("No clear deep-water encounter pocket for the new elite.");
    }

    static Sprite[] Pack(StringBuilder report)
    {
        var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!source.LoadImage(File.ReadAllBytes(Output + "production-poses.png"))) throw new IOException("Cannot load the generated poses.");
            if (source.width % 2 != 0 || source.height % 2 != 0) throw new InvalidOperationException("The production sheet must have equal 2x2 cells.");
            int width = source.width / 2, height = source.height / 2;
            Color32[] all = source.GetPixels32();
            // The eye is a stable anatomical anchor even when the jaw/fins move.
            // Values are measured from the generated sheet, in top-down cell UVs.
            Vector2[] eye = { new Vector2(.178f,.652f), new Vector2(.177f,.652f), new Vector2(.178f,.620f), new Vector2(.177f,.660f) };
            var frames = new Color32[4][]; var anchors = new Vector2Int[4];
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            for (int pose = 0; pose < 4; pose++)
            {
                anchors[pose] = new Vector2Int(Mathf.RoundToInt(eye[pose].x * width), Mathf.RoundToInt((1 - eye[pose].y) * height));
                frames[pose] = new Color32[width * height];
                int ox = (pose % 2) * width, oy = (1 - pose / 2) * height, opaque = 0;
                for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                {
                    Color32 p = all[(oy + y) * source.width + ox + x];
                    frames[pose][y * width + x] = p;
                    if (p.a < 128) continue;
                    opaque++; minX = Math.Min(minX, x - anchors[pose].x); minY = Math.Min(minY, y - anchors[pose].y);
                    maxX = Math.Max(maxX, x - anchors[pose].x); maxY = Math.Max(maxY, y - anchors[pose].y);
                }
                if (opaque < width * height * .1f || opaque > width * height * .75f) throw new InvalidOperationException("Pose " + pose + " has no clean transparent silhouette.");
                report.AppendLine("Pose " + pose + ": opaque=" + opaque + ", eye=" + anchors[pose]);
            }
            const int targetWidth = 128, targetHeight = 96, padding = 3;
            float scale = Mathf.Min((targetWidth - padding * 2f) / (maxX - minX + 1), (targetHeight - padding * 2f) / (maxY - minY + 1));
            Vector2 center = new Vector2((minX + maxX) * .5f, (minY + maxY) * .5f);
            Directory.CreateDirectory(Graphics); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var poses = new Sprite[4];
            for (int pose = 0; pose < 4; pose++)
            {
                var pixels = new Color32[targetWidth * targetHeight];
                for (int y = 0; y < targetHeight; y++) for (int x = 0; x < targetWidth; x++)
                {
                    int sx = Mathf.RoundToInt(anchors[pose].x + center.x + (x - (targetWidth - 1) * .5f) / scale);
                    int sy = Mathf.RoundToInt(anchors[pose].y + center.y + (y - (targetHeight - 1) * .5f) / scale);
                    if (sx < 0 || sx >= width || sy < 0 || sy >= height) continue;
                    Color32 color = frames[pose][sy * width + sx];
                    if (color.a < 128) continue;
                    color.a = 255; pixels[y * targetWidth + x] = color;
                }
                string path = Graphics + "PrismShark-" + pose + ".png";
                var texture = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
                try { texture.SetPixels32(pixels); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG()); }
                finally { Object.DestroyImmediate(texture); }
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 32; importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed; importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true; importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.npotScale = TextureImporterNPOTScale.None; importer.wrapMode = TextureWrapMode.Clamp; importer.isReadable = true;
                var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteAlignment = (int)SpriteAlignment.Center;
                importer.SetTextureSettings(settings); importer.SaveAndReimport();
                poses[pose] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            report.AppendLine("Packed four aligned 128x96 RGBA poses, nearest sampling, 32 PPU, binary alpha.");
            return poses;
        }
        finally { Object.DestroyImmediate(source); }
    }

    [MenuItem("Tools/Codex/Prism Shark/Validate Assets")]
    public static void ValidateAssets()
    {
        var game = Object.FindObjectOfType<RegrowthGame>();
        var art = AssetDatabase.LoadAssetAtPath<RegrowthEnemyArt>(ArtPath);
        if (art == null || !art.IsComplete || game == null || !game.PrismSharkEnabled || game.EliteTotal != 3) throw new InvalidOperationException("The prism elite binding is incomplete.");
        if (game.enemyArt[7] != art || game.fishSprites[7] != art.poses[0]) throw new InvalidOperationException("Wrong kind-7 art binding.");
        foreach (var sprite in art.poses)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sprite));
            if (sprite.rect.size != new Vector2(128,96) || importer.filterMode != FilterMode.Point || importer.mipmapEnabled ||
                importer.textureCompression != TextureImporterCompression.Uncompressed) throw new InvalidOperationException("Incorrect native pixel import.");
        }
        if (!game.world.Contains(game.prismElitePosition) || game.prismElitePosition.y >= game.deepBoundaryY ||
            Physics2D.OverlapBox(game.prismElitePosition, new Vector2(3.2f,1.5f), 0, game.terrainLayers) != null)
            throw new InvalidOperationException("The prism shark spawn is obstructed or outside deep water.");
        File.WriteAllText(Output + "asset-validation.txt", "PASS: four native pixel poses, alpha, exact bindings, third elite count and clear deep-water spawn.\n");
    }
}
#endif
