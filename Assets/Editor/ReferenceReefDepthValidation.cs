using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Checks presentation parallax without advancing physics or moving the player.</summary>
public static class ReferenceReefDepthValidation
{
    private const string Output = "ArtDirection/reference-reef-depth-v01/";
    private const int Width = 1672;
    private const int Height = 941;
    private const float Tolerance = 0.001f;

    [MenuItem("Tools/Codex/Reference Reef/Verify Depth Presentation")]
    public static void Verify()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Depth verification requires Edit Mode.");

        Directory.CreateDirectory(Output);
        var report = new StringBuilder();
        var failures = new List<string>();
        report.AppendLine("Reference reef depth validation - " + DateTime.UtcNow.ToString("o"));
        Scene scene = SceneManager.GetActiveScene();
        report.AppendLine("Scene: " + scene.path);
        report.AppendLine("Edit Mode only; no player movement, physics simulation, or input injection.");

        var depth = Resources.FindObjectsOfTypeAll<ReferenceReefDepth>()
            .FirstOrDefault(item => item.gameObject.scene == scene && item.gameObject.activeInHierarchy);
        if (depth == null || depth.world == null || depth.world.targetCamera == null ||
            depth.world.playerMovement == null)
        {
            report.AppendLine("RESULT: FAIL - Active depth presentation, reef world, camera, or player is missing.");
            File.WriteAllText(Output + "depth-validation.txt", report.ToString());
            throw new InvalidOperationException("Depth presentation is missing required scene references.");
        }

        ReferenceReefWorld world = depth.world;
        Camera camera = world.targetCamera;
        Transform player = world.playerMovement.transform;
        Vector3 savedCameraPosition = camera.transform.position;
        Quaternion savedCameraRotation = camera.transform.rotation;
        float savedSize = camera.orthographicSize;
        float savedAspect = camera.aspect;
        Matrix4x4 savedProjection = camera.projectionMatrix;
        bool savedOverview = world.overview;
        Vector3 savedPlayerPosition = player.position;
        var layerRoots = depth.layers == null ? new Transform[0] : depth.layers
            .Where(item => item != null && item.root != null).Select(item => item.root).Distinct().ToArray();
        Vector3[] savedLayerPositions = layerRoots.Select(item => item.position).ToArray();
        Renderer[] renderers = depth.depthRenderers == null ? new Renderer[0] :
            depth.depthRenderers.Where(item => item != null).Distinct().ToArray();
        bool[] savedRendererEnabled = renderers.Select(item => item.enabled).ToArray();
        Transform panorama = world.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(item => item.name.StartsWith("Reference panorama", StringComparison.Ordinal));
        Matrix4x4 panoramaMatrix = panorama == null ? Matrix4x4.identity : panorama.localToWorldMatrix;
        Collider2D[] terrain = Terrain(scene, world);
        Matrix4x4[] terrainMatrices = terrain.Select(item => item.transform.localToWorldMatrix).ToArray();
        string[] terrainShapes = terrain.Select(item => EditorJsonUtility.ToJson(item)).ToArray();

        try
        {
            Check(depth.transform.IsChildOf(world.transform), "Depth presentation belongs to the reef world", report, failures);
            Check(camera.orthographic, "Gameplay camera is orthographic", report, failures);
            Check(depth.layers != null && depth.layers.Length >= 3 && layerRoots.Length == depth.layers.Length,
                "At least three independent, assigned depth layer roots: " + layerRoots.Length, report, failures);
            Check(renderers.Length > 0, "Depth renderers are assigned: " + renderers.Length, report, failures);
            Check(depth.GetComponentsInChildren<Collider2D>(true).Length == 0,
                "Presentation adds no Collider2D components", report, failures);
            Check(terrain.Length == 67, "Original terrain retains all 67 colliders: " + terrain.Length, report, failures);
            Check(panorama != null, "Original world-anchored panorama exists", report, failures);

            world.overview = false;
            camera.transform.position = new Vector3(savedPlayerPosition.x, savedPlayerPosition.y, savedCameraPosition.z);
            camera.orthographicSize = world.playCameraSize;
            camera.aspect = Width / (float)Height;
            camera.ResetProjectionMatrix();
            depth.Refresh();
            Check(renderers.All(item => item.enabled), "Depth renderers are enabled in the gameplay view", report, failures);
            VerifyPlayerWidth(player, camera, report, failures);
            Capture(camera, Output + "depth-spawn.png", report);

            Vector3[] startPositions = layerRoots.Select(item => item.position).ToArray();
            Vector3 cameraDelta = new Vector3(2.5f, 0.75f, 0);
            camera.transform.position += cameraDelta;
            depth.Refresh();
            var speeds = new List<float>();
            if (depth.layers != null)
                foreach (var layer in depth.layers)
                {
                    if (layer == null || layer.root == null) continue;
                    int index = Array.IndexOf(layerRoots, layer.root);
                    Vector3 actual = layer.root.position - startPositions[index];
                    Vector3 expected = cameraDelta * (1f - layer.scrollSpeed);
                    Check((actual - expected).sqrMagnitude < Tolerance * Tolerance,
                        layer.root.name + " parallax: speed=" + layer.scrollSpeed.ToString("F3") +
                        "; actual=" + actual.ToString("F3") + "; expected=" + expected.ToString("F3"), report, failures);
                    Check(layer.scrollSpeed > 0 && !float.IsNaN(layer.scrollSpeed) && !float.IsInfinity(layer.scrollSpeed),
                        layer.root.name + " has a finite positive scrolling speed", report, failures);
                    if (!speeds.Any(value => Mathf.Abs(value - layer.scrollSpeed) < Tolerance)) speeds.Add(layer.scrollSpeed);
                }
            Check(speeds.Count >= 3, "At least three distinct parallax speeds: " + speeds.Count, report, failures);
            Check(speeds.Any(value => value < 1f) && speeds.Any(value => value > 1f),
                "Far scenery scrolls slower and foreground scrolls faster than terrain", report, failures);
            Capture(camera, Output + "depth-offset.png", report);

            world.overview = true;
            depth.Refresh();
            Check(renderers.All(item => !item.enabled), "Map overview disables all added depth renderers", report, failures);
            world.overview = false;
            depth.Refresh();
            Check(renderers.All(item => item.enabled), "Returning to gameplay restores depth renderers", report, failures);

            Check(panorama != null && MatrixNear(panorama.localToWorldMatrix, panoramaMatrix),
                "Original panorama stays world anchored during parallax", report, failures);
            Collider2D[] afterTerrain = Terrain(scene, world);
            Check(afterTerrain.Length == terrain.Length && afterTerrain.Length == 67 &&
                afterTerrain.All(item => terrain.Contains(item)), "Terrain collider identities and count remain unchanged", report, failures);
            bool terrainUnchanged = true;
            for (int i = 0; i < terrain.Length; i++)
                terrainUnchanged &= terrain[i] != null && MatrixNear(terrain[i].transform.localToWorldMatrix, terrainMatrices[i]) &&
                    EditorJsonUtility.ToJson(terrain[i]) == terrainShapes[i];
            Check(terrainUnchanged, "Terrain transforms and collision shapes remain unchanged", report, failures);
            Check((player.position - savedPlayerPosition).sqrMagnitude < Tolerance * Tolerance,
                "Player position remains unchanged", report, failures);
        }
        catch (Exception exception)
        {
            failures.Add(exception.Message);
            report.AppendLine("FAIL: " + exception);
        }
        finally
        {
            world.overview = savedOverview;
            camera.transform.position = savedCameraPosition;
            camera.transform.rotation = savedCameraRotation;
            camera.orthographicSize = savedSize;
            camera.aspect = savedAspect;
            camera.projectionMatrix = savedProjection;
            depth.Refresh();
            for (int i = 0; i < layerRoots.Length; i++)
                if (layerRoots[i] != null) layerRoots[i].position = savedLayerPositions[i];
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = savedRendererEnabled[i];
            // Return to the editor's real viewport aspect rather than retaining the capture aspect.
            camera.ResetAspect();
            camera.ResetProjectionMatrix();
            // Preserve a deliberately custom projection, but leave the normal orthographic camera automatic.
            Matrix4x4 expectedOriginal = Matrix4x4.Ortho(-savedSize * savedAspect, savedSize * savedAspect,
                -savedSize, savedSize, camera.nearClipPlane, camera.farClipPlane);
            if (!MatrixNear(savedProjection, expectedOriginal)) camera.projectionMatrix = savedProjection;
            SceneView.RepaintAll();
            report.AppendLine("Restored camera transform, size, projection, viewport aspect, overview, layer positions and renderer states.");
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + failures.Count + " checks)");
            File.WriteAllText(Output + "depth-validation.txt", report.ToString());
        }

        if (failures.Count > 0)
            throw new InvalidOperationException("Reef depth validation failed: " + string.Join("; ", failures) +
                ". See " + Output + "depth-validation.txt");
        Debug.Log("Reef layer parallax, overview visibility and unchanged collision geometry passed. Report: " + Output + "depth-validation.txt");
    }

    private static Collider2D[] Terrain(Scene scene, ReferenceReefWorld world)
    {
        return UnityEngine.Object.FindObjectsOfType<Collider2D>()
            .Where(item => item.gameObject.scene == scene && item.enabled && item.gameObject.activeInHierarchy &&
                !item.isTrigger && (world.terrainLayers.value & (1 << item.gameObject.layer)) != 0).ToArray();
    }

    private static void VerifyPlayerWidth(Transform player, Camera camera, StringBuilder report, List<string> failures)
    {
        SpriteRenderer[] sprites = player.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(item => item.enabled && item.gameObject.activeInHierarchy && item.sprite != null &&
                item.name.StartsWith("Melvin", StringComparison.OrdinalIgnoreCase)).ToArray();
        Check(sprites.Length > 0, "Actual character sprite exists and is enabled", report, failures);
        if (sprites.Length == 0) return;
        Bounds bounds = sprites[0].bounds;
        foreach (SpriteRenderer sprite in sprites) bounds.Encapsulate(sprite.bounds);
        float widthAt720 = bounds.size.x / (2f * camera.orthographicSize) * 720f;
        Check(widthAt720 >= 48f, "Character width at 720px screen height is at least 48px: " + widthAt720.ToString("F1"), report, failures);
        Check(sprites.All(item => item.color.a > 0.01f && (camera.cullingMask & (1 << item.gameObject.layer)) != 0),
            "Character sprites retain visible alpha and camera layer inclusion", report, failures);
    }

    private static void Capture(Camera camera, string path, StringBuilder report)
    {
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            report.AppendLine("CAPTURE: " + path + " (" + Width + " x " + Height + ")");
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            RenderTexture.ReleaseTemporary(target);
        }
    }

    private static bool MatrixNear(Matrix4x4 left, Matrix4x4 right)
    {
        for (int i = 0; i < 16; i++) if (Mathf.Abs(left[i] - right[i]) > Tolerance) return false;
        return true;
    }

    private static void Check(bool condition, string description, StringBuilder report, List<string> failures)
    {
        report.AppendLine((condition ? "PASS: " : "FAIL: ") + description);
        if (!condition) failures.Add(description);
    }
}
