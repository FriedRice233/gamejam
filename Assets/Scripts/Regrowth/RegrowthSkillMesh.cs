using System.Collections.Generic;
using UnityEngine;

// Small, batched pixel shapes. Effects require no generated textures, lights,
// particles with colliders, or changes to the environment's pixel sampling.
public sealed class RegrowthSkillMesh : MonoBehaviour
{
    public const float Pixel = 1f / 32f;
    readonly List<Vector3> vertices = new List<Vector3>(4096);
    readonly List<Color> colors = new List<Color>(4096);
    readonly List<int> triangles = new List<int>(6144);
    [SerializeField] Mesh mesh;
    [SerializeField] Material material;
    public int VertexCount { get { return mesh != null ? mesh.vertexCount : 0; } }

    public static RegrowthSkillMesh Create(Transform parent, string label, int order)
    {
        var node = new GameObject(label);
        node.transform.SetParent(parent, false);
        var batch = node.AddComponent<RegrowthSkillMesh>();
        batch.mesh = new Mesh { name = label, hideFlags = HideFlags.DontSave };
        batch.mesh.MarkDynamic();
        node.AddComponent<MeshFilter>().sharedMesh = batch.mesh;
        batch.material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
        batch.material.mainTexture = Texture2D.whiteTexture;
        var renderer = node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = batch.material;
        renderer.sortingLayerName = "GameObjects";
        renderer.sortingOrder = order;
        return batch;
    }

    public void Begin() { vertices.Clear(); colors.Clear(); triangles.Clear(); }
    public void End()
    {
        mesh.Clear(); mesh.SetVertices(vertices); mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
    }
    public void Clear() { if (mesh != null) mesh.Clear(); }
    public static Vector2 Snap(Vector2 p)
    {
        return new Vector2(Mathf.Round(p.x / Pixel), Mathf.Round(p.y / Pixel)) * Pixel;
    }
    public void Quad(Vector2 center, Vector2 size, Color color)
    {
        if (color.a < .002f || vertices.Count > 60000) return;
        Vector2 min = Snap(center - size * .5f), max = Snap(center + size * .5f);
        max.x = Mathf.Max(max.x, min.x + Pixel); max.y = Mathf.Max(max.y, min.y + Pixel);
        int start = vertices.Count;
        vertices.Add(new Vector3(min.x, min.y)); vertices.Add(new Vector3(max.x, min.y));
        vertices.Add(new Vector3(min.x, max.y)); vertices.Add(new Vector3(max.x, max.y));
        for (int i = 0; i < 4; i++) colors.Add(color);
        triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
        triangles.Add(start + 1); triangles.Add(start + 2); triangles.Add(start + 3);
    }
    public void Dot(Vector2 center, float size, Color color) { Quad(center, Vector2.one * size, color); }
    public void Ellipse(Vector2 center, Vector2 radius, Color color)
    {
        if (radius.x <= 0 || radius.y <= 0 || color.a < .002f) return;
        // Horizontal pixel spans give cloudy, scalloped edges and keep a large
        // cloud to a few hundred quads instead of thousands of sprite objects.
        float row = Mathf.Max(Pixel, Mathf.Ceil(radius.y * 2 / (72 * Pixel)) * Pixel);
        for (float y = -radius.y + row * .5f; y < radius.y; y += row)
        {
            float half = radius.x * Mathf.Sqrt(Mathf.Max(0, 1 - y * y / (radius.y * radius.y)));
            Quad(center + Vector2.up * y, new Vector2(half * 2, row), color);
        }
    }
    public void Line(Vector2 a, Vector2 b, float width, Color color)
    {
        float distance = Vector2.Distance(a, b);
        int steps = Mathf.Clamp(Mathf.CeilToInt(distance / Mathf.Max(Pixel, width * .65f)), 1, 384);
        for (int i = 0; i <= steps; i++) Dot(Vector2.Lerp(a, b, i / (float)steps), width, color);
    }
    public void Arc(Vector2 center, float radius, float start, float end, float width, Color color)
    {
        int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(end - start) / 6), 1, 64);
        Vector2 last = center + Direction(start) * radius;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 next = center + Direction(Mathf.Lerp(start, end, i / (float)steps)) * radius;
            Line(last, next, width, color); last = next;
        }
    }
    public static Vector2 Direction(float degrees)
    {
        float a = degrees * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
    }
    public static Color Alpha(Color color, float value) { color.a *= Mathf.Clamp01(value); return color; }
    void OnDestroy()
    {
        if (Application.isPlaying) { if (mesh != null) Destroy(mesh); if (material != null) Destroy(material); }
        else { if (mesh != null) DestroyImmediate(mesh); if (material != null) DestroyImmediate(material); }
    }
}
