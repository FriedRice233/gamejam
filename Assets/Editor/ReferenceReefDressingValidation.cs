using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Captures the authored dressing across the reef without advancing gameplay.</summary>
public static class ReferenceReefDressingValidation
{
    private const string Output = "ArtDirection/reef-dressing-v02/";
    private const float Clearance = 0.6f;
    private const float Tolerance = 0.001f;
    private static readonly Collider2D[] Overlaps = new Collider2D[64];

    [Serializable] private sealed class Passage { public string name; public float x, y, width, height; }
    [Serializable] private sealed class PixelPoint { public float x, y; }
    [Serializable] private sealed class Layout
    {
        public float pixelsPerUnit;
        public PixelPoint start;
        public Passage[] passages;
    }

    private sealed class Anchor
    {
        public MonoBehaviour component;
        public Vector2 surface;
        public float visualHeight;
        public bool foreground;
        public string region;
    }

    private sealed class View
    {
        public readonly string name;
        public readonly Vector2 desired;
        public View(string name, float pixelX, float pixelY)
        {
            this.name = name;
            desired = new Vector2((pixelX - 320f) / 16f, (225f - pixelY) / 16f);
        }
    }

    [MenuItem("Tools/Codex/Reference Reef/Verify Online Asset Dressing")]
    public static void Verify()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Dressing verification requires Edit Mode.");

        Directory.CreateDirectory(Output);
        var report = new StringBuilder();
        var failures = new List<string>();
        Scene scene = SceneManager.GetActiveScene();
        report.AppendLine("Reference reef dressing validation - " + DateTime.UtcNow.ToString("o"));
        report.AppendLine("Scene: " + scene.path);
        report.AppendLine("Edit Mode: temporary camera/player framing only; no physics simulation or game input.");
        var world = Resources.FindObjectsOfTypeAll<ReferenceReefWorld>().FirstOrDefault(item =>
            item.gameObject.scene == scene && item.gameObject.activeInHierarchy);
        if (world == null || world.targetCamera == null || world.playerMovement == null)
        {
            File.WriteAllText(Output + "dressing-validation.txt", report + "RESULT: FAIL - Reef world, camera or player missing.\n");
            throw new InvalidOperationException("Reef world, camera or player is missing.");
        }

        Camera camera = world.targetCamera;
        Transform player = world.playerMovement.transform;
        Rigidbody2D body = world.playerMovement.rb2d != null ? world.playerMovement.rb2d : player.GetComponent<Rigidbody2D>();
        ReferenceReefDepth[] depths = world.GetComponentsInChildren<ReferenceReefDepth>(true);
        Transform[] roots = depths.SelectMany(item => item.layers ?? new ReferenceReefDepth.Layer[0])
            .Where(item => item != null && item.root != null).Select(item => item.root).Distinct().ToArray();
        Renderer[] renderers = depths.SelectMany(item => item.depthRenderers ?? new Renderer[0])
            .Where(item => item != null).Distinct().ToArray();
        Vector3[] savedRootPositions = roots.Select(item => item.position).ToArray();
        bool[] savedRendererEnabled = renderers.Select(item => item.enabled).ToArray();
        MaterialPropertyBlock[] savedProperties = renderers.Select(item =>
        {
            var properties = new MaterialPropertyBlock();
            item.GetPropertyBlock(properties);
            return properties;
        }).ToArray();
        Vector3 savedPlayerPosition = player.position;
        Quaternion savedPlayerRotation = player.rotation;
        Vector3 savedPlayerScale = player.localScale;
        Vector2 savedBodyPosition = body != null ? body.position : Vector2.zero;
        float savedBodyRotation = body != null ? body.rotation : 0;
        Vector2 savedBodyVelocity = body != null ? body.velocity : Vector2.zero;
        float savedBodyAngularVelocity = body != null ? body.angularVelocity : 0;
        TrailRenderer[] playerTrails = player.GetComponentsInChildren<TrailRenderer>(true);
        bool[] savedTrailEnabled = playerTrails.Select(item => item.enabled).ToArray();
        bool[] savedTrailEmitting = playerTrails.Select(item => item.emitting).ToArray();
        Vector3[][] savedTrailPositions = playerTrails.Select(item =>
        {
            var positions = new Vector3[item.positionCount];
            int count = item.GetPositions(positions);
            return count == positions.Length ? positions : positions.Take(count).ToArray();
        }).ToArray();
        Vector3 savedCameraPosition = camera.transform.position;
        Quaternion savedCameraRotation = camera.transform.rotation;
        float savedSize = camera.orthographicSize;
        float savedAspect = camera.aspect;
        Matrix4x4 savedProjection = camera.projectionMatrix;
        bool savedOverview = world.overview;
        // ResetSafePosition caches physics references. Restore those private caches as well as serialized state.
        FieldInfo[] runtimeFields = typeof(ReferenceReefWorld).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(field => !field.IsInitOnly && !field.IsLiteral).ToArray();
        object[] runtimeValues = runtimeFields.Select(field => field.GetValue(world)).ToArray();
        Collider2D[] terrain = Terrain(scene, world);
        Matrix4x4[] terrainMatrices = terrain.Select(item => item.transform.localToWorldMatrix).ToArray();
        string[] terrainShapes = terrain.Select(item => EditorJsonUtility.ToJson(item)).ToArray();
        Transform[] otherTransforms = scene.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<Transform>(true))
            .Where(item => item != player && !item.IsChildOf(player) && item != camera.transform &&
                !item.IsChildOf(camera.transform) && !depths.Any(depth => item == depth.transform || item.IsChildOf(depth.transform)))
            .ToArray();
        Matrix4x4[] otherMatrices = otherTransforms.Select(item => item.localToWorldMatrix).ToArray();

        try
        {
            // Edit-mode captures teleport the player between regions. Suppress its runtime trail
            // before the first move so no artificial ribbon connects unrelated screenshots.
            foreach (TrailRenderer trail in playerTrails)
            {
                trail.emitting = false;
                trail.enabled = false;
                trail.Clear();
            }
            Physics2D.SyncTransforms();
            Check(camera.orthographic, "Gameplay camera is orthographic", report, failures);
            Check(terrain.Length == 67, "All 67 original active terrain colliders remain: " + terrain.Length, report, failures);
            Check(depths.Length > 0 && renderers.Length > 0, "Active depth presentation has renderers: " + renderers.Length, report, failures);
            Check(depths.All(item => item.GetComponentsInChildren<Collider2D>(true).Length == 0),
                "Depth presentation adds no colliders", report, failures);
            VerifyAnchors(world, depths, report, failures);

            var views = new[]
            {
                new View("spawn", 320, 225),
                new View("central", 930, 405),
                new View("west-deep", 450, 780),
                new View("east-arch", 1400, 410),
                new View("east-deep", 1280, 710)
            };
            foreach (View view in views)
            {
                Vector2 chosen;
                bool clear = NearestClear(view.desired, world, out chosen);
                Check(clear, view.name + " has a radius-0.6 clear player position within 3 units", report, failures);
                report.AppendLine("VIEW " + view.name + ": requested=" + view.desired.ToString("F3") +
                    "; chosen=" + chosen.ToString("F3") + "; adjustment=" + Vector2.Distance(view.desired, chosen).ToString("F3"));
                if (!clear) continue;
                Frame(world, depths, player, body, chosen, 1672, 941, savedPlayerPosition.z);
                VerifyBounds(camera, world.worldBounds, view.name, report, failures);
                VerifyPlayer(player, camera, view.name, report, failures);
                Capture(camera, Output + view.name + ".png", 1672, 941, report);
            }

            Vector2 wideSpawn;
            if (NearestClear(Vector2.zero, world, out wideSpawn))
            {
                Frame(world, depths, player, body, wideSpawn, 1440, 900, savedPlayerPosition.z);
                VerifyBounds(camera, world.worldBounds, "spawn-16x10", report, failures);
                VerifyPlayer(player, camera, "spawn-16x10", report, failures);
                Capture(camera, Output + "spawn-16x10.png", 1440, 900, report);
            }

            world.overview = true;
            camera.aspect = 1672f / 941f;
            camera.ResetProjectionMatrix();
            world.FrameCamera(true);
            foreach (ReferenceReefDepth depth in depths) depth.Refresh();
            Check(renderers.All(item => !item.enabled), "Map view disables added depth occlusion", report, failures);
            Capture(camera, Output + "map.png", 1672, 941, report);
            world.overview = false;
            foreach (ReferenceReefDepth depth in depths) depth.Refresh();
            Check(renderers.All(item => item.enabled), "Gameplay restores added depth renderers", report, failures);

            Collider2D[] afterTerrain = Terrain(scene, world);
            Check(afterTerrain.Length == terrain.Length && afterTerrain.All(terrain.Contains),
                "Terrain collider identities remain unchanged", report, failures);
            Check(terrain.Select((item, index) => item != null && MatrixNear(item.transform.localToWorldMatrix, terrainMatrices[index]) &&
                EditorJsonUtility.ToJson(item) == terrainShapes[index]).All(value => value),
                "Terrain transforms and shapes remain unchanged", report, failures);
            Check(otherTransforms.Select((item, index) => item != null && MatrixNear(item.localToWorldMatrix, otherMatrices[index])).All(value => value),
                "Other actors and scene objects remain in their original positions", report, failures);
            report.AppendLine("VISUAL REVIEW REQUIRED: inspect all five gameplay captures for staggered silhouettes, grounded roots, passage seams and player readability.");
        }
        catch (Exception exception)
        {
            failures.Add(exception.Message);
            report.AppendLine("FAIL: " + exception);
        }
        finally
        {
            player.position = savedPlayerPosition;
            player.rotation = savedPlayerRotation;
            player.localScale = savedPlayerScale;
            if (body != null)
            {
                body.position = savedBodyPosition;
                body.rotation = savedBodyRotation;
                body.velocity = savedBodyVelocity;
                body.angularVelocity = savedBodyAngularVelocity;
            }
            Physics2D.SyncTransforms();
            for (int i = 0; i < playerTrails.Length; i++)
            {
                if (playerTrails[i] == null) continue;
                playerTrails[i].Clear();
                if (savedTrailPositions[i].Length > 0) playerTrails[i].SetPositions(savedTrailPositions[i]);
                playerTrails[i].emitting = savedTrailEmitting[i];
                playerTrails[i].enabled = savedTrailEnabled[i];
            }
            world.overview = savedOverview;
            camera.transform.position = savedCameraPosition;
            camera.transform.rotation = savedCameraRotation;
            camera.orthographicSize = savedSize;
            camera.aspect = savedAspect;
            camera.projectionMatrix = savedProjection;
            foreach (ReferenceReefDepth depth in depths) if (depth != null) depth.Refresh();
            for (int i = 0; i < roots.Length; i++) if (roots[i] != null) roots[i].position = savedRootPositions[i];
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].enabled = savedRendererEnabled[i];
                renderers[i].SetPropertyBlock(savedProperties[i]);
            }
            for (int i = 0; i < runtimeFields.Length; i++) runtimeFields[i].SetValue(world, runtimeValues[i]);
            camera.ResetAspect();
            camera.ResetProjectionMatrix();
            Matrix4x4 ordinaryProjection = Matrix4x4.Ortho(-savedSize * savedAspect, savedSize * savedAspect,
                -savedSize, savedSize, camera.nearClipPlane, camera.farClipPlane);
            if (!MatrixNear(savedProjection, ordinaryProjection)) camera.projectionMatrix = savedProjection;
            SceneView.RepaintAll();
            Check((player.position - savedPlayerPosition).sqrMagnitude < Tolerance * Tolerance,
                "Player transform restored after regional captures", report, failures);
            report.AppendLine("Restored player/body/trail history, world state, camera, parallax positions, renderer visibility and material property blocks.");
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + failures.Count + " checks)");
            File.WriteAllText(Output + "dressing-validation.txt", report.ToString());
        }
        if (failures.Count > 0)
            throw new InvalidOperationException("Reef dressing validation failed: " + string.Join("; ", failures) +
                ". See " + Output + "dressing-validation.txt");
        Debug.Log("Reef dressing regional captures and geometry checks passed. Review " + Output + "dressing-validation.txt");
    }

    private static void VerifyAnchors(ReferenceReefWorld world, ReferenceReefDepth[] depths, StringBuilder report, List<string> failures)
    {
        // Name-based discovery permits this editor checker to compile before the optional dressing component is imported.
        Anchor[] anchors = world.GetComponentsInChildren<MonoBehaviour>(true)
            .Where(item => item != null && item.GetType().Name == "ReferenceReefDressingAnchor")
            .Select(item => new Anchor
            {
                component = item,
                surface = (Vector2)item.GetType().GetField("surface").GetValue(item),
                visualHeight = (float)item.GetType().GetField("visualHeight").GetValue(item),
                foreground = (bool)item.GetType().GetField("foreground").GetValue(item),
                region = (string)item.GetType().GetField("region").GetValue(item)
            }).ToArray();
        Check(anchors.Length >= 20, "At least 20 authored dressing clusters: " + anchors.Length, report, failures);
        Check(anchors.All(item => item.component.gameObject.activeInHierarchy), "Authored dressing clusters are active", report, failures);
        Check(anchors.All(item => item.component.GetComponentsInChildren<Collider2D>(true).Length == 0),
            "Dressing clusters contain no gameplay colliders", report, failures);
        Check(anchors.All(item => item.visualHeight > 0 && !float.IsNaN(item.visualHeight) && !float.IsInfinity(item.visualHeight)),
            "Dressing visual heights are finite and positive", report, failures);
        string[] regions = anchors.Select(item => item.region).Where(item => !string.IsNullOrEmpty(item)).Distinct().ToArray();
        Check(regions.Length >= 4, "Dressing spans at least four authored regions: " + string.Join(", ", regions), report, failures);
        if (anchors.Length > 0)
            Check(anchors.Max(item => item.visualHeight) >= anchors.Min(item => item.visualHeight) * 2f,
                "Dressing uses visibly different high and low silhouettes", report, failures);

        Layout layout = File.Exists("Tools/reference-reef-layout.json")
            ? JsonUtility.FromJson<Layout>(File.ReadAllText("Tools/reference-reef-layout.json")) : null;
        foreach (Anchor anchor in anchors)
        {
            Vector2 rootPosition = anchor.component.transform.position;
            // A foreground plane may translate, so compare its authored position after removing that plane's live parallax offset.
            foreach (ReferenceReefDepth depth in depths)
                foreach (ReferenceReefDepth.Layer layer in depth.layers ?? new ReferenceReefDepth.Layer[0])
                    if (layer != null && layer.root != null &&
                        (anchor.component.transform == layer.root || anchor.component.transform.IsChildOf(layer.root)))
                        rootPosition -= (Vector2)(layer.root.position - layer.origin);
            Check(Mathf.Abs(rootPosition.x - anchor.surface.x) <= 0.2f &&
                Mathf.Abs(rootPosition.y - (anchor.surface.y - 0.08f)) <= 0.2f,
                anchor.component.name + " root sits on its recorded surface", report, failures);
            RaycastHit2D[] supports = Physics2D.RaycastAll(anchor.surface + Vector2.up * 0.2f, Vector2.down, 0.5f, world.terrainLayers);
            Check(supports.Any(hit => hit.collider != null && !hit.collider.isTrigger &&
                Mathf.Abs(hit.point.y - anchor.surface.y) <= 0.3f),
                anchor.component.name + " has terrain support within 0.3 units", report, failures);
            if (layout != null && layout.start != null && layout.pixelsPerUnit > 0 && layout.passages != null)
            {
                Vector2 pixel = new Vector2(layout.start.x + anchor.surface.x * layout.pixelsPerUnit,
                    layout.start.y - anchor.surface.y * layout.pixelsPerUnit);
                Passage occupied = layout.passages.FirstOrDefault(passage =>
                    new Rect(passage.x, passage.y, passage.width, passage.height).Contains(pixel));
                Check(occupied == null, anchor.component.name + " root avoids authored passage rectangles" +
                    (occupied == null ? "" : ": " + occupied.name), report, failures);
            }
            report.AppendLine("ANCHOR: " + anchor.region + " / " + anchor.component.name +
                "; surface=" + anchor.surface.ToString("F3") + "; height=" + anchor.visualHeight.ToString("F2") +
                "; foreground=" + anchor.foreground);
        }

        var sprites = anchors.SelectMany(item => item.component.GetComponentsInChildren<SpriteRenderer>(true))
            .Where(item => item.sprite != null).Distinct().ToArray();
        Check(sprites.Length > 0, "Authored clusters reference actual sprite assets: " + sprites.Length, report, failures);
        foreach (var group in sprites.GroupBy(item => AssetDatabase.GetAssetPath(item.sprite)).OrderBy(item => item.Key))
            report.AppendLine("SOURCE ASSET: " + group.Key + "; sprite instances=" + group.Count());
    }

    private static void Frame(ReferenceReefWorld world, ReferenceReefDepth[] depths, Transform player,
        Rigidbody2D body, Vector2 chosen, int width, int height, float z)
    {
        player.position = new Vector3(chosen.x, chosen.y, z);
        if (body != null) body.position = chosen;
        Physics2D.SyncTransforms();
        world.ResetSafePosition();
        world.overview = false;
        world.targetCamera.aspect = width / (float)height;
        world.targetCamera.ResetProjectionMatrix();
        world.FrameCamera(true);
        foreach (ReferenceReefDepth depth in depths) depth.Refresh();
    }

    private static bool NearestClear(Vector2 desired, ReferenceReefWorld world, out Vector2 chosen)
    {
        chosen = desired;
        if (Clear(desired, world)) return true;
        float best = float.PositiveInfinity;
        bool found = false;
        for (int y = -12; y <= 12; y++)
            for (int x = -12; x <= 12; x++)
            {
                Vector2 offset = new Vector2(x, y) * 0.25f;
                float distance = offset.sqrMagnitude;
                if (distance > 9f || distance >= best || !Clear(desired + offset, world)) continue;
                best = distance;
                chosen = desired + offset;
                found = true;
            }
        return found;
    }

    private static bool Clear(Vector2 position, ReferenceReefWorld world)
    {
        Rect bounds = world.worldBounds;
        if (position.x - Clearance < bounds.xMin || position.x + Clearance > bounds.xMax ||
            position.y - Clearance < bounds.yMin || position.y + Clearance > bounds.yMax) return false;
        int count = Physics2D.OverlapCircleNonAlloc(position, Clearance, Overlaps, world.terrainLayers);
        for (int i = 0; i < count; i++)
            if (Overlaps[i] != null && Overlaps[i].enabled && !Overlaps[i].isTrigger) return false;
        return count < Overlaps.Length;
    }

    private static Collider2D[] Terrain(Scene scene, ReferenceReefWorld world)
    {
        return UnityEngine.Object.FindObjectsOfType<Collider2D>().Where(item => item.gameObject.scene == scene &&
            item.enabled && item.gameObject.activeInHierarchy && !item.isTrigger &&
            (world.terrainLayers.value & (1 << item.gameObject.layer)) != 0).ToArray();
    }

    private static void VerifyBounds(Camera camera, Rect bounds, string view, StringBuilder report, List<string> failures)
    {
        float horizontal = camera.orthographicSize * camera.aspect;
        float vertical = camera.orthographicSize;
        Vector3 p = camera.transform.position;
        Check(p.x - horizontal >= bounds.xMin - Tolerance && p.x + horizontal <= bounds.xMax + Tolerance &&
            p.y - vertical >= bounds.yMin - Tolerance && p.y + vertical <= bounds.yMax + Tolerance,
            view + " camera stays within the original world image", report, failures);
    }

    private static void VerifyPlayer(Transform player, Camera camera, string view, StringBuilder report, List<string> failures)
    {
        SpriteRenderer[] sprites = player.GetComponentsInChildren<SpriteRenderer>(true).Where(item =>
            item.enabled && item.gameObject.activeInHierarchy && item.sprite != null &&
            item.name.StartsWith("Melvin", StringComparison.OrdinalIgnoreCase)).ToArray();
        Check(sprites.Length > 0, view + " retains an enabled protagonist sprite", report, failures);
        if (sprites.Length == 0) return;
        Bounds visual = sprites[0].bounds;
        foreach (SpriteRenderer sprite in sprites) visual.Encapsulate(sprite.bounds);
        float width = visual.size.x / (2f * camera.orthographicSize) * 720f;
        Check(width >= 48f, view + " protagonist width at 720px height >=48px: " + width.ToString("F1"), report, failures);
        Vector3 viewport = camera.WorldToViewportPoint(visual.center);
        Check(viewport.x >= 0.05f && viewport.x <= 0.95f && viewport.y >= 0.05f && viewport.y <= 0.95f && viewport.z > 0,
            view + " protagonist stays inside the camera view", report, failures);
        Check(sprites.All(item => item.color.a > 0.01f && (camera.cullingMask & (1 << item.gameObject.layer)) != 0),
            view + " protagonist alpha and camera visibility are preserved", report, failures);
    }

    private static void Capture(Camera camera, string path, int width, int height, StringBuilder report)
    {
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            report.AppendLine("CAPTURE: " + path + " (" + width + " x " + height + ")");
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
