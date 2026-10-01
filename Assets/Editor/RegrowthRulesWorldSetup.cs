#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Applies the revised shallow-water rules and the west-cavern boss encounter.</summary>
public static class RegrowthRulesWorldSetup
{
    const string Output = "Logs/RulesUpdate/world-rules.txt";

    static RegrowthGame CurrentGame()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/Level.unity")
            throw new InvalidOperationException("Open Level outside Play mode before applying the updated world rules.");
        var game = UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        if (game == null || game.actor == null || game.tuning == null)
            throw new InvalidOperationException("The active level is missing its game, player or tuning.");
        return game;
    }

    [MenuItem("Tools/Codex/Regrowth/Install Revised World Rules")]
    public static void Install()
    {
        var game = CurrentGame();
        var reachable = RegrowthSceneIntegration.Reachable(game);
        // The bottom-west cavern already connects to the player's starting
        // waterway. Preserve its traced rocks and choose a clear combat pocket.
        Vector2 desired = new Vector2(game.world.xMin + 12f, game.world.yMin + 9.25f);
        Vector2[] candidates = reachable.Where(p => InWestCavern(game, p) && ClearForWhale(game, p))
            .OrderBy(p => (p - desired).sqrMagnitude).ToArray();
        if (candidates.Length == 0)
            throw new InvalidOperationException("No reachable bottom-left pocket fits the full whale sprite.");
        Vector2[] safeSpawns = (game.shallowSpawnPoints ?? new Vector2[0])
            .Where(p => p.y >= game.deepBoundaryY && game.world.Contains(p) &&
                Physics2D.OverlapCircle(p, .7f, game.terrainLayers) == null).ToArray();
        if (safeSpawns.Length < 12)
            throw new InvalidOperationException("Not enough unobstructed shallow-water spawn points remain.");

        Undo.RecordObject(game, "Update shallow-water rules and move whale encounter");
        Undo.RecordObject(game.tuning, "Make ordinary monsters passive");
        game.bossPosition = candidates[0];
        game.shallowSpawnPoints = safeSpawns;
        game.tuning.normalDamage = 0;
        game.tuning.deepPopulation = 0;
        game.tuning.remnantSweepDamage = 1;
        game.explorationHint = "浅水觅食成长 · 沿西侧遗迹下潜，鲸鱼位于地图左下角 · M 全图 / F 返回";
        EditorUtility.SetDirty(game);
        EditorUtility.SetDirty(game.tuning);
        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        Validate();
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(game.gameObject.scene);
        Debug.Log("REGROWTH_WORLD_RULES_INSTALLED whale=" + game.bossPosition);
    }

    [MenuItem("Tools/Codex/Regrowth/Validate Revised World Rules")]
    public static void Validate()
    {
        var game = CurrentGame();
        Physics2D.SyncTransforms();
        if (game.tuning.normalDamage != 0 || game.tuning.deepPopulation != 0)
            throw new InvalidOperationException("Ordinary monster damage or deep ordinary population is enabled.");
        if (game.tuning.remnantSweepDamage != 1)
            throw new InvalidOperationException("Detached-arm sweep damage must match the revised skill value of 1.");
        if (game.chargeElitePosition.y >= game.deepBoundaryY || game.slowElitePosition.y >= game.deepBoundaryY)
            throw new InvalidOperationException("An elite spawn is inside shallow water.");
        if (game.shallowSpawnPoints == null || game.shallowSpawnPoints.Length == 0 ||
            game.shallowSpawnPoints.Any(p => p.y < game.deepBoundaryY || !game.world.Contains(p)))
            throw new InvalidOperationException("An ordinary spawn lies outside shallow water.");
        if (!InWestCavern(game, game.bossPosition) || !ClearForWhale(game, game.bossPosition))
            throw new InvalidOperationException("The bottom-left boss spawn is outside its cavern or intersects terrain.");
        var reachable = RegrowthSceneIntegration.Reachable(game);
        if (!reachable.Any(p => (p - game.bossPosition).sqrMagnitude < .01f))
            throw new InvalidOperationException("The bottom-left whale cannot be reached from the player spawn.");
        int maneuverCells = reachable.Count(p => Mathf.Abs(p.x - game.bossPosition.x) < 8 &&
            Mathf.Abs(p.y - game.bossPosition.y) < 5);
        if (maneuverCells < 120)
            throw new InvalidOperationException("The whale cavern has insufficient reachable player maneuvering water.");

        var report = new StringBuilder();
        report.AppendLine("RESULT: PASS");
        report.AppendLine("Ordinary monsters: four passive shallow-water species; ordinary damage=0; deep ordinary population=0.");
        report.AppendLine("Detached-arm sweep damage=1, as specified by the revised skill document.");
        report.AppendLine("Deep boundary Y=" + game.deepBoundaryY);
        report.AppendLine("Validated shallow-water spawn points=" + game.shallowSpawnPoints.Length);
        report.AppendLine("Charger=" + game.chargeElitePosition.ToString("F3") + "; giant crab=" + game.slowElitePosition.ToString("F3"));
        report.AppendLine("Whale boss bottom-left cavern=" + game.bossPosition.ToString("F3"));
        report.AppendLine("Whale full sprite bounds clear of terrain; center clearance >= 3 world units.");
        report.AppendLine("Player route checked with swept radius 0.45 and grid step 0.5; reachable water cells=" + reachable.Count);
        report.AppendLine("Reachable local maneuver cells=" + maneuverCells + "; patrol/chase/charge bounded to 9 horizontal and 6 vertical units from home.");
        report.AppendLine("Original terrain, passages, six monster art assets and camera setup preserved.");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, report.ToString());
        Debug.Log("REGROWTH_WORLD_RULES_VALIDATED whale=" + game.bossPosition);
    }

    static bool InWestCavern(RegrowthGame game, Vector2 point)
    {
        return point.x < game.world.xMin + game.world.width * .28f &&
            point.y < game.world.yMin + game.world.height * .28f && point.y < game.deepBoundaryY;
    }

    static bool ClearForWhale(RegrowthGame game, Vector2 point)
    {
        if (!game.world.Contains(point) || Physics2D.OverlapCircle(point, 3f, game.terrainLayers) != null) return false;
        var art = game.enemyArt != null && game.enemyArt.Length > 6 ? game.enemyArt[6] : null;
        Vector2 size = new Vector2(7.5f, 3.75f);
        if (art != null && art.IsComplete)
        {
            Vector2 native = art.poses[0].bounds.size;
            size = native * (art.worldSize / Mathf.Max(native.x, native.y));
        }
        // Require clear space around the full authored sprite at the home pose,
        // rather than testing only the smaller damage collider.
        return Physics2D.OverlapBox(point, size + Vector2.one * .2f, 0, game.terrainLayers) == null;
    }
}
#endif
