using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Native scenery geometry, deliberately independent of the navigable reef colliders.
public static class ReferenceReefDepthGeometry
{
    /// <summary>Build a deterministic field of ancient, partially collapsed stone ruins.</summary>
    public static Mesh BuildRuins(string assetPath, int seed, float spacing, float width, float height)
    {
        var builder = new RuinBuilder(seed, Mathf.Max(8f, width), Mathf.Max(8f, height));
        builder.Generate(Mathf.Max(9f, spacing));
        return SaveMesh(assetPath, builder);
    }

    /// <summary>A deliberate distant landmark framing the opening swimming area.</summary>
    public static Mesh BuildLandmark(string assetPath)
    {
        var builder = new RuinBuilder(93481, 20f, 20f);
        builder.GenerateLandmark();
        return SaveMesh(assetPath, builder);
    }

    private static Mesh SaveMesh(string assetPath, RuinBuilder builder)
    {
        if (string.IsNullOrEmpty(assetPath)) throw new ArgumentException("A Mesh asset path is required.");
        assetPath = assetPath.Replace('\\', '/');
        if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) || !assetPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Ruin meshes must be saved as an .asset inside Assets.");

        string folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
        EnsureFolder(folder);
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        bool isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = Path.GetFileNameWithoutExtension(assetPath);
        mesh.indexFormat = builder.Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(builder.Vertices);
        mesh.SetColors(builder.Colors);
        mesh.SetUVs(0, builder.UVs);
        mesh.SetTriangles(builder.Triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(mesh, assetPath);
        else EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssets();
        return mesh;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    private sealed class RuinBuilder
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Color> Colors = new List<Color>();
        public readonly List<Vector2> UVs = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();
        private readonly System.Random random;
        private readonly float width;
        private readonly float height;

        public RuinBuilder(int seed, float width, float height)
        {
            random = new System.Random(seed);
            this.width = width;
            this.height = height;
        }

        public void GenerateLandmark()
        {
            Arch(new Vector2(0f, -6.2f), 11f, 9.8f, 0.85f, false);
            Column(new Vector2(-7f, -6.2f), 5.5f, 0.8f, 0.8f, true);
        }

        public void Generate(float spacing)
        {
            // Irregular bands leave broad stretches of unoccupied water between landmarks.
            float rowStep = spacing * 0.95f;
            int row = 0;
            for (float y = -height * 0.5f + 2f; y < height * 0.5f - 11f; y += rowStep, row++)
            {
                float offset = ((row & 1) == 0 ? 0f : spacing * 0.48f) + Range(-2f, 2f);
                for (float x = -width * 0.5f + 7f + offset; x < width * 0.5f - 7f; x += spacing * Range(0.95f, 1.35f))
                {
                    if (Chance(0.32f)) continue;
                    Vector2 origin = new Vector2(x + Range(-2.4f, 2.4f), y + Range(-3f, 3f));
                    float brightness = Range(0.72f, 0.93f);
                    float shape = Range(0f, 1f);
                    if (shape < 0.62f)
                    {
                        float span = Range(5.0f, 10.0f);
                        float tall = Range(6f, 12f);
                        bool broken = Chance(0.28f);
                        Arch(origin, span, tall, brightness, broken);
                        if (Chance(0.3f))
                            Column(origin + new Vector2(span * 0.72f + 1.5f, Range(-0.2f, 0.3f)), Range(2.5f, 6f), Range(0.5f, 0.9f), brightness * 0.95f, true);
                    }
                    else if (shape < 0.85f)
                    {
                        float separation = Range(3.2f, 5.7f);
                        Column(origin - new Vector2(separation * 0.5f, 0f), Range(5f, 10f), Range(0.6f, 1.0f), brightness, true);
                        Column(origin + new Vector2(separation * 0.5f, Range(-0.4f, 0.4f)), Range(2f, 5f), Range(0.55f, 0.9f), brightness * 0.94f, true);
                        Rubble(origin + new Vector2(0f, 0.12f), separation, brightness);
                    }
                    else
                    {
                        Column(origin, Range(7f, 12f), Range(0.7f, 1.2f), brightness, true);
                        Rubble(origin + Vector2.right * 1.5f, 3.5f, brightness * 0.95f);
                    }
                }
            }
        }

        private void Arch(Vector2 origin, float span, float tall, float brightness, bool broken)
        {
            float thickness = Range(0.38f, 0.75f);
            float radius = span * 0.5f;
            float rise = Range(2.0f, 3.8f);
            float spring = tall - rise;
            float pillarWidth = thickness * Range(1.05f, 1.3f);
            Column(origin + Vector2.left * radius, spring, pillarWidth, brightness, false);
            Column(origin + Vector2.right * radius, spring, pillarWidth, brightness * Range(0.91f, 1.03f), false);

            Vector2 center = origin + Vector2.up * spring;
            int segments = Mathf.CeilToInt(span * 1.8f);
            int missingFrom = broken ? random.Next(segments / 3, segments * 2 / 3) : -10;
            int missingCount = broken ? random.Next(2, 5) : 0;
            for (int i = 0; i < segments; i++)
            {
                if (i >= missingFrom && i < missingFrom + missingCount) continue;
                float a = Mathf.PI * (i + 0.035f) / segments;
                float b = Mathf.PI * (i + 0.965f) / segments;
                float outer = thickness + Range(-0.045f, 0.055f);
                Vector2 innerA = center + new Vector2(Mathf.Cos(a) * (radius - thickness * 0.48f), Mathf.Sin(a) * (rise - thickness * 0.48f));
                Vector2 outerA = center + new Vector2(Mathf.Cos(a) * (radius + outer * 0.52f), Mathf.Sin(a) * (rise + outer * 0.52f));
                Vector2 outerB = center + new Vector2(Mathf.Cos(b) * (radius + outer * 0.52f), Mathf.Sin(b) * (rise + outer * 0.52f));
                Vector2 innerB = center + new Vector2(Mathf.Cos(b) * (radius - thickness * 0.48f), Mathf.Sin(b) * (rise - thickness * 0.48f));
                Quad(innerA, outerA, outerB, innerB, brightness * Range(0.91f, 1.08f));
            }

            // One offset cornice and a few broken masonry teeth distinguish landmarks.
            if (!broken && Chance(0.4f))
            {
                float corniceWidth = span * Range(0.4f, 0.65f);
                Stone(origin + new Vector2(-corniceWidth * 0.5f, tall + thickness * 0.38f), corniceWidth, 0.22f, brightness * 0.94f, 0.05f);
                Stone(origin + new Vector2(-corniceWidth * 0.22f, tall + thickness * 0.38f + 0.23f), corniceWidth * 0.45f, Range(0.2f, 0.48f), brightness, 0.1f);
            }
            if (broken) Rubble(origin + new Vector2(Range(-1f, 1f), 0.1f), span * 0.6f, brightness);
        }

        private void Column(Vector2 origin, float tall, float thickness, float brightness, bool broken)
        {
            float footing = thickness * Range(1.7f, 2.2f);
            Stone(origin + new Vector2(-footing * 0.5f, -0.3f), footing, 0.28f, brightness * 0.88f, 0.08f);
            Stone(origin + new Vector2(-footing * 0.42f, -0.015f), footing * 0.84f, 0.26f, brightness, 0.06f);
            float courseHeight = Range(0.46f, 0.72f);
            float lean = Range(-0.12f, 0.12f);
            for (float y = 0.25f; y < tall - 0.15f; y += courseHeight)
            {
                float top = Mathf.Min(y + courseHeight - 0.025f, tall - 0.08f);
                float taper = Mathf.Lerp(1f, 0.8f, y / tall);
                float blockWidth = thickness * taper * Range(0.93f, 1.04f);
                float shift = lean * y / tall + Range(-0.025f, 0.025f);
                Stone(origin + new Vector2(-blockWidth * 0.5f + shift, y), blockWidth, top - y, brightness * Range(0.89f, 1.07f), 0.035f);
                // A narrow shaded side reads as volume even with a simple tinted shader.
                float facet = blockWidth * 0.18f;
                Rect(origin + new Vector2(blockWidth * 0.5f + shift - facet, y + 0.02f), facet, Mathf.Max(0.02f, top - y - 0.04f), brightness * 0.78f);
            }

            if (broken)
            {
                float edge = thickness * 0.44f;
                Vector2 baseLeft = origin + new Vector2(-edge + lean, tall - 0.09f);
                Vector2 baseRight = origin + new Vector2(edge + lean, tall - 0.09f);
                Vector2 toothRight = origin + new Vector2(edge * 0.65f + lean, tall + Range(0.12f, 0.36f));
                Vector2 toothLeft = origin + new Vector2(-edge * 0.32f + lean, tall + Range(0.35f, 0.6f));
                Quad(baseLeft, baseRight, toothRight, toothLeft, brightness * 0.95f);
            }
            else
            {
                float capWidth = thickness * 1.65f;
                Stone(origin + new Vector2(-capWidth * 0.5f, tall - 0.14f), capWidth, 0.23f, brightness, 0.045f);
                Stone(origin + new Vector2(-capWidth * 0.43f, tall + 0.1f), capWidth * 0.86f, 0.13f, brightness * 0.92f, 0.025f);
            }
        }

        private void Rubble(Vector2 center, float spread, float brightness)
        {
            int pieces = random.Next(2, 6);
            for (int i = 0; i < pieces; i++)
            {
                Vector2 bottom = center + new Vector2(Range(-spread * 0.5f, spread * 0.5f), Range(-0.2f, 0.05f));
                Stone(bottom, Range(0.35f, 0.8f), Range(0.18f, 0.48f), brightness * Range(0.8f, 1.03f), 0.12f);
            }
        }

        private void Stone(Vector2 bottomLeft, float w, float h, float brightness, float chip)
        {
            // Cut corners remain deliberately angular rather than smooth vector silhouettes.
            float cut = Mathf.Min(chip, Mathf.Min(w, h) * 0.3f);
            Vector2[] points =
            {
                bottomLeft + new Vector2(cut, 0f),
                bottomLeft + new Vector2(w - cut * 0.5f, 0f),
                bottomLeft + new Vector2(w, cut),
                bottomLeft + new Vector2(w, h - cut * Range(0.5f, 1.2f)),
                bottomLeft + new Vector2(w - cut, h),
                bottomLeft + new Vector2(cut * Range(0.5f, 1.1f), h),
                bottomLeft + new Vector2(0f, h - cut),
                bottomLeft + new Vector2(0f, cut)
            };
            Polygon(points, brightness);
        }

        private void Rect(Vector2 bottomLeft, float w, float h, float brightness)
        {
            Quad(bottomLeft, bottomLeft + Vector2.right * w, bottomLeft + new Vector2(w, h), bottomLeft + Vector2.up * h, brightness);
        }

        private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float brightness)
        {
            int first = Vertices.Count;
            Vertex(a, brightness);
            Vertex(b, brightness);
            Vertex(c, brightness);
            Vertex(d, brightness);
            Triangles.Add(first); Triangles.Add(first + 2); Triangles.Add(first + 1);
            Triangles.Add(first); Triangles.Add(first + 3); Triangles.Add(first + 2);
        }

        private void Polygon(Vector2[] points, float brightness)
        {
            int first = Vertices.Count;
            foreach (Vector2 point in points) Vertex(point, brightness);
            for (int i = 1; i < points.Length - 1; i++)
            {
                Triangles.Add(first); Triangles.Add(first + i + 1); Triangles.Add(first + i);
            }
        }

        private void Vertex(Vector2 point, float brightness)
        {
            Vertices.Add(new Vector3(point.x, point.y, 0f));
            float shade = Mathf.Clamp(brightness, 0.65f, 1f);
            Colors.Add(new Color(shade, shade, shade, 1f));
            UVs.Add(new Vector2(point.x / width + 0.5f, point.y / height + 0.5f));
        }

        private float Range(float minimum, float maximum) { return Mathf.Lerp(minimum, maximum, (float)random.NextDouble()); }
        private bool Chance(float probability) { return random.NextDouble() < probability; }
    }
}
