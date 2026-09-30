using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Checks the imported reef against its actual physics geometry and camera.</summary>
public static class ReferenceReefValidation
{
    private const string Output = "ArtDirection/reference-reef-v01/";
    private const float Clearance = 0.6f;
    private const float GridStep = 0.5f;
    private const float SearchRadius = 3f;
    private const int CaptureWidth = 1672;
    private const int CaptureHeight = 941;
    private static readonly Collider2D[] Overlaps = new Collider2D[32];
    private static readonly RaycastHit2D[] CastHits = new RaycastHit2D[32];

    [Serializable]
    private sealed class Route
    {
        public string name;
        public Vector2 referencePixel;
        public Vector2 requestedWorld;
        public Vector2 nearestOpenWorld;
        public float adjustmentDistance;
        public bool resolved;
        public bool reachable;
        public Vector2[] path;
    }

    [Serializable]
    private sealed class RouteReport
    {
        public float clearanceRadius;
        public float gridStep;
        public int openCells;
        public int reachableCells;
        public Route[] routes;
    }

    private sealed class NavigationGrid
    {
        public Rect bounds;
        public int width;
        public int height;
        public bool[] open;
        public int[] parent;
        public int visited;
        public int mask;

        public Vector2 Point(int index)
        {
            return new Vector2(bounds.xMin + (index % width + 0.5f) * GridStep,
                bounds.yMin + (index / width + 0.5f) * GridStep);
        }

        public int NearestOpen(Vector2 desired, float radius)
        {
            float minimum = radius * radius;
            int result = -1;
            for (int i = 0; i < open.Length; i++)
            {
                if (!open[i]) continue;
                float distance = (Point(i) - desired).sqrMagnitude;
                if (distance > minimum) continue;
                minimum = distance;
                result = i;
            }
            return result;
        }

        public void Flood(int start)
        {
            var queue = new Queue<int>();
            parent[start] = start;
            queue.Enqueue(start);
            visited = 1;
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                int x = current % width;
                int y = current / width;
                if (x > 0) Visit(current, current - 1, queue);
                if (x + 1 < width) Visit(current, current + 1, queue);
                if (y > 0) Visit(current, current - width, queue);
                if (y + 1 < height) Visit(current, current + width, queue);
            }
        }

        private void Visit(int from, int to, Queue<int> queue)
        {
            if (!open[to] || parent[to] >= 0) return;
            Vector2 delta = Point(to) - Point(from);
            int count = Physics2D.CircleCastNonAlloc(Point(from), Clearance, delta.normalized,
                CastHits, delta.magnitude, mask);
            for (int i = 0; i < count; i++)
                if (CastHits[i].collider != null && !CastHits[i].collider.isTrigger) return;
            parent[to] = from;
            visited++;
            queue.Enqueue(to);
        }

        public Vector2[] Path(int destination)
        {
            if (parent[destination] < 0) return new Vector2[0];
            var reversed = new List<Vector2>();
            int current = destination;
            while (parent[current] != current)
            {
                reversed.Add(Point(current));
                current = parent[current];
            }
            reversed.Add(Point(current));
            reversed.Reverse();
            // Preserve each turn and both endpoints; straight runs need only their ends.
            var simplified = new List<Vector2>();
            for (int i = 0; i < reversed.Count; i++)
            {
                if (i == 0 || i == reversed.Count - 1 ||
                    (reversed[i] - reversed[i - 1]).normalized !=
                    (reversed[i + 1] - reversed[i]).normalized)
                    simplified.Add(reversed[i]);
            }
            return simplified.ToArray();
        }
    }

    public static void Verify()
    {
        if (EditorApplication.isPlaying && !EditorApplication.isPaused)
            throw new InvalidOperationException("Pause Play Mode before verifying reef geometry.");

        Directory.CreateDirectory(Output);
        var report = new StringBuilder();
        var failures = new List<string>();
        report.AppendLine("Reference reef validation — " + DateTime.UtcNow.ToString("o"));
        Scene scene = SceneManager.GetActiveScene();
        report.AppendLine("Scene: " + scene.path);
        var world = Resources.FindObjectsOfTypeAll<ReferenceReefWorld>()
            .FirstOrDefault(value => value.gameObject.scene == scene && value.gameObject.activeInHierarchy);
        if (world == null)
        {
            File.WriteAllText(Output + "validation.txt", report + "FAIL: Active ReferenceReefWorld is missing.\n");
            throw new InvalidOperationException("Active ReferenceReefWorld is missing.");
        }

        try
        {
            Check(world.targetCamera != null && world.targetCamera.orthographic,
                "Orthographic gameplay camera is assigned", report, failures);
            Check(world.playerMovement != null, "Existing player movement is assigned", report, failures);
            foreach (string oldName in new[] { "Tile Map Bound", "Tile Map Design", "Scenery" })
                Check(!scene.GetRootGameObjects().Any(root => root.name == oldName && root.activeInHierarchy),
                    "Old environment disabled: " + oldName, report, failures);

            GameObject reef = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Reference Reef - Playable Ruins");
            Check(reef != null && reef.activeInHierarchy, "Playable reef root exists", report, failures);
            Rect bounds = world.worldBounds;
            int mask = world.terrainLayers.value;
            Check(bounds.width > 0 && bounds.height > 0, "World bounds have positive area", report, failures);
            Check((mask & (1 << 9)) != 0, "Navigation queries include terrain layer 9", report, failures);
            report.AppendLine("World bounds: " + bounds + "; terrain layer mask=" + mask);
            Physics2D.SyncTransforms();
            var colliders = UnityEngine.Object.FindObjectsOfType<Collider2D>()
                .Where(collider => collider.gameObject.scene == scene && collider.enabled &&
                    collider.gameObject.activeInHierarchy && !collider.isTrigger &&
                    (mask & (1 << collider.gameObject.layer)) != 0).ToArray();
            Check(colliders.Length > 4, "Physical terrain colliders found: " + colliders.Length, report, failures);
            Check(colliders.All(collider => collider.CompareTag("Bound")),
                "All terrain colliders use Bound tag", report, failures);
            VerifyBoundary(colliders, bounds, report, failures);

            if (bounds.width > 0 && bounds.height > 0 && mask != 0)
                VerifyRoutes(world, bounds, mask, report, failures);
            if (world.targetCamera != null && world.playerMovement != null)
                VerifyCameraAndCapture(world, report, failures);
        }
        catch (Exception exception)
        {
            failures.Add(exception.Message);
            report.AppendLine("FAIL: " + exception);
        }
        finally
        {
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + failures.Count + " checks)");
            File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures.Count > 0)
            throw new InvalidOperationException("Reef validation failed: " + string.Join("; ", failures) +
                ". See " + Output + "validation.txt");
        Debug.Log("Reef physics routes, boundaries and camera coverage verified. Report: " + Output + "validation.txt");
    }

    private static void Check(bool pass, string description, StringBuilder report, List<string> failures)
    {
        report.AppendLine((pass ? "PASS: " : "FAIL: ") + description);
        if (!pass) failures.Add(description);
    }

    private static void VerifyBoundary(Collider2D[] colliders, Rect world, StringBuilder report, List<string> failures)
    {
        // Four enclosing BoxCollider2Ds must cover the full length of their respective sides.
        var boxes = colliders.OfType<BoxCollider2D>().ToArray();
        float tolerance = 0.1f;
        bool left = boxes.Any(collider => collider.bounds.min.x <= world.xMin + tolerance &&
            collider.bounds.max.x >= world.xMin - tolerance && collider.bounds.min.y <= world.yMin + tolerance &&
            collider.bounds.max.y >= world.yMax - tolerance);
        bool right = boxes.Any(collider => collider.bounds.min.x <= world.xMax + tolerance &&
            collider.bounds.max.x >= world.xMax - tolerance && collider.bounds.min.y <= world.yMin + tolerance &&
            collider.bounds.max.y >= world.yMax - tolerance);
        bool bottom = boxes.Any(collider => collider.bounds.min.y <= world.yMin + tolerance &&
            collider.bounds.max.y >= world.yMin - tolerance && collider.bounds.min.x <= world.xMin + tolerance &&
            collider.bounds.max.x >= world.xMax - tolerance);
        bool top = boxes.Any(collider => collider.bounds.min.y <= world.yMax + tolerance &&
            collider.bounds.max.y >= world.yMax - tolerance && collider.bounds.min.x <= world.xMin + tolerance &&
            collider.bounds.max.x >= world.xMax - tolerance);
        Check(left && right && bottom && top,
            "Four outer bounds: left=" + left + ", right=" + right + ", bottom=" + bottom + ", top=" + top,
            report, failures);
    }

    private static Vector2 PixelToWorld(Vector2 pixel)
    {
        return new Vector2((pixel.x - 320f) / 16f, (225f - pixel.y) / 16f);
    }

    private static void VerifyRoutes(ReferenceReefWorld world, Rect bounds, int mask, StringBuilder report, List<string> failures)
    {
        var grid = new NavigationGrid
        {
            bounds = bounds,
            width = Mathf.CeilToInt(bounds.width / GridStep),
            height = Mathf.CeilToInt(bounds.height / GridStep),
            mask = mask
        };
        grid.open = new bool[grid.width * grid.height];
        grid.parent = new int[grid.open.Length];
        int openCount = 0;
        for (int i = 0; i < grid.open.Length; i++)
        {
            grid.parent[i] = -1;
            Vector2 point = grid.Point(i);
            if (!bounds.Contains(point)) continue;
            int count = Physics2D.OverlapCircleNonAlloc(point, Clearance, Overlaps, mask);
            bool free = true;
            for (int j = 0; j < count; j++)
                if (Overlaps[j] != null && !Overlaps[j].isTrigger) { free = false; break; }
            grid.open[i] = free;
            if (free) openCount++;
        }

        Vector2[] pixels =
        {
            new Vector2(320,225), new Vector2(580,100), new Vector2(915,130),
            new Vector2(1150,260), new Vector2(1440,150), new Vector2(1605,410),
            new Vector2(1560,490), new Vector2(1510,855), new Vector2(1280,710),
            new Vector2(960,800), new Vector2(600,620), new Vector2(450,780),
            new Vector2(250,720), new Vector2(120,615), new Vector2(125,795),
            new Vector2(1510,690), new Vector2(430,870), new Vector2(1400,410)
        };
        string[] names =
        {
            "Spawn", "Upper west", "Upper centre", "Coral shelf", "Upper east",
            "Eastern arch", "Eastern middle", "Deep east", "Lower east passage", "Central abyss",
            "Middle west passage", "Lower west passage", "Deep west", "Western cavern", "Bottom west cavern",
            "Bone chamber", "Lowest west grotto", "East broad arch"
        };
        int start = grid.NearestOpen(PixelToWorld(pixels[0]), SearchRadius);
        Check(start >= 0, "Spawn has a clearance-safe water position within 3 units", report, failures);
        if (start >= 0) grid.Flood(start);

        var routes = new List<Route>();
        int reached = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            var route = new Route
            {
                name = names[i], referencePixel = pixels[i], requestedWorld = PixelToWorld(pixels[i]),
                path = new Vector2[0]
            };
            int index = grid.NearestOpen(route.requestedWorld, SearchRadius);
            route.resolved = index >= 0;
            if (route.resolved)
            {
                route.nearestOpenWorld = grid.Point(index);
                route.adjustmentDistance = Vector2.Distance(route.requestedWorld, route.nearestOpenWorld);
                route.reachable = grid.parent[index] >= 0;
                route.path = grid.Path(index);
                if (route.reachable) reached++;
                Check(route.reachable, route.name + " reachable; pixel=" + route.referencePixel +
                    "; water=" + route.nearestOpenWorld + "; adjustment=" + route.adjustmentDistance.ToString("F2"),
                    report, failures);
            }
            else
                report.AppendLine("SKIP: " + route.name + " has no clearance-safe water within 3 units of " + route.requestedWorld);
            routes.Add(route);
        }
        Check(reached >= 10, "At least 10 requested water pockets reachable: " + reached, report, failures);
        Check(routes.Any(route => route.reachable && route.referencePixel.x <= 450 && route.referencePixel.y >= 700),
            "A deep western cavern connects to spawn", report, failures);
        Check(routes.Any(route => route.reachable && route.referencePixel.x >= 1280 && route.referencePixel.y >= 700),
            "A deep eastern cavern connects to spawn", report, failures);
        Check(routes.Any(route => route.reachable && route.name == "Central abyss"),
            "Central abyss connects to spawn", report, failures);
        report.AppendLine("Clearance radius=" + Clearance + "; grid step=" + GridStep + "; open cells=" + openCount +
            "; reachable cells=" + grid.visited + "; every traversed grid edge passed a CircleCast.");
        File.WriteAllText(Output + "navigation-paths.json", JsonUtility.ToJson(new RouteReport
        {
            clearanceRadius = Clearance, gridStep = GridStep, openCells = openCount,
            reachableCells = grid.visited, routes = routes.ToArray()
        }, true));
    }

    private static void VerifyCameraAndCapture(ReferenceReefWorld world, StringBuilder report, List<string> failures)
    {
        Camera camera = world.targetCamera;
        Transform player = world.playerMovement.transform;
        Vector3 savedPlayer = player.position;
        Vector3 savedCamera = camera.transform.position;
        Quaternion savedRotation = camera.transform.rotation;
        float savedSize = camera.orthographicSize;
        bool savedOverview = world.overview;
        try
        {
            camera.aspect = CaptureWidth / (float)CaptureHeight;
            world.overview = false;
            Rect bounds = world.worldBounds;
            Vector2[] corners =
            {
                new Vector2(bounds.xMin, bounds.yMin), new Vector2(bounds.xMin, bounds.yMax),
                new Vector2(bounds.xMax, bounds.yMax), new Vector2(bounds.xMax, bounds.yMin)
            };
            foreach (Vector2 corner in corners)
            {
                player.position = new Vector3(corner.x, corner.y, savedPlayer.z);
                world.FrameCamera(true);
                float halfHeight = camera.orthographicSize;
                float halfWidth = halfHeight * camera.aspect;
                bool covered = camera.transform.position.x - halfWidth >= bounds.xMin - 0.05f &&
                    camera.transform.position.x + halfWidth <= bounds.xMax + 0.05f &&
                    camera.transform.position.y - halfHeight >= bounds.yMin - 0.05f &&
                    camera.transform.position.y + halfHeight <= bounds.yMax + 0.05f;
                Check(covered, "Play camera stays inside map at corner " + corner +
                    "; camera=" + camera.transform.position + "; size=" + halfHeight, report, failures);
            }

            player.position = new Vector3(0, 0, savedPlayer.z);
            world.FrameCamera(true);
            Capture(camera, Output + "gameplay-spawn.png", report);
            world.overview = true;
            world.FrameCamera(true);
            Vector3 lower = camera.WorldToViewportPoint(new Vector3(bounds.xMin, bounds.yMin, 0));
            Vector3 upper = camera.WorldToViewportPoint(new Vector3(bounds.xMax, bounds.yMax, 0));
            Check(lower.x >= -0.005f && lower.y >= -0.005f && upper.x <= 1.005f && upper.y <= 1.005f,
                "Overview shows entire map; lower=" + lower + "; upper=" + upper, report, failures);
            Capture(camera, Output + "overview.png", report);
        }
        finally
        {
            player.position = savedPlayer;
            world.overview = savedOverview;
            camera.transform.position = savedCamera;
            camera.transform.rotation = savedRotation;
            camera.orthographicSize = savedSize;
            camera.ResetAspect();
            Physics2D.SyncTransforms();
            SceneView.RepaintAll();
        }
        report.AppendLine("Player position, overview mode and camera transform/size/aspect restored.");
    }

    private static void Capture(Camera camera, string path, StringBuilder report)
    {
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            report.AppendLine("CAPTURE: " + path + " (" + CaptureWidth + " × " + CaptureHeight + ")");
        }
        catch (Exception exception)
        {
            report.AppendLine("CAPTURE WARNING: " + path + ": " + exception.Message);
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
