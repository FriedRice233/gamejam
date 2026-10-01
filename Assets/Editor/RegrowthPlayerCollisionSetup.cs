#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class RegrowthPlayerCollisionSetup
{
    const string ScenePath = "Assets/Scenes/Level.unity";
    const string Output = "ArtDirection/player-collision-v01/";
    const float Tolerance = .004f;

    [MenuItem("Tools/Codex/Player Collision/Install Adjustable Circle")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Install the player circle in edit mode so its size is saved in the scene.");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            throw new InvalidOperationException("Open the existing Level scene before installing the player circle.");
        RegrowthGame game = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<RegrowthGame>(true)).Single();
        if (game.actor == null) throw new InvalidOperationException("The Level protagonist is missing.");

        CircleCollider2D circle = game.EnsurePlayerCollider();
        EditorUtility.SetDirty(circle);
        EditorUtility.SetDirty(game);
        EditorUtility.SetDirty(game.actor.gameObject);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save the Level protagonist collider.");
        Selection.activeGameObject = game.actor.gameObject;
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "installation.txt",
            "Adjustable protagonist circle installed - " + DateTime.UtcNow.ToString("o") + "\n" +
            "Scene: " + scene.path + "\nActor: " + game.actor.name + "\n" +
            "Component: CircleCollider2D\nRadius: " + circle.radius.ToString("R") +
            "\nOffset: " + circle.offset.ToString("R") + "\n" +
            "Existing authored Radius and Offset are retained on repeated installation and at startup.\n" +
            "Movement and enemy contact share this circle. Solid terrain is handled by swept movement.\n" +
            "Select Octopus in edit mode and adjust Circle Collider 2D > Radius or Edit Collider to save a size change.\n");
        Debug.Log("PLAYER_COLLISION_INSTALL_OK");
    }

    [MenuItem("Tools/Codex/Player Collision/Verify Live Circle And Wall Movement")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Start the existing Level game before verifying player collision.");
        var report = new StringBuilder("Adjustable player circle and wall movement validation - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        RegrowthGame live = Object.FindObjectOfType<RegrowthGame>();
        if (live == null || live.actor == null)
            throw new InvalidOperationException("The running Level protagonist is missing.");
        var before = new LiveSnapshot(live);
        var objects = new List<GameObject>();
        float previousTimeScale = Time.timeScale;
        try
        {
            CircleCollider2D[] liveCircles = live.actor.GetComponents<CircleCollider2D>()
                .Where(shape => shape.enabled).ToArray();
            Check(liveCircles.Length == 1 && live.BodyCollider == liveCircles.FirstOrDefault(),
                "The running Octopus has exactly one enabled CircleCollider2D used for enemy contact", report, failures);
            Check(live.actor.GetComponents<Collider2D>().All(shape => !shape.enabled || shape is CircleCollider2D),
                "No enabled legacy fish, polygon, box or capsule shape remains on the player root", report, failures);
            if (liveCircles.Length == 1)
            {
                report.AppendLine("LIVE: radius=" + liveCircles[0].radius.ToString("R") +
                    ", offset=" + liveCircles[0].offset.ToString("R") + ", scale=" + live.actor.lossyScale.ToString("R"));
                Check(liveCircles[0].radius > 0 && liveCircles[0].isTrigger,
                    "The player circle has a positive editable radius and leaves terrain blocking to swept movement", report, failures);
            }

            // An inactive game component never runs Awake or spawns enemies.
            // Its separate active actor exercises the production MoveActor method
            // in the current physics scene, well outside the live reef.
            Vector2 origin = new Vector2(-5000, -5000);
            var fixtureGameObject = NewObject("Player collision validation game", objects);
            fixtureGameObject.SetActive(false);
            RegrowthGame game = fixtureGameObject.AddComponent<RegrowthGame>();
            var actor = NewObject("Player collision validation actor", objects);
            actor.transform.position = origin;
            actor.AddComponent<SpriteRenderer>();
            CircleCollider2D circle = actor.AddComponent<CircleCollider2D>();
            circle.radius = .42f;
            circle.isTrigger = true;
            game.actor = actor.transform;
            game.world = new Rect(origin.x - 10, origin.y - 10, 20, 20);
            game.terrainLayers = 1 << 31;
            BoxCollider2D wall = Box("Player collision validation thin wall", origin + Vector2.right * 2,
                new Vector2(.1f, 30), 31, false, objects);

            circle.radius = .63f;
            circle.offset = new Vector2(.13f, -.17f);
            CircleCollider2D first = game.EnsurePlayerCollider();
            CircleCollider2D second = game.EnsurePlayerCollider();
            Check(first == circle && second == circle && game.BodyCollider == circle &&
                Mathf.Abs(circle.radius - .63f) < .00001f && circle.offset == new Vector2(.13f, -.17f) &&
                actor.GetComponents<CircleCollider2D>().Length == 1,
                "Repeated initialization retains authored Radius and Offset without adding duplicate circles", report, failures);
            var legacy = actor.AddComponent<CapsuleCollider2D>();
            game.EnsurePlayerCollider();
            Check(legacy == null || !legacy.enabled,
                "A leftover legacy root capsule is removed or immediately disabled", report, failures);

            Reset(game, circle, origin);
            for (int step = 0; step < 40; step++) game.MoveActor(new Vector2(.1f, .12f));
            Vector2 slideEnd = (Vector2)actor.transform.position - origin;
            Check(slideEnd.y > 4.5f && slideEnd.x > 1.4f && Clear(circle, wall),
                "Repeated diagonal swimming slides up a wall instead of sticking or entering it", report, failures);
            report.AppendLine("DIAGONAL: " + slideEnd.ToString("R"));

            Reset(game, circle, origin);
            game.MoveActor(Vector2.right * 12);
            float defaultStop = actor.transform.position.x - origin.x;
            Check(defaultStop > 1.4f && defaultStop + circle.radius <= 1.95f + Tolerance && Clear(circle, wall),
                "A fast 12-unit dash is stopped by a thin wall without tunnelling", report, failures);
            Vector2 retreatStart = actor.transform.position;
            game.MoveActor(Vector2.left);
            Check(actor.transform.position.x < retreatStart.x - .95f && Clear(circle, wall),
                "The protagonist can immediately retreat after contacting a wall", report, failures);

            Reset(game, circle, origin);
            circle.radius = .8f;
            game.MoveActor(Vector2.right * 4);
            float largeStop = actor.transform.position.x - origin.x;
            Check(defaultStop - largeStop > .3f && Clear(circle, wall) && largeStop + .8f <= 1.95f + Tolerance,
                "Changing CircleCollider2D Radius changes actual wall clearance", report, failures);

            Reset(game, circle, origin);
            actor.transform.localScale = Vector3.one * 1.52f;
            game.MoveActor(Vector2.right * 4);
            float scaledStop = actor.transform.position.x - origin.x;
            Check(defaultStop - scaledStop > .15f && Clear(circle, wall) &&
                scaledStop + .42f * 1.52f <= 1.95f + Tolerance,
                "Eight-arm body scale 1.52 also scales the wall collision radius", report, failures);

            Reset(game, circle, origin);
            circle.offset = new Vector2(.35f, .2f);
            game.MoveActor(Vector2.right * 4);
            float offsetStop = actor.transform.position.x - origin.x;
            Check(defaultStop - offsetStop > .3f && Clear(circle, wall) &&
                offsetStop + .35f + .42f <= 1.95f + Tolerance,
                "An edited CircleCollider2D Offset is used for wall collision", report, failures);

            Reset(game, circle, origin);
            game.MoveActor(Vector2.right * 4);
            float beforeGrowth = actor.transform.position.x;
            circle.radius = .9f;
            Physics2D.SyncTransforms();
            Check(circle.Distance(wall).isOverlapped,
                "The growth fixture starts with a genuinely overlapping enlarged player circle", report, failures);
            game.MoveActor(Vector2.zero);
            Check(actor.transform.position.x < beforeGrowth - .25f && Clear(circle, wall),
                "Increasing radius while touching terrain recovers from overlap even without movement input", report, failures);
            Vector2 recovered = actor.transform.position;
            game.MoveActor(Vector2.left * .5f);
            Check(actor.transform.position.x < recovered.x - .45f && Clear(circle, wall),
                "The recovered larger circle can swim freely away from the wall", report, failures);

            Reset(game, circle, origin);
            BoxCollider2D corner = Box("Player collision validation corner", origin + Vector2.up * 2,
                new Vector2(30, .1f), 31, false, objects);
            game.MoveActor(new Vector2(12, 12));
            Vector2 cornerEnd = (Vector2)actor.transform.position - origin;
            Check(cornerEnd.x > 1 && cornerEnd.y > 1 && Clear(circle, wall) && Clear(circle, corner) &&
                cornerEnd.x + circle.radius <= 1.95f + Tolerance &&
                cornerEnd.y + circle.radius <= 1.95f + Tolerance,
                "A diagonal dash into two meeting walls stops safely at the corner", report, failures);
            corner.enabled = false;
            wall.enabled = false;

            Reset(game, circle, origin);
            circle.radius = .7f;
            circle.offset = new Vector2(.3f, -.2f);
            actor.transform.localScale = Vector3.one * 1.52f;
            game.MoveActor(new Vector2(30, 30));
            Physics2D.SyncTransforms();
            Bounds boundary = circle.bounds;
            Check(boundary.max.x <= game.world.xMax + Tolerance && boundary.max.y <= game.world.yMax + Tolerance &&
                game.world.xMax - boundary.max.x < .12f && game.world.yMax - boundary.max.y < .12f,
                "World edges contain the complete circle with edited Radius, Offset and body scale", report, failures);
            game.MoveActor(new Vector2(-60, -60));
            Physics2D.SyncTransforms();
            boundary = circle.bounds;
            Check(boundary.min.x >= game.world.xMin - Tolerance && boundary.min.y >= game.world.yMin - Tolerance &&
                boundary.min.x - game.world.xMin < .12f && boundary.min.y - game.world.yMin < .12f,
                "Opposite world edges also use circle size instead of the old fixed margin", report, failures);

            Reset(game, circle, origin);
            Box("Player collision validation trigger", origin + Vector2.right,
                new Vector2(.1f, 10), 31, true, objects);
            Box("Player collision validation other layer", origin + Vector2.right * 2,
                new Vector2(.1f, 10), 30, false, objects);
            game.MoveActor(Vector2.right * 4);
            Check(Mathf.Abs(actor.transform.position.x - origin.x - 4) < Tolerance,
                "Terrain triggers and solid shapes outside terrainLayers do not block swimming", report, failures);

            Reset(game, circle, origin);
            Vector3 beforeZero = actor.transform.position;
            game.MoveActor(Vector2.zero);
            Check(Finite(actor.transform.position) && actor.transform.position == beforeZero,
                "Zero displacement stays finite and preserves a clear player position", report, failures);
        }
        catch (Exception error)
        {
            failures.Add(error.ToString());
            report.AppendLine("FAIL: " + error);
        }
        finally
        {
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            Time.timeScale = previousTimeScale;
            Physics2D.SyncTransforms();
            Check(before.Unchanged(live),
                "Validation leaves the live actor, authored collider, current body reference and game time unchanged", report, failures);
            Directory.CreateDirectory(Output);
            report.AppendLine("RESULT: " + (failures.Count == 0 ? "PASS" : "FAIL") + "; failures=" + failures.Count);
            File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures.Count > 0)
            throw new InvalidOperationException("Player collision validation failed: " + string.Join("; ", failures));
        Debug.Log("PLAYER_COLLISION_VALIDATION_OK");
    }

    static void Reset(RegrowthGame game, CircleCollider2D circle, Vector2 position)
    {
        game.actor.localScale = Vector3.one;
        game.actor.rotation = Quaternion.identity;
        game.actor.position = position;
        circle.radius = .42f;
        circle.offset = Vector2.zero;
        circle.enabled = true;
        Physics2D.SyncTransforms();
    }

    static GameObject NewObject(string name, List<GameObject> objects)
    {
        var item = new GameObject(name);
        item.hideFlags = HideFlags.DontSave;
        objects.Add(item);
        return item;
    }

    static BoxCollider2D Box(string name, Vector2 position, Vector2 size, int layer, bool trigger,
        List<GameObject> objects)
    {
        GameObject item = NewObject(name, objects);
        item.layer = layer;
        item.transform.position = position;
        BoxCollider2D shape = item.AddComponent<BoxCollider2D>();
        shape.size = size;
        shape.isTrigger = trigger;
        Physics2D.SyncTransforms();
        return shape;
    }

    static bool Clear(Collider2D first, Collider2D second)
    {
        Physics2D.SyncTransforms();
        ColliderDistance2D distance = first.Distance(second);
        return distance.isValid && distance.distance >= -Tolerance;
    }

    static bool Finite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }

    static void Check(bool valid, string label, StringBuilder report, List<string> failures)
    {
        report.AppendLine((valid ? "PASS: " : "FAIL: ") + label);
        if (!valid) failures.Add(label);
    }

    sealed class LiveSnapshot
    {
        readonly Transform actor;
        readonly Vector3 position;
        readonly Vector3 scale;
        readonly Quaternion rotation;
        readonly Collider2D body;
        readonly Collider2D[] colliders;
        readonly bool[] enabled;
        readonly bool[] trigger;
        readonly Vector2[] offsets;
        readonly float[] radii;
        readonly float timeScale;

        public LiveSnapshot(RegrowthGame game)
        {
            actor = game.actor;
            position = actor.position;
            scale = actor.localScale;
            rotation = actor.rotation;
            body = game.BodyCollider;
            colliders = actor.GetComponents<Collider2D>();
            enabled = colliders.Select(shape => shape.enabled).ToArray();
            trigger = colliders.Select(shape => shape.isTrigger).ToArray();
            offsets = colliders.Select(shape => shape.offset).ToArray();
            radii = colliders.Select(shape => shape is CircleCollider2D ? ((CircleCollider2D)shape).radius : 0).ToArray();
            timeScale = Time.timeScale;
        }

        public bool Unchanged(RegrowthGame game)
        {
            if (game == null || game.actor != actor || game.BodyCollider != body || actor.position != position ||
                actor.localScale != scale || actor.rotation != rotation || Time.timeScale != timeScale ||
                !actor.GetComponents<Collider2D>().SequenceEqual(colliders)) return false;
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null || colliders[i].enabled != enabled[i] || colliders[i].isTrigger != trigger[i] ||
                    colliders[i].offset != offsets[i]) return false;
                var circle = colliders[i] as CircleCollider2D;
                if (circle != null && circle.radius != radii[i]) return false;
            }
            return true;
        }
    }
}
#endif
