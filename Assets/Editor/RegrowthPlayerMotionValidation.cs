#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Runs the real visual integrator on isolated art objects, never on the live game.
public static class RegrowthPlayerMotionValidation
{
    const string Output = "ArtDirection/player-redesign-v03/swim-motion/";
    const float Speed = 4f;
    const float Pixel = 1f / 64f;

    struct SurfaceSample
    {
        public int a, b, c;
        public Vector3 weights;
        public Vector3 rest;
        public Vector3 Position(Vector3[] vertices)
        { return vertices[a] * weights.x + vertices[b] * weights.y + vertices[c] * weights.z; }
    }

    sealed class Probe
    {
        public RegrowthPlayerVisual visual;
        public Mesh mesh;
        public SurfaceSample[] samples;
        public Vector3[] Rest
        {
            get
            {
                Sprite sprite = visual.CurrentBodySprite;
                return mesh.uv.Select(uv => new Vector3(
                    (uv.x * sprite.texture.width - sprite.rect.x - sprite.pivot.x) / sprite.pixelsPerUnit,
                    (uv.y * sprite.texture.height - sprite.rect.y - sprite.pivot.y) / sprite.pixelsPerUnit, 0)).ToArray();
            }
        }
        public Vector3[] Vertices { get { return mesh.vertices; } }
    }

    [MenuItem("Tools/Codex/Player Art/Verify Underwater Motion")]
    public static void Verify()
    {
        RequireEditMode();
        RegrowthPlayerArt art = LoadArt();
        Scene active = SceneManager.GetActiveScene();
        bool dirty = active.isDirty;
        Scene preview = EditorSceneManager.NewPreviewScene();
        var report = new StringBuilder("Underwater player motion verification - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        try
        {
            for (int count = 4; count <= 8; count++)
            {
                Probe idle = CreateProbe(preview, art, count);
                Probe up = CreateProbe(preview, art, count);
                Probe down = CreateProbe(preview, art, count);
                Advance(idle, art, count, 60, 2, time => Vector2.zero);
                Advance(up, art, count, 60, 2, time => Vector2.up * Speed);
                Advance(down, art, count, 60, 2, time => Vector2.down * Speed);
                Vector3[] still = idle.Vertices, rising = up.Vertices, falling = down.Vertices;
                Vector3 upDelta = MeanDisplacement(up.samples, still, rising);
                Vector3 downDelta = MeanDisplacement(down.samples, still, falling);
                float moved = MaximumDisplacement(up.samples, rising, falling);
                Check(up.samples.Length > 8 && upDelta.y < -Pixel * .2f && downDelta.y > Pixel * .2f,
                    count + " arms: painted edges trail up/down swimming in opposite directions; up=" +
                    upDelta.y.ToString("F4") + ", down=" + downDelta.y.ToString("F4"), report, failures);
                Check(moved > Pixel,
                    count + " arms: visible silhouette changes by " + (moved / Pixel).ToString("F2") + " pixels", report, failures);
                SurfaceSample[] upperTips = up.samples.Where(sample => sample.rest.y > art.headLockY &&
                    Mathf.Abs(sample.rest.x) > .7f).ToArray();
                Check(upperTips.Length > 0 && MaximumDisplacement(upperTips, rising, falling) > Pixel,
                    count + " arms: upper curled tips also respond above the old horizontal freeze line", report, failures);
                Vector3[] rest = up.Rest;
                int[] head = Enumerable.Range(0, rest.Length).Where(index => ProtectedHead(rest[index], art)).ToArray();
                Check(head.Length > 0 && head.All(index => (rising[index] - rest[index]).sqrMagnitude < .0000001f &&
                    (falling[index] - rest[index]).sqrMagnitude < .0000001f),
                    count + " arms: head remains fixed inside the protected ellipse", report, failures);
                Check(up.visual.FaceRenderer.transform.localPosition == idle.visual.FaceRenderer.transform.localPosition &&
                    down.visual.FaceRenderer.transform.localPosition == idle.visual.FaceRenderer.transform.localPosition,
                    count + " arms: facial overlay remains attached", report, failures);
                Check(up.visual.CurrentVisibleTentacles == count && down.visual.CurrentVisibleTentacles == count &&
                    up.visual.CurrentBodySprite == art.bodyForms[count],
                    count + " arms: motion preserves selected silhouette", report, failures);
                bool validUp = ValidMesh(up.mesh), validDown = ValidMesh(down.mesh);
                if (!validUp) report.AppendLine("MOTION FOLD DIAGNOSTIC: count=" + count + ", swim=up\n" +
                    InvalidTriangleDetails(up.mesh, up.visual.CurrentBodySprite));
                if (!validDown) report.AppendLine("MOTION FOLD DIAGNOSTIC: count=" + count + ", swim=down\n" +
                    InvalidTriangleDetails(down.mesh, down.visual.CurrentBodySprite));
                Check(validUp && validDown,
                    count + " arms: all mesh vertices are finite and triangles keep their winding", report, failures);
                Vector3[] before = up.Vertices;
                for (int repeat = 0; repeat < 20; repeat++)
                    up.visual.ConfigureMotionPreview(art, count, 2, Vector2.up * Speed);
                Check(MaximumDistance(before, up.Vertices) < .000001f,
                    count + " arms: repeated rendering at paused time does not advance motion", report, failures);
            }

            Probe right = CreateProbe(preview, art, 8), left = CreateProbe(preview, art, 8);
            Probe flipped = CreateProbe(preview, art, 8), flippedLeft = CreateProbe(preview, art, 8);
            Advance(right, art, 8, 60, 2, time => Vector2.right * Speed);
            Advance(left, art, 8, 60, 2, time => Vector2.left * Speed);
            Advance(flipped, art, 8, 60, 2, time => Vector2.right * Speed, true);
            Advance(flippedLeft, art, 8, 60, 2, time => Vector2.left * Speed, true);
            // Opposite velocities have equal speed and flutter phase. Subtract them
            // to isolate drag without treating a different idle wave as flip error.
            float ordinaryX = MeanDisplacement(right.samples, left.Vertices, right.Vertices).x * .5f;
            float mirroredX = -MeanDisplacement(flipped.samples, flippedLeft.Vertices, flipped.Vertices).x * .5f;
            Check(ordinaryX < -Pixel * .2f && mirroredX < -Pixel * .2f && Mathf.Abs(ordinaryX - mirroredX) < Pixel,
                "Mirroring preserves world-space drag direction; normal=" + ordinaryX.ToString("F4") +
                ", mirrored=" + mirroredX.ToString("F4"), report, failures);

            Probe slow = CreateProbe(preview, art, 8), fast = CreateProbe(preview, art, 8);
            Func<float, Vector2> profile = time => time < .75f ? Vector2.up * Speed :
                time < 1.5f ? Vector2.down * Speed : Vector2.zero;
            Advance(slow, art, 8, 30, 2, profile);
            Advance(fast, art, 8, 120, 2, profile);
            float frameDifference = MaximumDisplacement(slow.samples, slow.Vertices, fast.Vertices);
            Check(frameDifference < Pixel * 1.5f,
                "30 FPS and 120 FPS follow the same acceleration/reversal/coast profile; max visible error=" +
                (frameDifference / Pixel).ToString("F3") + " pixels", report, failures);

            Probe coast = CreateProbe(preview, art, 8), baseline = CreateProbe(preview, art, 8);
            float afterStop = 0, late = 0, starting = 0;
            float paintedAfterStop = 0;
            bool crossed = false;
            bool validThroughout = true;
            for (int step = 0; step <= 240; step++)
            {
                float time = step / 60f;
                coast.visual.ConfigureMotionPreview(art, 8, time, time <= 1 ? Vector2.up * Speed : Vector2.zero);
                baseline.visual.ConfigureMotionPreview(art, 8, time, Vector2.zero);
                Vector3 offset = MeanDisplacement(coast.samples, baseline.Vertices, coast.Vertices);
                Vector2 drag = FluidOffset(coast.visual);
                if (step == 60) starting = drag.y;
                if (step == 66) { afterStop = drag.y; paintedAfterStop = offset.magnitude; }
                if (step > 66 && drag.y > Pixel * .05f) crossed = true;
                if (step == 240) late = drag.magnitude;
                validThroughout &= ValidMesh(coast.mesh);
            }
            Check(Mathf.Abs(afterStop) > Pixel * .25f && Mathf.Abs(afterStop) > Mathf.Abs(starting) * .1f &&
                paintedAfterStop > Pixel * .25f && late < Pixel * .1f,
                "Stopping retains a short water-drag follow-through, then settles; at+0.1s=" +
                afterStop.ToString("F4") + ", at+3s=" + late.ToString("F4") +
                ", crossed neutral=" + crossed, report, failures);
            Check(validThroughout, "Mesh stays finite and unfolded throughout acceleration, stop and coast", report, failures);
            Probe reversal = CreateProbe(preview, art, 8);
            bool reversalValid = true;
            for (int step = 0; step <= 180; step++)
            {
                float time = step / 60f;
                Vector2 velocity = time < .75f ? Vector2.up * Speed : time < 1.5f ? Vector2.down * Speed :
                    time < 1.75f ? Vector2.right * 16f : Vector2.zero;
                reversal.visual.ConfigureMotionPreview(art, 8, time, velocity);
                reversalValid &= ValidMesh(reversal.mesh);
            }
            Check(reversalValid, "Mesh stays finite and unfolded throughout reversal and a full-speed dash", report, failures);
            Check(SceneManager.GetActiveScene() == active && active.isDirty == dirty,
                "Active scene and its unsaved status were preserved", report, failures);
        }
        catch (Exception error) { failures.Add(error.ToString()); report.AppendLine("FAIL: " + error); }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            Directory.CreateDirectory(Output);
            report.AppendLine("Only isolated preview renderers were created; no gameplay, AI, scene saves or texture importer changes.");
            foreach (string failure in failures) report.AppendLine("DETAIL: " + failure);
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures.Count > 0) throw new InvalidOperationException("Player motion verification failed; see " + Output + "validation.txt");
    }

    [MenuItem("Tools/Codex/Player Art/Capture Underwater Motion")]
    public static void Capture()
    {
        RequireEditMode();
        RegrowthPlayerArt art = LoadArt();
        Scene preview = EditorSceneManager.NewPreviewScene();
        const int width = 900, height = 400, frames = 120, fps = 30;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        Texture2D pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Texture2D sheet = new Texture2D(1800, 400, TextureFormat.RGBA32, false);
        Color32[] sheetPixels = new Color32[1800 * 400];
        int[] contactFrames = { 0, 15, 30, 45, 60, 75, 90, 119 };
        try
        {
            Directory.CreateDirectory(Output + "frames");
            var camera = PreviewObject(preview, "Motion preview camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = preview;
            camera.orthographic = true;
            camera.orthographicSize = 2.1f;
            camera.aspect = width / (float)height;
            camera.transform.position = new Vector3(0, -.2f, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .09f, .12f, 1);
            camera.allowHDR = camera.allowMSAA = false;
            camera.targetTexture = target;
            target.filterMode = FilterMode.Point;
            var actors = new List<Probe>();
            int[] counts = { 4, 6, 8 };
            for (int i = 0; i < counts.Length; i++)
            {
                Probe actor = CreateProbe(preview, art, counts[i]);
                actor.visual.transform.position = new Vector3((i - 1) * 3f, 0, 0);
                actors.Add(actor);
                Label(preview, counts[i] + " ARMS", new Vector3((i - 1) * 3f, -1.65f, -.1f), .08f);
            }
            TextMesh phase = Label(preview, "SWIM UP", new Vector3(0, 1.3f, -.1f), .095f);
            float y = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                float time = frame / (float)fps;
                Vector2 velocity = time < 1.1f ? Vector2.up * Speed : time < 2.2f ? Vector2.down * Speed : Vector2.zero;
                phase.text = time < 1.1f ? "SWIM UP" : time < 2.2f ? "SWIM DOWN" : "COAST / SETTLE";
                if (frame > 0) y += velocity.y / fps * .08f;
                for (int i = 0; i < actors.Count; i++)
                {
                    actors[i].visual.transform.position = new Vector3((i - 1) * 3f, y, 0);
                    actors[i].visual.ConfigureMotionPreview(art, counts[i], time, velocity);
                }
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Output + "frames/frame-" + frame.ToString("D4") + ".png", pixels.EncodeToPNG());
                int cell = Array.IndexOf(contactFrames, frame);
                if (cell >= 0)
                {
                    Color32[] source = pixels.GetPixels32();
                    int left = (cell % 4) * 450, bottom = (1 - cell / 4) * 200;
                    for (int row = 0; row < 200; row++) for (int column = 0; column < 450; column++)
                        sheetPixels[(bottom + row) * 1800 + left + column] = source[row * 2 * width + column * 2];
                }
            }
            sheet.SetPixels32(sheetPixels);
            sheet.Apply();
            File.WriteAllBytes(Output + "motion-contact-sheet.png", sheet.EncodeToPNG());
            File.WriteAllText(Output + "capture.txt", "120 PNG frames, 900x400, 30 FPS, 4 seconds.\n" +
                "Frames: frames/frame-%04d.png\nFour, six and eight arms use the actual runtime motion integrator.\n" +
                "0-1.1s swim up; 1.1-2.2s swim down; 2.2-4s coast and settle.\n");
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(sheet);
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    static Probe CreateProbe(Scene scene, RegrowthPlayerArt art, int count)
    {
        GameObject actor = PreviewObject(scene, count + " arm motion probe");
        actor.AddComponent<SpriteRenderer>();
        var visual = actor.AddComponent<RegrowthPlayerVisual>();
        visual.ConfigurePreview(art, count, 0);
        visual.ResetMotionPreview();
        visual.ConfigureMotionPreview(art, count, 0, Vector2.zero);
        var probe = new Probe { visual = visual, mesh = visual.BodyRenderer.GetComponent<MeshFilter>().sharedMesh };
        probe.samples = VisibleBoundarySamples(probe, art);
        return probe;
    }

    static void Advance(Probe probe, RegrowthPlayerArt art, int count, int fps, float seconds,
        Func<float, Vector2> velocity, bool flip = false)
    {
        probe.visual.ResetMotionPreview();
        for (int step = 0; step <= Mathf.RoundToInt(seconds * fps); step++)
        {
            float time = step / (float)fps;
            probe.visual.ConfigureMotionPreview(art, count, time, velocity(time), flip);
        }
    }

    static SurfaceSample[] VisibleBoundarySamples(Probe probe, RegrowthPlayerArt art)
    {
        Sprite sprite = probe.visual.CurrentBodySprite;
        var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            decoded.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)));
            Color32[] pixels = decoded.GetPixels32();
            Vector2[] uv = probe.mesh.uv;
            int[] triangles = probe.mesh.triangles;
            const int bins = 32;
            var triangleBins = new Dictionary<int, List<int>>();
            for (int triangle = 0; triangle < triangles.Length; triangle += 3)
            {
                Vector2 a = uv[triangles[triangle]], b = uv[triangles[triangle + 1]], c = uv[triangles[triangle + 2]];
                int left = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(Mathf.Min(a.x, b.x), c.x) * bins), 0, bins - 1);
                int right = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(Mathf.Max(a.x, b.x), c.x) * bins), 0, bins - 1);
                int bottom = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(Mathf.Min(a.y, b.y), c.y) * bins), 0, bins - 1);
                int top = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(Mathf.Max(a.y, b.y), c.y) * bins), 0, bins - 1);
                for (int row = bottom; row <= top; row++) for (int column = left; column <= right; column++)
                {
                    int key = row * bins + column;
                    List<int> candidates;
                    if (!triangleBins.TryGetValue(key, out candidates)) triangleBins[key] = candidates = new List<int>();
                    candidates.Add(triangle);
                }
            }
            var result = new List<SurfaceSample>();
            for (int y = 2; y < decoded.height - 2; y += 2) for (int x = 2; x < decoded.width - 2; x += 2)
            {
                int pixel = y * decoded.width + x;
                if (pixels[pixel].a < 100) continue;
                bool boundary = pixels[pixel - 2].a < 100 || pixels[pixel + 2].a < 100 ||
                    pixels[pixel - decoded.width * 2].a < 100 || pixels[pixel + decoded.width * 2].a < 100;
                Vector3 rest = new Vector3((x + .5f - sprite.pivot.x) / sprite.pixelsPerUnit,
                    (y + .5f - sprite.pivot.y) / sprite.pixelsPerUnit, 0);
                if (!boundary || HeadNorm(rest, art) < 1.12f) continue;
                float u = (x + .5f) / decoded.width, v = (y + .5f) / decoded.height;
                int key = Mathf.Clamp(Mathf.FloorToInt(v * bins), 0, bins - 1) * bins +
                    Mathf.Clamp(Mathf.FloorToInt(u * bins), 0, bins - 1);
                List<int> candidates;
                if (!triangleBins.TryGetValue(key, out candidates)) continue;
                foreach (int triangle in candidates)
                {
                    int a = triangles[triangle], b = triangles[triangle + 1], c = triangles[triangle + 2];
                    Vector2 ab = uv[b] - uv[a], ac = uv[c] - uv[a], ap = new Vector2(u, v) - uv[a];
                    float determinant = ab.x * ac.y - ab.y * ac.x;
                    if (Mathf.Abs(determinant) < .0000000001f) continue;
                    float wb = (ap.x * ac.y - ap.y * ac.x) / determinant;
                    float wc = (ab.x * ap.y - ab.y * ap.x) / determinant;
                    float wa = 1 - wb - wc;
                    if (wa < -.00001f || wb < -.00001f || wc < -.00001f) continue;
                    result.Add(new SurfaceSample { a = a, b = b, c = c, weights = new Vector3(wa, wb, wc), rest = rest });
                    break;
                }
            }
            return result.ToArray();
        }
        finally { Object.DestroyImmediate(decoded); }
    }

    static float HeadNorm(Vector3 point, RegrowthPlayerArt art)
    { return new Vector2(point.x / .70f, (point.y - (art.headLockY + .39f)) / .78f).magnitude; }
    static bool ProtectedHead(Vector3 point, RegrowthPlayerArt art) { return HeadNorm(point, art) <= .90f; }
    static Vector2 FluidOffset(RegrowthPlayerVisual visual)
    { return (Vector2)typeof(RegrowthPlayerVisual).GetField("fluidOffset", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(visual); }
    static Vector3 MeanDisplacement(SurfaceSample[] samples, Vector3[] before, Vector3[] after)
    {
        Vector3 sum = Vector3.zero;
        foreach (SurfaceSample sample in samples) sum += sample.Position(after) - sample.Position(before);
        return samples.Length == 0 ? Vector3.zero : sum / samples.Length;
    }
    static float MaximumDisplacement(SurfaceSample[] samples, Vector3[] before, Vector3[] after)
    {
        float maximum = 0;
        foreach (SurfaceSample sample in samples)
            maximum = Mathf.Max(maximum, (sample.Position(after) - sample.Position(before)).magnitude);
        return maximum;
    }
    static float MaximumDistance(Vector3[] before, Vector3[] after)
    {
        if (before.Length != after.Length) return float.PositiveInfinity;
        float maximum = 0;
        for (int i = 0; i < before.Length; i++) maximum = Mathf.Max(maximum, Vector3.Distance(before[i], after[i]));
        return maximum;
    }
    static bool ValidMesh(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;
        foreach (Vector3 point in vertices)
            if (float.IsNaN(point.x) || float.IsNaN(point.y) || float.IsInfinity(point.x) || float.IsInfinity(point.y)) return false;
        int[] triangles = mesh.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
            if (Vector3.Cross(b - a, c - a).z >= -.0000001f) return false;
        }
        return true;
    }
    static string InvalidTriangleDetails(Mesh mesh, Sprite sprite)
    {
        Vector3[] vertices = mesh.vertices;
        Vector2[] uv = mesh.uv;
        int[] triangles = mesh.triangles;
        for (int index = 0; index < triangles.Length; index += 3)
        {
            Vector3 a = vertices[triangles[index]], b = vertices[triangles[index + 1]], c = vertices[triangles[index + 2]];
            float signedArea = Vector3.Cross(b - a, c - a).z;
            if (!float.IsNaN(signedArea) && !float.IsInfinity(signedArea) && signedArea < -.0000001f) continue;
            var details = new StringBuilder("  triangle=" + (index / 3) + ", signedArea=" + signedArea.ToString("G9") + "\n");
            for (int corner = 0; corner < 3; corner++)
            {
                int vertex = triangles[index + corner];
                Vector2 pixel = Vector2.Scale(uv[vertex], new Vector2(sprite.texture.width, sprite.texture.height));
                Vector2 rest = (pixel - sprite.rect.position - sprite.pivot) / sprite.pixelsPerUnit;
                details.AppendLine("  vertex=" + vertex + ", uv=" + uv[vertex].ToString("F7") +
                    ", pixel=" + pixel.ToString("F3") + ", rest=" + rest.ToString("F6") +
                    ", deformed=" + vertices[vertex].ToString("F6"));
            }
            return details.ToString();
        }
        return "  No invalid triangle found; inspect non-finite vertices.";
    }
    static GameObject PreviewObject(Scene scene, string name)
    {
        var value = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(value, scene);
        return value;
    }
    static TextMesh Label(Scene scene, string value, Vector3 position, float size)
    {
        GameObject root = PreviewObject(scene, value);
        root.transform.position = position;
        var label = root.AddComponent<TextMesh>();
        label.text = value;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.fontSize = 48;
        label.characterSize = size;
        label.color = new Color(.75f, .96f, .95f);
        return label;
    }
    static RegrowthPlayerArt LoadArt()
    {
        RegrowthPlayerArt art = AssetDatabase.LoadAssetAtPath<RegrowthPlayerArt>(RegrowthPlayerArtSetup.ArtPath);
        if (art == null || !art.IsComplete) throw new InvalidOperationException("Install complete V3 player art first.");
        return art;
    }
    static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before isolated player motion verification.");
    }
    static void Check(bool condition, string message, StringBuilder report, List<string> failures)
    {
        report.AppendLine((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition) failures.Add(message);
    }
}
#endif
