using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Exercises real player collisions against disposable copies while Play Mode is paused.
public static class MarineLifeRuntimeValidation
{
    private static int Depth(Transform value)
    {
        int depth = 0;
        while (value.parent != null) { value = value.parent; depth++; }
        return depth;
    }
    private sealed class BodyState
    {
        public Rigidbody2D body;
        public Vector3 position;
        public Vector2 velocity;
        public float rotation, angularVelocity;
        public bool simulated;
        public BodyState(Rigidbody2D value)
        {
            body = value; position = value.transform.position; velocity = value.velocity;
            rotation = value.rotation; angularVelocity = value.angularVelocity; simulated = value.simulated;
        }
        public void Restore()
        {
            if (body == null) return;
            body.transform.position = position; body.position = position; body.rotation = rotation;
            body.velocity = velocity; body.angularVelocity = angularVelocity; body.simulated = simulated;
        }
    }

    public static void Verify()
    {
        if (!EditorApplication.isPlaying || !EditorApplication.isPaused)
            throw new InvalidOperationException("Food validation requires paused Play Mode.");
        var player = UnityEngine.Object.FindObjectOfType<StoryMovement>();
        if (player == null || player.rb2d == null || player.health == null)
            throw new InvalidOperationException("Active player and health are required.");
        var world = UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();
        var scene = SceneManager.GetActiveScene();
        var originalRoots = scene.GetRootGameObjects();
        var states = UnityEngine.Object.FindObjectsOfType<Rigidbody2D>().Select(b => new BodyState(b)).ToArray();
        bool autoSimulation = Physics2D.autoSimulation;
        float originalHealth = player.health.currentHealth;
        bool originalBite = player.headAnimator.GetBool("Bite");
        Vector3 originalPlayerTransform = player.player.position;
        var report = new StringBuilder("Actual feeding collision verification - " + DateTime.UtcNow.ToString("o") + "\n");
        try
        {
            foreach (var state in states) if (state.body != player.rb2d) state.body.simulated = false;
            Physics2D.autoSimulation = false;
            Vector2 arena = new Vector2((700 - 320) / 16f, (225 - 75) / 16f);
            if (Physics2D.OverlapCircle(arena, 2, 1 << 9) != null)
                throw new InvalidOperationException("Feeding test arena overlaps terrain.");
            foreach (string id in new[] { "Shrimp", "Hermit-Crab", "Scallop" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MarineLife/" + id + ".prefab");
                var clone = UnityEngine.Object.Instantiate(prefab, new Vector3(arena.x + 3, arena.y, 1), Quaternion.identity);
                clone.name = "Feeding verification - " + id;
                try
                {
                    var food = clone.GetComponentInChildren<EatableMovement>();
                    var swimmer = food.GetComponent<ReferenceReefSwimmer>();
                    if (swimmer != null) swimmer.enabled = false;
                    var patrol = food.GetComponent<CrabPatrol>();
                    if (patrol != null) patrol.enabled = false;
                    player.rb2d.position = arena;
                    player.rb2d.transform.position = new Vector3(arena.x, arena.y, player.rb2d.transform.position.z);
                    player.rb2d.velocity = Vector2.zero;
                    player.health.currentHealth = player.health.maxHealth - 0.5f;
                    float before = player.health.currentHealth;
                    Physics2D.SyncTransforms();
                    Physics2D.Simulate(0.02f);
                    food.rb.position = arena + new Vector2(0.3f, 0);
                    food.rb.transform.position = new Vector3(arena.x + 0.3f, arena.y, 1);
                    food.rb.velocity = Vector2.zero;
                    Physics2D.SyncTransforms();
                    var playerShape = player.rb2d.GetComponentsInChildren<Collider2D>().First(c => c.enabled && !c.isTrigger);
                    var foodShape = food.GetComponent<Collider2D>();
                    report.AppendLine("Collision setup: player=" + player.name + ", scriptEnabled=" + player.enabled +
                        ", bodyType=" + player.rb2d.bodyType + ", tag=" + player.player.tag + ", position=" + player.rb2d.position +
                        ", shape=" + playerShape.bounds + "; food=" + food.rb.position + ", shape=" + foodShape.bounds +
                        ", immune=" + food.immune + "; separation=" + playerShape.Distance(foodShape).distance +
                        "; bodies simulated=" + player.rb2d.simulated + "/" + food.rb.simulated +
                        "; collision ignored=" + Physics2D.GetIgnoreCollision(playerShape, foodShape) +
                        "; layer ignored=" + Physics2D.GetIgnoreLayerCollision(playerShape.gameObject.layer, foodShape.gameObject.layer) +
                        "; shape count=" + playerShape.shapeCount + "/" + foodShape.shapeCount);
                    player.rb2d.WakeUp(); food.rb.WakeUp();
                    bool stepped = false;
                    for (int step = 0; step < 5 && food.health.currentHealth > 0; step++) stepped |= Physics2D.Simulate(0.02f);
                    var contacts = new ContactPoint2D[16];
                    report.AppendLine("Physics stepped=" + stepped + "; food contacts=" + food.rb.GetContacts(contacts));
                    bool consumed = food.health.currentHealth <= 0;
                    bool hidden = food.GetComponent<SpriteRenderer>().color.a == 0;
                    bool recovered = player.health.currentHealth > before;
                    report.AppendLine(id + ": consumed=" + consumed + "; spriteHidden=" + hidden +
                        "; playerHealth=" + before.ToString("F2") + " -> " + player.health.currentHealth.ToString("F2"));
                    if (!consumed || !hidden || !recovered)
                        throw new InvalidOperationException("Feeding collision failed for " + id + ": " + report);
                }
                finally { if (clone != null) UnityEngine.Object.DestroyImmediate(clone); }
            }
            report.AppendLine("PASS: all three species are consumed through the real player collision callback and restore health.");
        }
        finally
        {
            foreach (var root in scene.GetRootGameObjects())
                if (!originalRoots.Contains(root)) UnityEngine.Object.DestroyImmediate(root);
            // Restore parent bodies before child bodies, otherwise restoring the
            // parent can displace already-restored child artwork a second time.
            foreach (var state in states.OrderBy(value => Depth(value.body.transform))) state.Restore();
            player.player.position = originalPlayerTransform;
            player.health.currentHealth = originalHealth;
            player.headAnimator.SetBool("Bite", originalBite);
            Physics2D.autoSimulation = autoSimulation;
            Physics2D.SyncTransforms();
            if (world != null) world.ResetSafePosition();
            report.AppendLine("Restored original bodies, player health, animation flag and physics simulation; original food population preserved.");
            File.WriteAllText(MarineLifeSetup.Output + "runtime-feeding-validation.txt", report.ToString());
        }
    }
}
