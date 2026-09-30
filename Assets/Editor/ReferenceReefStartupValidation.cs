using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Samples an actual fresh Play session without moving the player or camera.</summary>
[InitializeOnLoad]
public static class ReferenceReefStartupValidation
{
    private const string ArmedKey = "ReferenceReefStartupValidation.Armed";
    private const string Output = "ArtDirection/reference-reef-v01/";
    private static readonly float[] SampleTimes = { 0.1f, 1f, 5f };
    private static readonly List<string> Failures = new List<string>();
    private static readonly List<string> RuntimeErrors = new List<string>();
    private static StringBuilder report;
    private static bool sampling;
    private static int nextSample;

    static ReferenceReefStartupValidation()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.update += Update;
        Application.logMessageReceived += OnLog;
    }

    [MenuItem("Tools/Codex/Reference Reef/Arm Fresh Startup Validation")]
    public static void Arm()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Arm the startup sampler before entering Play Mode.");
        SessionState.SetBool(ArmedKey, true);
        RuntimeErrors.Clear();
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "startup-validation.txt", "Armed; awaiting a fresh Play session.\n");
    }

    [MenuItem("Tools/Codex/Reference Reef/Verify Current Startup Visibility")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Visibility validation requires Play Mode.");
        var currentReport = Header();
        var currentFailures = new List<string>();
        Sample(currentReport, currentFailures, Time.time >= 4.5f);
        currentReport.AppendLine("Failures: " + currentFailures.Count);
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "startup-current.txt", currentReport.ToString());
        if (currentFailures.Count > 0)
            throw new InvalidOperationException("Startup visibility failed: " + string.Join("; ", currentFailures));
        Debug.Log("Current reef player visibility passed. Report: " + Output + "startup-current.txt");
    }

    private static StringBuilder Header()
    {
        var result = new StringBuilder();
        result.AppendLine("Reference reef startup visibility - " + DateTime.UtcNow.ToString("o"));
        result.AppendLine("Scene: " + SceneManager.GetActiveScene().path);
        result.AppendLine("Read-only checks; no teleport, camera framing, input injection, or time stepping.");
        return result;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ArmedKey, false))
        {
            report = Header();
            Failures.Clear();
            nextSample = 0;
            sampling = true;
        }
        else if (state == PlayModeStateChange.ExitingPlayMode && sampling)
        {
            report.AppendLine("INCOMPLETE: Play Mode stopped before the final startup sample.");
            File.WriteAllText(Output + "startup-validation.txt", report.ToString());
            sampling = false;
            SessionState.SetBool(ArmedKey, false);
        }
    }

    private static void OnLog(string message, string stackTrace, LogType type)
    {
        if (!SessionState.GetBool(ArmedKey, false) ||
            (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
        if (RuntimeErrors.Count < 20) RuntimeErrors.Add(type + ": " + message);
    }

    private static void Update()
    {
        if (!sampling || !EditorApplication.isPlaying || EditorApplication.isPaused ||
            Time.time < SampleTimes[nextSample]) return;
        Sample(report, Failures, nextSample == SampleTimes.Length - 1);
        nextSample++;
        Directory.CreateDirectory(Output);
        if (nextSample < SampleTimes.Length)
        {
            File.WriteAllText(Output + "startup-validation.txt", report.ToString());
            return;
        }
        Check(RuntimeErrors.Count == 0, "No runtime errors during actual startup", report, Failures);
        foreach (string error in RuntimeErrors) report.AppendLine(error);
        report.AppendLine("Completed samples: " + nextSample + "; failures: " + Failures.Count);
        File.WriteAllText(Output + "startup-validation.txt", report.ToString());
        sampling = false;
        SessionState.SetBool(ArmedKey, false);
        if (Failures.Count == 0)
            Debug.Log("Fresh reef startup visibility passed. Report: " + Output + "startup-validation.txt");
        else
            Debug.LogError("Fresh reef startup visibility failed. Report: " + Output + "startup-validation.txt");
    }

    private static void Sample(StringBuilder output, List<string> failures, bool requireFadeComplete)
    {
        output.AppendLine("\nSample at game time " + Time.time.ToString("F3") + "; frame " + Time.frameCount);
        var scene = SceneManager.GetActiveScene();
        var world = UnityEngine.Object.FindObjectsOfType<ReferenceReefWorld>()
            .FirstOrDefault(item => item.gameObject.scene == scene);
        Check(world != null && world.isActiveAndEnabled, "Reef controller is active", output, failures);
        if (world == null) return;
        StoryMovement player = world.playerMovement;
        Check(!world.overview, "Fresh gameplay uses player follow mode", output, failures);
        Check(player != null && player.isActiveAndEnabled, "Player exists and movement is enabled", output, failures);
        if (player == null) return;
        Check(player.health != null && player.health.currentHealth > 0,
            "Player health is positive: " + (player.health == null ? "missing" : player.health.currentHealth.ToString("F2")), output, failures);
        Camera camera = world.targetCamera;
        Check(camera != null && camera.isActiveAndEnabled, "Gameplay camera is active", output, failures);
        if (camera == null) return;
        output.AppendLine("Camera size=" + camera.orthographicSize.ToString("F3") + "; aspect=" + camera.aspect.ToString("F3") +
            "; target size=" + world.playCameraSize.ToString("F3") + "; player=" + player.transform.position.ToString("F3"));
        Check(camera.orthographic && Mathf.Abs(camera.orthographicSize - world.playCameraSize) < 0.01f,
            "Camera uses gameplay orthographic size", output, failures);
        Vector3 point = camera.WorldToViewportPoint(player.transform.position);
        Check(point.z > 0 && Mathf.Abs(point.x - 0.5f) <= 0.075f && Mathf.Abs(point.y - 0.5f) <= 0.075f,
            "Player starts near screen centre: " + point.ToString("F3"), output, failures);

        // Exclude locator/glow graphics: assess the actual character sprite at its original scale.
        // The replacement head contains the entire fish; the original separate tail is disabled.
        SpriteRenderer[] sprites = player.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(item => item.sprite != null && item.enabled && item.gameObject.activeInHierarchy &&
                item.name.StartsWith("Melvin", StringComparison.OrdinalIgnoreCase)).ToArray();
        Check(sprites.Length >= 1, "Visible character sprite renderer exists: " + sprites.Length, output, failures);
        if (sprites.Length > 0)
        {
            Bounds bounds = sprites[0].bounds;
            foreach (SpriteRenderer sprite in sprites)
            {
                bounds.Encapsulate(sprite.bounds);
                Check(sprite.enabled && sprite.gameObject.activeInHierarchy && sprite.color.a > 0.01f &&
                    (camera.cullingMask & (1 << sprite.gameObject.layer)) != 0 && sprite.sprite.rect.width > 0,
                    sprite.name + " is active, opaque and included by camera", output, failures);
                output.AppendLine("  " + sprite.name + ": sprite=" + sprite.sprite.name + "; world size=" + sprite.bounds.size.ToString("F3") +
                    "; layer=" + sprite.sortingLayerName + "; order=" + sprite.sortingOrder + "; color=" + sprite.color);
            }
            Vector3 min = camera.WorldToViewportPoint(bounds.min);
            Vector3 max = camera.WorldToViewportPoint(bounds.max);
            float width = Mathf.Abs(max.x - min.x);
            float height = Mathf.Abs(max.y - min.y);
            float at720Width = width * camera.aspect * 720f;
            float at720Height = height * 720f;
            output.AppendLine("Character pixels at 720px screen height: " + at720Width.ToString("F1") + " x " + at720Height.ToString("F1"));
            Check(at720Width >= 48f,
                "Character width is at least 48 pixels at 720px screen height", output, failures);
            Check(min.x >= 0 && min.y >= 0 && max.x <= 1 && max.y <= 1 && min.z > 0,
                "Entire character lies inside camera viewport", output, failures);
        }

        Rigidbody2D body = player.rb2d != null ? player.rb2d : player.GetComponent<Rigidbody2D>();
        Check(body != null && body.simulated, "Player physics is enabled", output, failures);
        if (body != null)
        {
            var shapes = body.GetComponentsInChildren<Collider2D>()
                .Where(item => item.enabled && item.gameObject.activeInHierarchy && !item.isTrigger && item.attachedRigidbody == body).ToArray();
            var terrain = UnityEngine.Object.FindObjectsOfType<Collider2D>()
                .Where(item => item.gameObject.scene == scene && item.enabled && !item.isTrigger &&
                    (world.terrainLayers.value & (1 << item.gameObject.layer)) != 0).ToArray();
            string overlap = null;
            foreach (Collider2D shape in shapes)
                foreach (Collider2D rock in terrain)
                {
                    if (!shape.bounds.Intersects(rock.bounds)) continue;
                    ColliderDistance2D distance = Physics2D.Distance(shape, rock);
                    if (distance.isValid && distance.distance < -0.005f)
                        overlap = rock.name + ", depth=" + (-distance.distance).ToString("F4");
                }
            Check(shapes.Length > 0 && overlap == null,
                "Player spawns clear of terrain" + (overlap == null ? "" : ": " + overlap), output, failures);
        }

        foreach (LevelStartEnd fade in UnityEngine.Object.FindObjectsOfType<LevelStartEnd>())
        {
            if (fade.transform.gameObject.scene != scene || fade.blackFade == null || !fade.blackFade.gameObject.activeInHierarchy) continue;
            float alpha = fade.blackFade.canvasRenderer.GetAlpha();
            output.AppendLine("Startup fade alpha=" + alpha.ToString("F3"));
            if (requireFadeComplete)
                Check(alpha <= 0.05f, "Startup black fade clears by final sample", output, failures);
        }
    }

    private static void Check(bool condition, string description, StringBuilder output, List<string> failures)
    {
        output.AppendLine((condition ? "PASS: " : "FAIL: ") + description);
        if (!condition) failures.Add(description);
    }
}
