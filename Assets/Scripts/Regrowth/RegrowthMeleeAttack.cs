using System.Collections.Generic;
using UnityEngine;

// SPACE is a committed, short-range strike. The painted arm and damage share
// this clock; no projectile or damage collider travels with the water streaks.
[DisallowMultipleComponent]
public sealed class RegrowthMeleeAttack : MonoBehaviour
{
    public const float Reach = 2.2f, ContactTime = .12f, Duration = .36f;
    [SerializeField] RegrowthGame game;
    [SerializeField] Vector2 committedDirection, visualDirection;
    [SerializeField] float age = Duration, extension = 2.05f;
    [SerializeField] bool resolved, hit;
    [SerializeField] Vector2 impact;
    [SerializeField] RegrowthCombatPixels pixels;
    public bool IsStriking { get { return age < Duration; } }
    public float Age { get { return age; } }
    public bool Connected { get { return hit; } }
    public bool ResolvingHit { get; private set; }

    public bool Begin(RegrowthGame owner, Vector2 direction)
    {
        if (IsStriking) return false;
        game = owner;
        committedDirection = direction.sqrMagnitude > .001f ? direction.normalized : Vector2.right;
        visualDirection = committedDirection;
        var target = game.MeleeTarget(committedDirection);
        extension = 2.05f;
        if (target != null) AimAt(target);
        age = 0; resolved = hit = false;
        EnsurePixels(); Render();
        if (game.playerAudio != null) game.playerAudio.PlayMeleeSwing();
        return true;
    }

    void Update() { Advance(game != null && game.Phase == RegrowthPhase.Won ? Time.unscaledDeltaTime : Time.deltaTime); }

    // Also used by the editor's isolated deterministic combat/replay fixtures.
    public void Advance(float seconds)
    {
        if (game == null || game.actor == null) return;
        if (game.Phase == RegrowthPhase.Dead) { Cancel(); return; }
        if (game.MenuOpen || game.PendingUpgrades > 0 || (Time.timeScale == 0 && game.Phase != RegrowthPhase.Won)) return;
        if (!IsStriking) return;
        age = Mathf.Min(Duration, age + Mathf.Max(0, seconds));
        if (!resolved && age >= ContactTime)
        {
            resolved = true;
            if (game.Phase == RegrowthPhase.Playing) Strike();
        }
        Render();
    }

    void Strike()
    {
        // Check again at contact: a creature can escape during the anticipation.
        var enemy = game.MeleeTarget(committedDirection);
        if (enemy == null) return;
        AimAt(enemy);
        impact = enemy.transform.position; hit = true;
        var renderer = enemy.GetComponent<SpriteRenderer>();
        var sprite = renderer != null ? renderer.sprite : null;
        Vector3 scale = enemy.transform.lossyScale;
        bool flip = renderer != null && renderer.flipX;
        Quaternion rotation = enemy.transform.rotation;
        Material material = renderer != null ? renderer.sharedMaterial : null;
        ResolvingHit = true;
        try
        {
            if (game.CanSwallowEnemy(enemy)) enemy.Defeat(true);
            else enemy.Hit(game.tuning.biteDamage, visualDirection * .25f, false, false);
        }
        finally { ResolvingHit = false; }
        // Rewards remain exclusively in EnemyDefeated/Nutrition. This duplicate
        // is only a rendering of an already dead creature; it cannot collide.
        if (enemy.IsDefeated && sprite != null)
        {
            renderer.enabled = false;
            var meal = new GameObject("Defeated prey - feeding animation");
            meal.transform.SetParent(game.actor, false);
            meal.AddComponent<RegrowthMealEffect>().Initialize(game, sprite, material, impact, scale, rotation, flip, enemy.kind < 4);
        }
    }

    void AimAt(RegrowthEnemy enemy)
    {
        Vector2 delta = enemy.transform.position - game.actor.position;
        if (delta.sqrMagnitude > .001f) visualDirection = delta.normalized;
        extension = Mathf.Clamp(delta.magnitude, .75f, Reach - .08f);
    }

    public void Cancel()
    {
        age = Duration; resolved = true; hit = false;
        if (pixels != null) pixels.Clear();
    }

    public Vector3 DeformArm(Vector3 point, Vector3 rest, int ordinal, RegrowthPlayerLimbRig rig, bool flip)
    {
        if (!IsStriking || rig == null || rig.tips == null || rig.roots == null || ordinal < 0) return point;
        int count = Mathf.Min(rig.tips.Length, rig.roots.Length);
        Vector2 direction = new Vector2(visualDirection.x * (flip ? -1 : 1), visualDirection.y);
        int selected = -1; float best = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            float score = Vector2.Dot(rig.tips[i].normalized, direction);
            if (score > best) { best = score; selected = i; }
        }
        if (ordinal != selected) return point;
        Vector2 root = rig.roots[selected], tip = rig.tips[selected];
        Vector2 axis = tip - root;
        float t = Mathf.Clamp01(Vector2.Dot((Vector2)rest - root, axis) / Mathf.Max(.001f, axis.sqrMagnitude));
        float weight = Mathf.SmoothStep(0, 1, t);
        float scale = Mathf.Max(.1f, transform.lossyScale.x);
        Vector2 desired;
        if (age < .065f)
        {
            float coil = Mathf.Sin(age / .065f * Mathf.PI * .5f);
            desired = tip - direction * (.20f * coil) + new Vector2(-direction.y, direction.x) * (.11f * coil);
        }
        else
        {
            float strength = age <= ContactTime ? Mathf.SmoothStep(0, 1, (age - .065f) / (ContactTime - .065f)) :
                1 - Mathf.SmoothStep(0, 1, (age - .155f) / (Duration - .155f));
            Vector2 destination = direction * (extension / scale);
            // Retain the painted curled tip and thickness while extending the
            // existing arm; the round head and the other arms remain intact.
            desired = Vector2.Lerp(tip, destination, strength);
            desired += new Vector2(-direction.y, direction.x) * Mathf.Sin(strength * Mathf.PI) * .24f;
        }
        Vector2 offset = (desired - tip) * weight;
        point.x += offset.x; point.y += offset.y;
        return point;
    }

    void EnsurePixels()
    {
        if (pixels == null) pixels = RegrowthCombatPixels.Create(transform, "Whip water and contact pixels", 24);
    }

    void Render()
    {
        EnsurePixels(); pixels.Begin();
        float scale = Mathf.Max(.1f, transform.lossyScale.x);
        Vector2 side = new Vector2(-visualDirection.y, visualDirection.x);
        if (age >= .075f && age < .245f)
        {
            float fade = 1 - Mathf.Clamp01((age - .14f) / .105f);
            for (int lane = 0; lane < 3; lane++)
            {
                float length = Mathf.Min(extension, 1.4f + lane * .18f);
                Vector2 last = Vector2.zero;
                for (int i = 0; i <= 12; i++)
                {
                    float t = i / 12f;
                    Vector2 p = (visualDirection * Mathf.Lerp(.6f, length, t) +
                        side * ((lane - 1) * .10f + Mathf.Sin(t * Mathf.PI) * .23f)) / scale;
                    if (i > 0) pixels.Line(last, p, .023f / scale, new Color(.55f, .98f, 1, fade * (lane == 1 ? .7f : .36f)));
                    last = p;
                }
            }
        }
        if (hit && age >= ContactTime && age < .30f)
        {
            float t = (age - ContactTime) / .18f;
            Vector2 center = transform.InverseTransformPoint(impact);
            for (int i = 0; i < 7; i++)
            {
                float angle = i * 2.39996f;
                Vector2 outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 p = center + outward * Mathf.Lerp(.06f, .43f, t) / scale;
                pixels.Line(p, p + outward * (.13f * (1 - t) / scale), .04f / scale, new Color(.76f, 1, 1, 1 - t));
            }
            if (t < .38f) pixels.Dot(center, .11f / scale, Color.white);
        }
        pixels.End();
    }

    void OnDisable() { Cancel(); }
}

// Mesh quads snapped to a pixel grid: tiny water/impact accents, never a
// full-screen flash or an expanding area-of-effect ring.
public sealed class RegrowthCombatPixels : MonoBehaviour
{
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Color> colors = new List<Color>();
    readonly List<int> triangles = new List<int>();
    [SerializeField] Mesh mesh;
    [SerializeField] Material material;
    const float Grid = 1f / 64;
    public static RegrowthCombatPixels Create(Transform parent, string label, int order)
    {
        var go = new GameObject(label); go.transform.SetParent(parent, false);
        var fx = go.AddComponent<RegrowthCombatPixels>();
        fx.mesh = new Mesh { name = label, hideFlags = HideFlags.DontSave };
        fx.mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = fx.mesh;
        fx.material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
        fx.material.mainTexture = Texture2D.whiteTexture;
        var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = fx.material;
        renderer.sortingLayerName = "GameObjects"; renderer.sortingOrder = order;
        return fx;
    }
    public void Begin() { vertices.Clear(); colors.Clear(); triangles.Clear(); }
    public void Clear() { if (mesh != null) mesh.Clear(); }
    public void Dot(Vector2 center, float size, Color color) { Quad(center, new Vector2(size, size), color); }
    public void Quad(Vector2 center, Vector2 size, Color color)
    {
        int start = vertices.Count;
        Vector2 min = center - size * .5f, max = center + size * .5f;
        min = new Vector2(Mathf.Round(min.x / Grid), Mathf.Round(min.y / Grid)) * Grid;
        max = new Vector2(Mathf.Max(min.x + Grid, Mathf.Round(max.x / Grid) * Grid), Mathf.Max(min.y + Grid, Mathf.Round(max.y / Grid) * Grid));
        vertices.Add(new Vector3(min.x, min.y)); vertices.Add(new Vector3(max.x, min.y));
        vertices.Add(new Vector3(min.x, max.y)); vertices.Add(new Vector3(max.x, max.y));
        for (int i = 0; i < 4; i++) colors.Add(color);
        triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
        triangles.Add(start + 1); triangles.Add(start + 2); triangles.Add(start + 3);
    }
    public void Line(Vector2 from, Vector2 to, float width, Color color)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / Mathf.Max(Grid, width * .7f)));
        for (int i = 0; i <= steps; i++) Dot(Vector2.Lerp(from, to, i / (float)steps), width, color);
    }
    public void End()
    {
        mesh.Clear(); mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
    }
    void OnDestroy()
    {
        if (Application.isPlaying) { if (mesh != null) Destroy(mesh); if (material != null) Destroy(material); }
        else { if (mesh != null) DestroyImmediate(mesh); if (material != null) DestroyImmediate(material); }
    }
}
