using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Runs synthetic close-player, wall and recoil cases in a separate 2D physics
// scene. The real player, food population and reef physics are never simulated.
public static class ReferenceReefFishMotionValidation
{
    private const string Output = "ArtDirection/fish-motion-fix-v01/motion-validation.txt";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Codex/Reference Reef/Verify Fish Motion Stability")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying || !EditorApplication.isPaused)
            throw new InvalidOperationException("Fish motion fixtures require paused Play Mode.");
        Scene original = SceneManager.GetActiveScene();
        Scene fixture = SceneManager.CreateScene("Reef Fish Motion Fixture " + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters(LocalPhysicsMode.Physics2D));
        var random = UnityEngine.Random.state;
        EatableMovement originalFoodInstance = EatableMovement.instance;
        var report = new StringBuilder("Fish motion stability - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        try
        {
            SceneManager.SetActiveScene(fixture);
            UnityEngine.Random.InitState(93831);
            var fishObject = new GameObject("Isolated swimmer");
            // Build the serialized references before enabling the runtime object,
            // so Awake sees complete dependencies and runs exactly once.
            fishObject.SetActive(false);
            var body = fishObject.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            var shape = fishObject.AddComponent<BoxCollider2D>();
            shape.size = Vector2.one * 0.8f;
            var health = fishObject.AddComponent<AIHealth>();
            health.currentHealth = health.maxHealth = 2;
            var food = fishObject.AddComponent<EatableMovement>();
            food.health = health;
            food.rb = body;
            food.fish = fishObject;
            var swimmer = fishObject.AddComponent<ReferenceReefSwimmer>();
            fishObject.SetActive(true);
            var player = new GameObject("Isolated threat").transform;
            Set(swimmer, "player", player);
            Set(swimmer, "destination", Vector2.left * 3);
            Set(swimmer, "hasDestination", true);
            Set(swimmer, "nextDestination", 999f);
            var physics = fixture.GetPhysicsScene2D();
            Physics2D.SyncTransforms();
            Check(!food.enabled && body.interpolation == RigidbodyInterpolation2D.Interpolate,
                "One roaming controller and interpolated physics rendering", report, failures);

            int reversals = 0;
            for (int i = 0; i < 60; i++)
            {
                player.position = (Vector3)(body.position + Vector2.left * (i % 2 == 0 ? 2.49f : 2.51f));
                Invoke(swimmer, "Step", 10f + i * 0.02f, 0.02f);
                if (!Get<bool>(swimmer, "fleeing") || Get<Vector2>(swimmer, "swimVelocity").x < 0) reversals++;
                physics.Simulate(0.02f);
            }
            Check(reversals == 0, "60 steps crossing the old 2.5-unit threshold retain escape direction; reversals=" + reversals,
                report, failures);
            player.position = (Vector3)(body.position + Vector2.left * 4);
            Invoke(swimmer, "Step", 12f, 0.02f);
            Check(!Get<bool>(swimmer, "fleeing"), "Escape ends beyond 3.6 units after minimum hold", report, failures);
            physics.Simulate(0.02f);

            var wall = new GameObject("Fixture wall");
            wall.layer = 9;
            wall.transform.position = new Vector3(0.55f, 0, 0);
            wall.AddComponent<BoxCollider2D>().size = new Vector2(0.2f, 4f);
            body.position = Vector2.zero;
            body.velocity = Vector2.right;
            player.position = new Vector3(-100, 0, 0);
            Set(swimmer, "destination", Vector2.right * 4);
            Set(swimmer, "hasDestination", true);
            Set(swimmer, "nextDestination", 999f);
            Set(swimmer, "swimVelocity", Vector2.right * swimmer.swimSpeed);
            Set(swimmer, "blockedUntil", 0f);
            Physics2D.SyncTransforms();
            var wallHits = new RaycastHit2D[8];
            var wallFilter = new ContactFilter2D { useLayerMask = true, layerMask = 1 << 9, useTriggers = false };
            int wallHitCount = shape.Cast(Vector2.right, wallFilter, wallHits, swimmer.swimSpeed * 0.02f + 0.08f);
            report.AppendLine("WALL fixture: body=" + body.position.ToString("F5") + "; transform=" +
                body.transform.position.ToString("F5") + "; velocity=" + body.velocity.ToString("F5") +
                "; bounds=" + shape.bounds + "; cast hits=" + wallHitCount +
                (wallHitCount > 0 ? "; first distance=" + wallHits[0].distance.ToString("F5") : ""));
            Check(wallHitCount > 0, "Wall fixture is within the actual collider cast range", report, failures);
            Invoke(swimmer, "Step", 20f, 0.02f);
            physics.Simulate(0.02f);
            float retry = Get<float>(swimmer, "nextDestination");
            report.AppendLine("WALL step 0: body=" + body.position.ToString("F5") + "; velocity=" +
                body.velocity.ToString("F5") + "; retry=" + retry.ToString("F5") +
                "; blockedUntil=" + Get<float>(swimmer, "blockedUntil").ToString("F5"));
            bool stopped = body.position.sqrMagnitude < 0.0001f && body.velocity.sqrMagnitude < 0.0001f;
            for (int i = 1; i < 15; i++)
            {
                Invoke(swimmer, "Step", 20f + i * 0.02f, 0.02f);
                physics.Simulate(0.02f);
                stopped &= body.position.sqrMagnitude < 0.0001f && Get<float>(swimmer, "nextDestination") == retry;
                report.AppendLine("WALL step " + i + ": body=" + body.position.ToString("F5") + "; velocity=" +
                    body.velocity.ToString("F5") + "; retry=" + Get<float>(swimmer, "nextDestination").ToString("F5"));
            }
            Check(stopped && retry >= 20.3f, "Wall blocking stops residual velocity and waits before replanning", report, failures);

            Set(swimmer, "facing", Vector2.right);
            bool stableFacing = true;
            for (int i = 0; i < 60; i++)
            {
                Invoke(swimmer, "UpdateFacing", new Vector2(i % 2 == 0 ? -0.01f : 0.01f, 1).normalized, 0.02f);
                stableFacing &= Get<Vector2>(swimmer, "facing").x > 0;
            }
            Check(stableFacing, "Near-vertical direction noise does not flip left/right sprites", report, failures);

            wall.SetActive(false);
            body.position = Vector2.zero;
            body.velocity = Vector2.left * 5;
            health.currentHealth = 1;
            Physics2D.SyncTransforms();
            Invoke(swimmer, "Step", 30f, 0.02f);
            physics.Simulate(0.02f);
            bool recoil = body.position.x < -0.08f && body.velocity.x < -4.5f;
            Invoke(swimmer, "Step", 30.1f, 0.02f);
            physics.Simulate(0.02f);
            Check(recoil && body.position.x < -0.16f && body.velocity.x < -4.5f,
                "Damage keeps the existing knockback impulse for 0.2 seconds", report, failures);
        }
        catch (Exception error)
        {
            failures.Add(error.ToString());
            report.AppendLine("FAIL: " + error);
        }
        finally
        {
            UnityEngine.Random.state = random;
            EatableMovement.instance = originalFoodInstance;
            SceneManager.SetActiveScene(original);
            // Scene unloading completes asynchronously even while time is paused.
            // Disable all fixture objects first so none can tick in the meantime.
            if (fixture.IsValid() && fixture.isLoaded)
            {
                foreach (GameObject root in fixture.GetRootGameObjects()) root.SetActive(false);
                SceneManager.UnloadSceneAsync(fixture);
            }
            report.AppendLine("Real gameplay scene was neither advanced nor modified.");
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllText(Output, report.ToString());
        }
        if (failures.Count != 0) throw new InvalidOperationException("Fish motion validation failed. See " + Output);
        Debug.Log("Fish motion stability passed: " + Output);
    }

    private static void Invoke(object target, string method, params object[] args)
    {
        typeof(ReferenceReefSwimmer).GetMethod(method, Private).Invoke(target, args);
    }
    private static void Set(object target, string field, object value)
    {
        typeof(ReferenceReefSwimmer).GetField(field, Private).SetValue(target, value);
    }
    private static T Get<T>(object target, string field)
    {
        return (T)typeof(ReferenceReefSwimmer).GetField(field, Private).GetValue(target);
    }
    private static void Check(bool ok, string description, StringBuilder report, List<string> failures)
    {
        report.AppendLine((ok ? "PASS: " : "FAIL: ") + description);
        if (!ok) failures.Add(description);
    }
}
