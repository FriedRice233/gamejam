using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Exercises the live player controller against the installed physics geometry.</summary>
public static class ReferenceReefRuntimeValidation
{
    private const string ReportPath = "ArtDirection/reference-reef-v01/runtime-validation.txt";
    private const float PenetrationTolerance = 0.005f;

    [MenuItem("Tools/Codex/Reference Reef/Verify Paused Runtime")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying || !EditorApplication.isPaused)
            throw new InvalidOperationException("Runtime validation requires paused Play Mode.");

        var scene = SceneManager.GetActiveScene();
        var world = UnityEngine.Object.FindObjectsOfType<ReferenceReefWorld>()
            .FirstOrDefault(value => value.gameObject.scene == scene);
        if (world == null || world.playerMovement == null)
            throw new InvalidOperationException("An active reef and assigned player are required.");
        Rigidbody2D body = world.playerMovement.rb2d;
        if (body == null) body = world.playerMovement.GetComponent<Rigidbody2D>();
        if (body == null) throw new InvalidOperationException("Player Rigidbody2D is missing.");
        var shapes = body.GetComponentsInChildren<Collider2D>()
            .Where(value => IsActiveShape(value) && value.attachedRigidbody == body).ToArray();
        if (shapes.Length == 0) throw new InvalidOperationException("Player has no active solid collider.");
        var terrain = UnityEngine.Object.FindObjectsOfType<Collider2D>()
            .Where(value => value.gameObject.scene == scene && IsActiveShape(value) &&
                (world.terrainLayers.value & (1 << value.gameObject.layer)) != 0).ToArray();
        MethodInfo resolve = typeof(ReferenceReefWorld).GetMethod("ResolveMovement", BindingFlags.Instance | BindingFlags.NonPublic);
        if (resolve == null) throw new MissingMethodException("ReferenceReefWorld.ResolveMovement");

        var report = new StringBuilder();
        var failures = new List<string>();
        report.AppendLine("Reference reef runtime validation - " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Scene: " + scene.path + "; runtime seconds=" + Time.time.ToString("F2"));
        report.AppendLine("Player collider shapes=" + shapes.Length + "; actual terrain colliders=" + terrain.Length);
        var state = new SavedState(world, body);
        try
        {
            Physics2D.SyncTransforms();
            AuditSwimmers(world, terrain, report, failures);
            Check(world.playerMovement.isActiveAndEnabled, "Player movement remains enabled", report, failures);

            Vector2 freeStart = Pixel(320, 225);
            Vector2 freeEnd = Pixel(370, 205);
            SetPosition(body, freeStart);
            Check(!HasPenetration(shapes, terrain, out _), "Clear-water starting point is unoccupied", report, failures);
            Vector2 freeActual = Request(world, body, resolve, freeStart, freeEnd, new Vector2(4, 2));
            Check(Vector2.Distance(freeActual, freeEnd) < 0.01f && !HasPenetration(shapes, terrain, out _),
                "Free swimming reaches requested point: " + Format(freeActual), report, failures);
            Check(Vector2.Distance(body.velocity, new Vector2(4, 2)) < 0.01f,
                "Unobstructed movement preserves boost velocity", report, failures);

            Collider2D shelf = terrain.FirstOrDefault(value => value.name == "Shallow west round platform");
            Check(shelf != null, "Actual west shelf fixture exists", report, failures);
            if (shelf != null)
            {
                Vector2 start = Pixel(300, 250);
                Vector2 requested = Pixel(300, 355);
                RaycastHit2D referenceHit = Physics2D.Linecast(start, requested, world.terrainLayers);
                Check(referenceHit.collider == shelf, "Large movement crosses the actual shelf", report, failures);
                SetPosition(body, start);
                Check(!HasPenetration(shapes, terrain, out _), "Shelf approach starts in clear water", report, failures);
                Vector2 actual = Request(world, body, resolve, start, requested, new Vector2(0, -30));
                Bounds bounds = CombinedBounds(shapes);
                Check(actual.y > requested.y + 2f && actual.y < start.y - 0.5f &&
                    bounds.min.y >= shelf.bounds.max.y - 0.12f && !HasPenetration(shapes, terrain, out _),
                    "Large movement cannot tunnel through shelf: requested=" + Format(requested) +
                    "; accepted=" + Format(actual), report, failures);
                Check(body.velocity.y > -1f, "Collision removes inward boost velocity: " + body.velocity, report, failures);

                start = Pixel(285, 250);
                requested = Pixel(318, 324);
                actual = Request(world, body, resolve, start, requested, new Vector2(8, -20));
                Check(actual.x > start.x + 0.7f && actual.y > requested.y + 1f &&
                    !HasPenetration(shapes, terrain, out _),
                    "Diagonal movement slides along the shelf without penetration: " + Format(actual), report, failures);
            }

            VerifyPerimeter(world, body, shapes, terrain, resolve, report, failures);
        }
        catch (Exception exception)
        {
            Exception error = exception is TargetInvocationException && exception.InnerException != null
                ? exception.InnerException : exception;
            failures.Add(error.Message);
            report.AppendLine("FAIL: " + error);
        }
        finally
        {
            foreach (Collider2D collider in terrain)
                if (collider != null) collider.enabled = true;
            state.Restore();
            report.AppendLine("Restored player transform, Rigidbody2D position/velocity/rotation, camera, and private controller state.");
            report.AppendLine("No physics simulation or gameplay frame was advanced by these checks.");
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + failures.Count + " checks)");
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, report.ToString());
        }
        if (failures.Count != 0)
            throw new InvalidOperationException("Reef runtime validation failed: " + string.Join("; ", failures) + ". See " + ReportPath);
        Debug.Log("Reef runtime movement and swimmer validation passed. Report: " + ReportPath);
    }

    private static void VerifyPerimeter(ReferenceReefWorld world, Rigidbody2D body, Collider2D[] shapes,
        Collider2D[] terrain, MethodInfo resolve, StringBuilder report, List<string> failures)
    {
        var boundaries = terrain.Where(value => value is BoxCollider2D && value.name.StartsWith("Boundary - ")).ToArray();
        Check(boundaries.Length == 4, "All four physical perimeter walls exist", report, failures);
        if (boundaries.Length != 4) return;

        // Isolate the existing four walls while paused so interior rock cannot
        // hide a perimeter failure. Every enabled state is restored below.
        foreach (Collider2D collider in terrain)
            if (!boundaries.Contains(collider)) collider.enabled = false;
        Physics2D.SyncTransforms();
        try
        {
            Rect area = world.worldBounds;
            Vector2[] directions = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
            string[] names = { "left", "right", "surface", "seabed" };
            for (int i = 0; i < directions.Length; i++)
            {
                Vector2 start = area.center;
                Vector2 requested = start + directions[i] * (Mathf.Max(area.width, area.height) + 10f);
                RaycastHit2D wall = Physics2D.Linecast(start, requested, world.terrainLayers);
                Check(wall.collider != null && wall.collider.name == "Boundary - " + names[i],
                    "Requested path crosses physical " + names[i] + " wall", report, failures);
                Vector2 accepted = Request(world, body, resolve, start, requested, directions[i] * 40f);
                Bounds bounds = CombinedBounds(shapes);
                bool contained = bounds.min.x >= area.xMin - 0.005f && bounds.max.x <= area.xMax + 0.005f &&
                    bounds.min.y >= area.yMin - 0.005f && bounds.max.y <= area.yMax + 0.005f;
                Check(contained && !HasPenetration(shapes, boundaries, out _),
                    "No tunneling across " + names[i] + " wall: accepted=" + Format(accepted), report, failures);
                Check(Vector2.Dot(body.velocity, directions[i]) <= 0.01f,
                    names[i] + " wall cancels outward boost", report, failures);
                // Repeat from the clamped point; this catches zero-distance edge cases.
                accepted = Request(world, body, resolve, accepted, requested, directions[i] * 40f);
                bounds = CombinedBounds(shapes);
                contained = bounds.min.x >= area.xMin - 0.005f && bounds.max.x <= area.xMax + 0.005f &&
                    bounds.min.y >= area.yMin - 0.005f && bounds.max.y <= area.yMax + 0.005f;
                Check(contained && !HasPenetration(shapes, boundaries, out _),
                    "Repeated outward movement stays inside " + names[i] + " wall", report, failures);
            }
        }
        finally
        {
            foreach (Collider2D collider in terrain) collider.enabled = true;
            Physics2D.SyncTransforms();
        }
    }

    private static void AuditSwimmers(ReferenceReefWorld world, Collider2D[] terrain, StringBuilder report, List<string> failures)
    {
        var swimmers = UnityEngine.Object.FindObjectsOfType<ReferenceReefSwimmer>()
            .Where(value => value.gameObject.scene == world.gameObject.scene).ToArray();
        Check(swimmers.Length > 0, "Active reef swimmers found: " + swimmers.Length, report, failures);
        foreach (ReferenceReefSwimmer swimmer in swimmers)
        {
            var body = swimmer.GetComponent<Rigidbody2D>();
            var fish = swimmer.GetComponent<EatableMovement>();
            if (fish != null && fish.health != null && fish.health.currentHealth <= 0f)
            {
                report.AppendLine("SKIP: " + swimmer.name + " is dead and awaiting existing Destory cleanup; position=" + swimmer.transform.position);
                continue;
            }
            var shapes = swimmer.GetComponentsInChildren<Collider2D>()
                .Where(value => IsActiveShape(value) && value.attachedRigidbody == body).ToArray();
            bool penetrates = HasPenetration(shapes, terrain, out string detail);
            Vector2 location = body != null ? body.position : (Vector2)swimmer.transform.position;
            Check(body != null && body.simulated && shapes.Length > 0 && !penetrates,
                "Swimmer " + swimmer.name + " [sibling " + swimmer.transform.GetSiblingIndex() + "] at " + Format(location) +
                (penetrates ? "; overlap=" + detail : "; clear of terrain"), report, failures);
            Check(fish != null && !fish.enabled, "Legacy roaming disabled for " + swimmer.name, report, failures);
            Check(world.worldBounds.Contains(location), "Swimmer remains inside reef: " + swimmer.name, report, failures);
        }
        report.AppendLine("Swimmer audit samples current paused positions; it does not prove every earlier trajectory was collision-free.");
    }

    private static Vector2 Request(ReferenceReefWorld world, Rigidbody2D body, MethodInfo resolve,
        Vector2 start, Vector2 requested, Vector2 velocity)
    {
        SetPosition(body, start);
        body.velocity = velocity;
        world.ResetSafePosition();
        Vector3 target = body.transform.position;
        target.x = requested.x;
        target.y = requested.y;
        body.transform.position = target;
        resolve.Invoke(world, null);
        Physics2D.SyncTransforms();
        return body.position;
    }

    private static void SetPosition(Rigidbody2D body, Vector2 point)
    {
        Vector3 position = body.transform.position;
        position.x = point.x;
        position.y = point.y;
        body.transform.position = position;
        body.position = point;
        Physics2D.SyncTransforms();
    }

    private static bool HasPenetration(Collider2D[] shapes, Collider2D[] terrain, out string detail)
    {
        foreach (Collider2D shape in shapes)
            foreach (Collider2D rock in terrain)
            {
                if (!IsActiveShape(rock) || !shape.bounds.Intersects(rock.bounds)) continue;
                ColliderDistance2D separation = Physics2D.Distance(shape, rock);
                if (separation.isValid && separation.distance < -PenetrationTolerance)
                {
                    detail = rock.name + " penetration=" + (-separation.distance).ToString("F4");
                    return true;
                }
            }
        detail = "none";
        return false;
    }

    private static Bounds CombinedBounds(Collider2D[] shapes)
    {
        Bounds result = shapes[0].bounds;
        foreach (Collider2D shape in shapes) result.Encapsulate(shape.bounds);
        return result;
    }

    private static bool IsActiveShape(Collider2D shape)
    {
        return shape != null && shape.enabled && shape.gameObject.activeInHierarchy && !shape.isTrigger;
    }

    private static Vector2 Pixel(float x, float y) { return new Vector2((x - 320f) / 16f, (225f - y) / 16f); }
    private static string Format(Vector2 point)
    {
        return point.ToString("F3") + " / pixel(" + (point.x * 16f + 320f).ToString("F1") + "," +
            (225f - point.y * 16f).ToString("F1") + ")";
    }

    private static void Check(bool condition, string description, StringBuilder report, List<string> failures)
    {
        report.AppendLine((condition ? "PASS: " : "FAIL: ") + description);
        if (!condition) failures.Add(description);
    }

    private sealed class SavedState
    {
        private readonly ReferenceReefWorld world;
        private readonly Rigidbody2D body;
        private readonly Vector3 position;
        private readonly Quaternion rotation;
        private readonly Vector2 bodyPosition, velocity;
        private readonly float bodyRotation, angularVelocity;
        private readonly bool sleeping;
        private readonly Dictionary<FieldInfo, object> fields;
        private readonly Camera camera;
        private readonly Vector3 cameraPosition;
        private readonly Quaternion cameraRotation;
        private readonly float cameraSize, cameraAspect;
        private readonly bool cameraOrthographic;

        public SavedState(ReferenceReefWorld controller, Rigidbody2D player)
        {
            world = controller;
            body = player;
            position = body.transform.position;
            rotation = body.transform.rotation;
            bodyPosition = body.position;
            bodyRotation = body.rotation;
            velocity = body.velocity;
            angularVelocity = body.angularVelocity;
            sleeping = body.IsSleeping();
            fields = typeof(ReferenceReefWorld).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(value => !value.IsInitOnly).ToDictionary(value => value, value => value.GetValue(world));
            camera = world.targetCamera;
            if (camera == null) return;
            cameraPosition = camera.transform.position;
            cameraRotation = camera.transform.rotation;
            cameraSize = camera.orthographicSize;
            cameraAspect = camera.aspect;
            cameraOrthographic = camera.orthographic;
        }

        public void Restore()
        {
            body.transform.position = position;
            body.transform.rotation = rotation;
            body.position = bodyPosition;
            body.rotation = bodyRotation;
            body.velocity = velocity;
            body.angularVelocity = angularVelocity;
            foreach (KeyValuePair<FieldInfo, object> value in fields) value.Key.SetValue(world, value.Value);
            if (camera != null)
            {
                camera.transform.position = cameraPosition;
                camera.transform.rotation = cameraRotation;
                camera.orthographicSize = cameraSize;
                camera.aspect = cameraAspect;
                camera.orthographic = cameraOrthographic;
            }
            Physics2D.SyncTransforms();
            if (sleeping) body.Sleep(); else body.WakeUp();
        }
    }
}
