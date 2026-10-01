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

public static class RegrowthPlayerGrowthValidation
{
    const string Output = "ArtDirection/player-redesign-v03/length-growth/";

    [MenuItem("Tools/Codex/Player Art/Verify Three Second Limb Growth")]
    public static void Verify()
    {
        RequireEditMode();
        RegrowthPlayerArt art = LoadArt();
        Scene scene = EditorSceneManager.NewPreviewScene();
        var report = new StringBuilder("Constant-width individual limb length growth validation - " + DateTime.UtcNow.ToString("o") + "\n");
        var failures = new List<string>();
        try
        {
            // Healing after severing must also animate the reduced one-to-three-arm forms.
            for (int count = 1; count <= 8; count++)
            {
                RegrowthPlayerVisual visual = Create(scene, art, count);
                float[] births = OldBirths();
                Pose(visual, art, count, births);
                Mesh mesh = visual.BodyRenderer.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] complete = mesh.vertices;
                bool[] painted = PaintedVertices(visual.CurrentBodySprite, mesh);
                bool[] paintedTriangles = PaintedTriangles(visual.CurrentBodySprite, mesh);
                int[] triangles = mesh.triangles;
                Vector3 facePosition = visual.FaceRenderer.transform.localPosition;
                bool allStages = true, isolated = true, headFixed = true, visibleChanges = true, fullAtThree = true;
                bool unfolded = true;
                bool connected = true;
                bool widthPreserved = true, lengthIncreases = true, sectionsMeasured = true;
                float maximumWidthError = 0;
                int sectionMeasurements = 0;
                float pixelSize = 1f / visual.CurrentBodySprite.pixelsPerUnit;
                Vector3[] sourceVertices = SourceVertices(visual.CurrentBodySprite, mesh);
                int[] fullComponents = PaintedComponents(PortraitPixels(visual, 256, 256), 256, 256);
                string firstFold = null;
                for (int slot = 0; slot < count; slot++)
                {
                    float previousDistance = float.PositiveInfinity;
                    float previousLength = 0;
                    int ordinal = Enumerable.Range(0, count).First(index => visual.GetPaintedLimbSlot(index) == slot);
                    Vector2 axis = (art.formRigs[count].tips[ordinal] - art.formRigs[count].roots[ordinal]).normalized;
                    Vector2 normal = new Vector2(-axis.y, axis.x);
                    List<CrossSection> sections = MeasureCrossSections(visual, slot, mesh, sourceVertices,
                        paintedTriangles, axis, normal, pixelSize);
                    sectionsMeasured &= sections.Count >= 2;
                    float completeLength = PaintedExtent(visual, slot, complete, painted, axis);
                    for (int age = 0; age <= 3; age++)
                    {
                        births = OldBirths(); births[slot] = 10 - age;
                        Pose(visual, art, count, births);
                        Vector3[] vertices = mesh.vertices;
                        // Interpolate the actual rendered triangle edges at the same painted cross sections.
                        // This observes geometry; it never calls or reproduces the growth deformation formula.
                        foreach (CrossSection section in sections)
                        {
                            float completeWidth = section.Width(complete, normal);
                            float width = section.Width(vertices, normal);
                            float error = Mathf.Abs(width - completeWidth);
                            maximumWidthError = Mathf.Max(maximumWidthError, error);
                            sectionMeasurements++;
                            if (error <= pixelSize + .00001f) continue;
                            if (widthPreserved)
                                report.AppendLine("WIDTH DIAGNOSTIC: count=" + count + ", slot=" + slot + ", age=" + age +
                                    ", full=" + completeWidth.ToString("F6") + ", grown=" + width.ToString("F6") +
                                    ", errorPixels=" + (error / pixelSize).ToString("F3"));
                            widthPreserved = false;
                        }
                        float measuredLength = PaintedExtent(visual, slot, vertices, painted, axis);
                        bool lengthValid = measuredLength + pixelSize * .25f >= previousLength &&
                            (age != 0 || measuredLength < completeLength - pixelSize) &&
                            (age != 3 || Mathf.Abs(measuredLength - completeLength) < .00001f);
                        if (!lengthValid)
                            report.AppendLine("LENGTH DIAGNOSTIC: count=" + count + ", slot=" + slot + ", age=" + age +
                                ", full=" + completeLength.ToString("F6") + ", grown=" + measuredLength.ToString("F6") +
                                ", previous=" + previousLength.ToString("F6"));
                        lengthIncreases &= lengthValid;
                        previousLength = measuredLength;
                        allStages &= Mathf.Abs(visual.GetLimbGrowth(slot) - (.25f + .25f * age)) < .001f;
                        float visibleDistance = 0;
                        int paintedOwned = 0;
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            float difference = Vector3.Distance(vertices[i], complete[i]);
                            int owner = visual.GetVertexLimbSlot(i);
                            if (owner != slot) isolated &= difference < .00001f;
                            if (owner < 0) headFixed &= difference < .00001f;
                            if (owner == slot && painted[i] && visual.GetVertexGrowthWeight(i) > .15f)
                            { paintedOwned++; visibleDistance = Mathf.Max(visibleDistance, difference); }
                        }
                        bool visiblyGrows = paintedOwned > 0 && (age == 3 || visibleDistance > 1f / 64f);
                        if (!visiblyGrows)
                            report.AppendLine("VISIBILITY DIAGNOSTIC: count=" + count + ", slot=" + slot + ", ordinal=" + ordinal +
                                ", age=" + age + ", paintedOwned=" + paintedOwned + ", visibleDistance=" + visibleDistance.ToString("F6") +
                                ", visiblePixels=" + (visibleDistance / pixelSize).ToString("F3") +
                                ", axis=" + axis.ToString("F6"));
                        visibleChanges &= visiblyGrows;
                        allStages &= visibleDistance <= previousDistance + .00001f;
                        previousDistance = visibleDistance;
                        if (age == 0)
                        {
                            Color32[] newbornPixels = PortraitPixels(visual, 256, 256);
                            int[] components = PaintedComponents(newbornPixels, 256, 256);
                            bool attached = DetachedPixelCount(components) <= DetachedPixelCount(fullComponents) + 8 &&
                                components.Skip(1).Count(area => area > 8) <= fullComponents.Skip(1).Count(area => area > 8);
                            if (!attached)
                            {
                                connected = false;
                                report.AppendLine("CONNECTIVITY DIAGNOSTIC: count=" + count + ", slot=" + slot +
                                    ", newborn components=" + string.Join(",", components) +
                                    ", full components=" + string.Join(",", fullComponents));
                                Directory.CreateDirectory(Output);
                                WritePixels(Output + "connectivity-count-" + count + "-slot-" + slot + ".png", newbornPixels, 256, 256);
                            }
                        }
                        if (age == 3) fullAtThree &= MaximumDistance(vertices, complete) < .00001f;
                        else
                        {
                            for (int triangle = 0; triangle < paintedTriangles.Length; triangle++)
                            {
                                if (!paintedTriangles[triangle]) continue;
                                int t = triangle * 3;
                                Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
                                if (Vector3.Cross(b - a, c - a).z < -.00000001f) continue;
                                unfolded = false;
                                if (firstFold == null)
                                {
                                    firstFold = "slot=" + slot + ", age=" + age + ", triangle=" + triangle;
                                    report.AppendLine("FOLD DIAGNOSTIC: count=" + count + ", " + firstFold);
                                    Vector2[] coordinates = mesh.uv;
                                    Sprite source = visual.CurrentBodySprite;
                                    for (int corner = 0; corner < 3; corner++)
                                    {
                                        int vertex = triangles[t + corner];
                                        Vector2 pixel = Vector2.Scale(coordinates[vertex], new Vector2(source.texture.width, source.texture.height));
                                        Vector2 rest = (pixel - source.rect.position - source.pivot) / source.pixelsPerUnit;
                                        report.AppendLine("  vertex=" + vertex + ", owner=" + visual.GetVertexLimbSlot(vertex) +
                                            ", growthWeight=" + visual.GetVertexGrowthWeight(vertex).ToString("F6") +
                                            ", pixel=" + pixel.ToString("F3") + ", rest=" + rest.ToString("F6") +
                                            ", full=" + complete[vertex].ToString("F6") + ", grown=" + vertices[vertex].ToString("F6"));
                                    }
                                    report.AppendLine("  signedArea=" + Vector3.Cross(b - a, c - a).z.ToString("G9"));
                                }
                            }
                        }
                        headFixed &= visual.FaceRenderer.transform.localPosition == facePosition;
                    }
                }
                Check(allStages, count + " arms: every individual slot reaches 25/50/75/100 percent length at 0/1/2/3 seconds", report, failures);
                Check(sectionsMeasured, count + " arms: at least two painted transverse cross sections are measured for every slot", report, failures);
                Check(widthPreserved, count + " arms: actual mesh widths stay within one native pixel at every growth stage (" +
                    sectionMeasurements + " measurements; maximum error=" + (maximumWidthError / pixelSize).ToString("F3") + " pixels)", report, failures);
                Check(lengthIncreases, count + " arms: measured painted length starts shorter and grows monotonically to the complete silhouette", report, failures);
                Check(isolated, count + " arms: existing limbs keep identical geometry while another grows", report, failures);
                Check(headFixed, count + " arms: growth keeps the head and expression locked", report, failures);
                Check(visibleChanges, count + " arms: each newborn visibly changes painted geometry, not just transparent vertices", report, failures);
                Check(fullAtThree, count + " arms: every slot exactly matches the full-size pose at three seconds", report, failures);
                Check(unfolded, count + " arms: painted triangles remain unfolded at all newborn stages" +
                    (firstFold == null ? "" : " (" + firstFold + ")"), report, failures);
                Check(connected, count + " arms: every newborn portrait keeps painted limbs connected to the body", report, failures);
                if (count == 5 || count == 7)
                    Check(visual.GetPaintedLimbSlot(count == 5 ? 0 : count - 1) == count - 1,
                        count + " arms: the newborn occupies the " + (count == 5 ? "leftmost" : "rightmost") + " painted arm", report, failures);
                if (count == 8)
                    Check(visual.GetPaintedLimbSlot(3) == 7 || visual.GetPaintedLimbSlot(4) == 7,
                        "Eight arms: the newest limb occupies one of the bottom pair", report, failures);

                births = OldBirths(); births[count - 1] = 10;
                Pose(visual, art, count, births);
                Vector3[] paused = mesh.vertices;
                for (int repeat = 0; repeat < 12; repeat++) visual.ConfigureGrowthPreview(art, count, 10, births);
                Check(MaximumDistance(paused, mesh.vertices) < .00001f,
                    count + " arms: repeated paused rendering does not advance growth", report, failures);
                Color32[] newbornPortrait = PortraitPixels(visual, 192, 192);
                Check(MaximumDistance(paused, mesh.vertices) < .00001f,
                    count + " arms: drawing the skill portrait does not advance or reset the pose", report, failures);
                Pose(visual, art, count, OldBirths());
                Color32[] fullPortrait = PortraitPixels(visual, 192, 192);
                int changedPixels = newbornPortrait.Where((pixel, i) => !pixel.Equals(fullPortrait[i])).Count();
                Check(changedPixels > 8, count + " arms: the actual UI portrait reflects newborn growth (" + changedPixels + " changed pixels)", report, failures);
            }

            RegrowthPlayerVisual transition = Create(scene, art, 4);
            int[] originalOrder = Enumerable.Range(0, 4).Select(transition.GetPaintedLimbSlot).ToArray();
            float[] newFive = OldBirths(); newFive[4] = 10;
            Pose(transition, art, 5, newFive);
            Check(transition.GetPaintedLimbSlot(0) == 4 && Enumerable.Range(0, 4).All(i =>
                transition.GetPaintedLimbSlot(i + 1) == originalOrder[i]),
                "Actual four-to-five transition grows on the far left and preserves survivor order", report, failures);
            Pose(transition, art, 6, OldBirths());
            int[] sixOrder = Enumerable.Range(0, 6).Select(transition.GetPaintedLimbSlot).ToArray();
            float[] newSeven = OldBirths(); newSeven[6] = 10;
            Pose(transition, art, 7, newSeven);
            Check(transition.GetPaintedLimbSlot(6) == 6 && Enumerable.Range(0, 6).All(i =>
                transition.GetPaintedLimbSlot(i) == sixOrder[i]),
                "Actual six-to-seven transition grows on the far right and preserves survivor order", report, failures);
            foreach (int count in new[] { 5, 7 })
            {
                var mirroredRoot = PreviewObject(scene, "Mirrored " + count + " arm birth");
                mirroredRoot.AddComponent<SpriteRenderer>();
                var mirrored = mirroredRoot.AddComponent<RegrowthPlayerVisual>();
                float[] births = OldBirths(); births[count - 1] = 10;
                mirrored.ConfigureGrowthPreview(art, count - 1, 10, OldBirths(), true);
                mirrored.ConfigureGrowthPreview(art, count, 10, births, true);
                int edge = count == 5 ? count - 1 : 0;
                Check(mirrored.GetPaintedLimbSlot(edge) == count - 1,
                    count + " arms: mirrored birth still begins on the requested screen edge", report, failures);
                int[] order = Enumerable.Range(0, count).Select(mirrored.GetPaintedLimbSlot).ToArray();
                mirrored.ConfigureGrowthPreview(art, count, 10.5f, births, false);
                Check(Enumerable.Range(0, count).All(i => mirrored.GetPaintedLimbSlot(i) == order[i]),
                    count + " arms: turning does not detach or relocate an already growing arm", report, failures);
            }

            RegrowthPlayerVisual multiple = Create(scene, art, 8);
            float[] staggered = OldBirths(); staggered[6] = 9.5f; staggered[7] = 8;
            Pose(multiple, art, 8, staggered);
            Check(Mathf.Abs(multiple.GetLimbGrowth(6) - .25f) < .001f &&
                Mathf.Abs(multiple.GetLimbGrowth(7) - .75f) < .001f &&
                Enumerable.Range(0, 6).All(slot => Mathf.Abs(multiple.GetLimbGrowth(slot) - 1) < .001f),
                "Simultaneous newborn limbs retain independent birth times and stages", report, failures);
            float[] probes = { .0f, .8f, .9f, 1f, 1.8f, 1.9f, 2f, 2.8f, 2.9f, 3f };
            var factors = new List<float>();
            foreach (float age in probes)
            {
                float[] births = OldBirths(); births[7] = 10 - age;
                Pose(multiple, art, 8, births); factors.Add(multiple.GetLimbGrowth(7));
            }
            Check(Near(factors[0], .25f) && Near(factors[1], .25f) && factors[2] > .25f && factors[2] < .5f &&
                Near(factors[3], .5f) && Near(factors[4], .5f) && factors[5] > .5f && factors[5] < .75f &&
                Near(factors[6], .75f) && Near(factors[7], .75f) && factors[8] > .75f && factors[8] < 1f && Near(factors[9], 1f),
                "One-second length stages have short smooth transitions and finish exactly at three seconds", report, failures);
        }
        catch (Exception error) { failures.Add(error.ToString()); report.AppendLine("FAIL: " + error); }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            Directory.CreateDirectory(Output);
            foreach (string failure in failures) report.AppendLine("DETAIL: " + failure);
            report.AppendLine("All objects were isolated in a preview scene; gameplay and scene state were untouched.");
            report.AppendLine(failures.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures.Count > 0) throw new InvalidOperationException("Limb growth validation failed; see " + Output + "validation.txt");
    }

    [MenuItem("Tools/Codex/Player Art/Capture Three Second Limb Growth")]
    public static void Capture()
    {
        RequireEditMode();
        RegrowthPlayerArt art = LoadArt();
        Scene scene = EditorSceneManager.NewPreviewScene();
        const int width = 800, height = 400, fps = 30, segmentFrames = 105;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        Texture2D pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            Directory.CreateDirectory(Output + "frames");
            var camera = PreviewObject(scene, "Growth preview camera").AddComponent<Camera>();
            camera.enabled = false; camera.scene = scene; camera.orthographic = true;
            camera.orthographicSize = 1.8f; camera.aspect = 2;
            camera.transform.position = new Vector3(0, -.2f, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .09f, .12f, 1);
            camera.allowHDR = camera.allowMSAA = false;
            camera.targetTexture = target;
            RegrowthPlayerVisual five = Create(scene, art, 5), eight = Create(scene, art, 8);
            TextMesh title = Label(scene, new Vector3(0, 1.15f, -.1f), .095f);
            TextMesh stage = Label(scene, new Vector3(0, -1.65f, -.1f), .085f);
            for (int frame = 0; frame < segmentFrames * 2; frame++)
            {
                bool first = frame < segmentFrames;
                int count = first ? 5 : 8;
                float age = (frame % segmentFrames) / (float)fps;
                five.gameObject.SetActive(first); eight.gameObject.SetActive(!first);
                RegrowthPlayerVisual visual = first ? five : eight;
                float[] births = OldBirths(); births[count - 1] = 10;
                visual.ConfigureGrowthPreview(art, count, 10 + age, births);
                title.text = first ? "NEW FIFTH ARM" : "NEW EIGHTH ARM";
                stage.text = age.ToString("F1") + " s   |   " + Mathf.RoundToInt(visual.GetLimbGrowth(count - 1) * 100) + "% LENGTH  |  FULL WIDTH";
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                File.WriteAllBytes(Output + "frames/frame-" + frame.ToString("D4") + ".png", pixels.EncodeToPNG());
                if (frame % segmentFrames == 0 || frame % segmentFrames == 30 || frame % segmentFrames == 60 || frame % segmentFrames == 90)
                {
                    Color32[] portrait = PortraitPixels(visual, 256, 256);
                    var portraitImage = new Texture2D(256, 256, TextureFormat.RGBA32, false);
                    portraitImage.SetPixels32(portrait); portraitImage.Apply();
                    File.WriteAllBytes(Output + "portrait-" + count + "-" + Mathf.RoundToInt(age) + "s.png", portraitImage.EncodeToPNG());
                    Object.DestroyImmediate(portraitImage);
                }
            }
            var allSlots = new Texture2D(1024, 512, TextureFormat.RGBA32, false);
            try
            {
                for (int slot = 0; slot < 8; slot++)
                {
                    float[] births = OldBirths(); births[slot] = 10;
                    Pose(eight, art, 8, births);
                    Color32[] portrait = PortraitPixels(eight, 256, 256);
                    allSlots.SetPixels32((slot % 4) * 256, (1 - slot / 4) * 256, 256, 256, portrait);
                    WritePixels(Output + "portrait-8-slot-" + slot + "-newborn.png", portrait, 256, 256);
                }
                allSlots.Apply();
                File.WriteAllBytes(Output + "all-eight-newborn-slots.png", allSlots.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(allSlots); }
            var lengthStages = new Texture2D(1024, 512, TextureFormat.RGBA32, false);
            try
            {
                for (int row = 0; row < 2; row++)
                {
                    int count = row == 0 ? 5 : 8;
                    RegrowthPlayerVisual visual = row == 0 ? five : eight;
                    for (int age = 0; age <= 3; age++)
                    {
                        float[] births = OldBirths(); births[count - 1] = 10 - age;
                        Pose(visual, art, count, births);
                        lengthStages.SetPixels32(age * 256, (1 - row) * 256, 256, 256,
                            PortraitPixels(visual, 256, 256));
                    }
                }
                lengthStages.Apply();
                File.WriteAllBytes(Output + "length-stages.png", lengthStages.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(lengthStages); }
            File.WriteAllText(Output + "capture.txt", "210 frames, 800x400, 30 FPS, 7 seconds.\n" +
                "First 3.5 seconds: fifth limb grows. Next 3.5 seconds: eighth limb grows.\n" +
                "Per-limb length stages: 25/50/75/100 percent at 0/1/2/3 seconds; transverse width stays full.\n" +
                "Eight portrait PNGs capture the actual UI renderer at those same stages.\n" +
                "length-stages.png: fifth arm across the top row, eighth arm across the bottom; columns 0/1/2/3 seconds.\n" +
                "all-eight-newborn-slots.png: logical slots 0,1,2,3 across the top row; 4,5,6,7 across the bottom.\n");
        }
        finally
        {
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(pixels); EditorSceneManager.ClosePreviewScene(scene);
        }
        CaptureSides();
    }

    [MenuItem("Tools/Codex/Player Art/Capture Fifth Left And Seventh Right")]
    public static void CaptureSides()
    {
        RequireEditMode();
        const string output = "ArtDirection/player-growth-sides-v01/";
        var art = LoadArt();
        Scene scene = EditorSceneManager.NewPreviewScene();
        const int width = 960, height = 420, fps = 30, frames = 105;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            Directory.CreateDirectory(output + "frames");
            var camera = PreviewObject(scene, "Side growth preview camera").AddComponent<Camera>();
            camera.enabled = false; camera.scene = scene; camera.orthographic = true;
            camera.orthographicSize = 1.8f; camera.aspect = width / (float)height;
            camera.transform.position = new Vector3(0, -.2f, -10);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.025f, .09f, .12f, 1);
            camera.allowHDR = camera.allowMSAA = false; camera.targetTexture = target;
            var five = Create(scene, art, 4); var seven = Create(scene, art, 6);
            five.transform.position = Vector3.left * 1.85f;
            seven.transform.position = Vector3.right * 1.85f;
            Label(scene, new Vector3(-1.85f, 1.15f, -.1f), .075f).text = "FIFTH / FAR LEFT";
            Label(scene, new Vector3(1.85f, 1.15f, -.1f), .075f).text = "SEVENTH / FAR RIGHT";
            var stage = Label(scene, new Vector3(0, -1.65f, -.1f), .075f);
            for (int frame = 0; frame < frames; frame++)
            {
                float age = frame / (float)fps;
                float[] fifthBirth = OldBirths(); fifthBirth[4] = 10;
                float[] seventhBirth = OldBirths(); seventhBirth[6] = 10;
                five.ConfigureGrowthPreview(art, 5, 10 + age, fifthBirth);
                seven.ConfigureGrowthPreview(art, 7, 10 + age, seventhBirth);
                stage.text = age.ToString("F1") + " s / " + Mathf.RoundToInt(five.GetLimbGrowth(4) * 100) + "% LENGTH";
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                File.WriteAllBytes(output + "frames/frame-" + frame.ToString("D4") + ".png", pixels.EncodeToPNG());
                if (frame == 0) File.WriteAllBytes(output + "newborn.png", pixels.EncodeToPNG());
                if (frame == 90) File.WriteAllBytes(output + "fully-grown.png", pixels.EncodeToPNG());
            }
        }
        finally
        {
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(pixels); EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static RegrowthPlayerVisual Create(Scene scene, RegrowthPlayerArt art, int count)
    {
        GameObject root = PreviewObject(scene, count + " arm growth preview");
        root.AddComponent<SpriteRenderer>();
        var visual = root.AddComponent<RegrowthPlayerVisual>();
        Pose(visual, art, count, OldBirths());
        return visual;
    }
    static void Pose(RegrowthPlayerVisual visual, RegrowthPlayerArt art, int count, float[] births)
    { visual.ResetMotionPreview(); visual.ConfigureGrowthPreview(art, count, 10, births); }
    static float[] OldBirths() { return Enumerable.Repeat(-100f, 8).ToArray(); }

    struct MeshSample
    {
        public int a, b;
        public float t;
        public Vector3 Position(Vector3[] vertices) { return Vector3.LerpUnclamped(vertices[a], vertices[b], t); }
    }
    struct CrossSection
    {
        public MeshSample left, right;
        public float Width(Vector3[] vertices, Vector2 normal)
        { return Mathf.Abs(Vector2.Dot((Vector2)(right.Position(vertices) - left.Position(vertices)), normal)); }
    }
    static Vector3[] SourceVertices(Sprite sprite, Mesh mesh)
    {
        return mesh.uv.Select(uv => (Vector3)((Vector2.Scale(uv,
            new Vector2(sprite.texture.width, sprite.texture.height)) - sprite.rect.position - sprite.pivot) /
            sprite.pixelsPerUnit)).ToArray();
    }
    static List<CrossSection> MeasureCrossSections(RegrowthPlayerVisual visual, int slot, Mesh mesh,
        Vector3[] source, bool[] paintedTriangles, Vector2 axis, Vector2 normal, float pixelSize)
    {
        var result = new List<CrossSection>();
        int[] triangles = mesh.triangles;
        int[] owners = Enumerable.Range(0, source.Length).Select(visual.GetVertexLimbSlot).ToArray();
        var candidates = new List<int>();
        float start = float.PositiveInfinity, end = float.NegativeInfinity;
        for (int triangle = 0; triangle < paintedTriangles.Length; triangle++)
        {
            if (!paintedTriangles[triangle]) continue;
            int first = triangle * 3;
            if (owners[triangles[first]] != slot || owners[triangles[first + 1]] != slot ||
                owners[triangles[first + 2]] != slot) continue;
            candidates.Add(first);
            for (int corner = 0; corner < 3; corner++)
            {
                float along = Vector2.Dot(source[triangles[first + corner]], axis);
                start = Mathf.Min(start, along); end = Mathf.Max(end, along);
            }
        }
        if (candidates.Count == 0 || end - start < pixelSize * 2) return result;
        // Scan the painted branch itself, rather than testing hand-picked mesh vertices or transparent padding.
        foreach (float fraction in new[] { .2f, .35f, .5f, .65f, .8f })
        {
            float plane = Mathf.Lerp(start, end, fraction);
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            var section = new CrossSection();
            foreach (int first in candidates)
            {
                for (int edge = 0; edge < 3; edge++)
                {
                    int a = triangles[first + edge], b = triangles[first + (edge + 1) % 3];
                    float aAlong = Vector2.Dot(source[a], axis), bAlong = Vector2.Dot(source[b], axis);
                    if (plane < Mathf.Min(aAlong, bAlong) || plane > Mathf.Max(aAlong, bAlong)) continue;
                    if (Mathf.Abs(bAlong - aAlong) < .000001f) continue;
                    float t = (plane - aAlong) / (bAlong - aAlong);
                    var sample = new MeshSample { a = a, b = b, t = t };
                    float across = Vector2.Dot(sample.Position(source), normal);
                    if (across < left) { left = across; section.left = sample; }
                    if (across > right) { right = across; section.right = sample; }
                }
            }
            // Single-pixel tip or glow fragments do not provide a reliable thickness cross section.
            if (right - left >= pixelSize * 2) result.Add(section);
        }
        return result;
    }
    static float PaintedExtent(RegrowthPlayerVisual visual, int slot, Vector3[] vertices, bool[] painted, Vector2 axis)
    {
        float start = float.PositiveInfinity, end = float.NegativeInfinity;
        for (int index = 0; index < vertices.Length; index++)
        {
            if (!painted[index] || visual.GetVertexLimbSlot(index) != slot) continue;
            float along = Vector2.Dot(vertices[index], axis);
            start = Mathf.Min(start, along); end = Mathf.Max(end, along);
        }
        return float.IsInfinity(start) ? 0 : end - start;
    }
    static bool[] PaintedVertices(Sprite sprite, Mesh mesh)
    {
        var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            decoded.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)));
            Color32[] pixels = decoded.GetPixels32();
            return mesh.uv.Select(uv => pixels[Mathf.Clamp(Mathf.FloorToInt(uv.y * decoded.height), 0, decoded.height - 1) * decoded.width +
                Mathf.Clamp(Mathf.FloorToInt(uv.x * decoded.width), 0, decoded.width - 1)].a > 100).ToArray();
        }
        finally { Object.DestroyImmediate(decoded); }
    }
    static bool[] PaintedTriangles(Sprite sprite, Mesh mesh)
    {
        var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            decoded.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)));
            Color32[] pixels = decoded.GetPixels32();
            Vector2[] uv = mesh.uv; int[] triangles = mesh.triangles;
            var result = new bool[triangles.Length / 3];
            for (int i = 0; i < result.Length; i++)
            {
                int t = i * 3;
                Vector2 center = (uv[triangles[t]] + uv[triangles[t + 1]] + uv[triangles[t + 2]]) / 3f;
                int x = Mathf.Clamp(Mathf.FloorToInt(center.x * decoded.width), 0, decoded.width - 1);
                int y = Mathf.Clamp(Mathf.FloorToInt(center.y * decoded.height), 0, decoded.height - 1);
                result[i] = pixels[y * decoded.width + x].a > 100;
            }
            return result;
        }
        finally { Object.DestroyImmediate(decoded); }
    }
    static Color32[] PortraitPixels(RegrowthPlayerVisual visual, int width, int height)
    {
        RenderTexture previous = RenderTexture.active;
        var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            RenderTexture portrait = visual.RenderPortrait(width, height);
            if (portrait == null) throw new InvalidOperationException("The current growth pose has no UI portrait.");
            RenderTexture.active = portrait;
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
            return pixels.GetPixels32();
        }
        finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
    }
    static int[] PaintedComponents(Color32[] pixels, int width, int height)
    {
        var seen = new bool[pixels.Length];
        var queue = new int[pixels.Length];
        var areas = new List<int>();
        for (int start = 0; start < pixels.Length; start++)
        {
            if (seen[start] || pixels[start].a <= 64) continue;
            int head = 0, tail = 0, area = 0;
            queue[tail++] = start; seen[start] = true;
            while (head < tail)
            {
                int current = queue[head++], x = current % width, y = current / width;
                area++;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nextX = x + dx, nextY = y + dy;
                    if (nextX < 0 || nextX >= width || nextY < 0 || nextY >= height) continue;
                    int next = nextY * width + nextX;
                    if (seen[next] || pixels[next].a <= 64) continue;
                    seen[next] = true; queue[tail++] = next;
                }
            }
            areas.Add(area);
        }
        return areas.OrderByDescending(area => area).ToArray();
    }
    static int DetachedPixelCount(int[] components) { return components.Skip(1).Sum(); }
    static void WritePixels(string path, Color32[] pixels, int width, int height)
    {
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try { image.SetPixels32(pixels); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); }
        finally { Object.DestroyImmediate(image); }
    }
    static float MaximumDistance(Vector3[] a, Vector3[] b)
    { return a.Length != b.Length ? float.PositiveInfinity : a.Select((point, i) => Vector3.Distance(point, b[i])).DefaultIfEmpty(0).Max(); }
    static bool Near(float a, float b) { return Mathf.Abs(a - b) < .001f; }
    static GameObject PreviewObject(Scene scene, string name)
    {
        var result = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(result, scene); return result;
    }
    static TextMesh Label(Scene scene, Vector3 position, float size)
    {
        var root = PreviewObject(scene, "Growth caption"); root.transform.position = position;
        var text = root.AddComponent<TextMesh>(); text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center; text.fontSize = 48; text.characterSize = size;
        text.color = new Color(.75f, .96f, .95f); return text;
    }
    static RegrowthPlayerArt LoadArt()
    {
        var art = AssetDatabase.LoadAssetAtPath<RegrowthPlayerArt>(RegrowthPlayerArtSetup.ArtPath);
        if (art == null || !art.IsComplete) throw new InvalidOperationException("Install current player art before growth verification.");
        return art;
    }
    static void RequireEditMode()
    { if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Growth preview requires Edit Mode."); }
    static void Check(bool condition, string message, StringBuilder report, List<string> failures)
    { report.AppendLine((condition ? "PASS: " : "FAIL: ") + message); if (!condition) failures.Add(message); }
}
#endif
