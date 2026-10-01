using System.Collections.Generic;
using UnityEngine;

// Real Unity particle systems, stepped by the same paused skill clock as their
// owner. Pixel drop meshes keep the spray in the character's existing style.
public sealed class RegrowthInkEmitter : MonoBehaviour
{
    [SerializeField] ParticleSystem ink, specks;
    [SerializeField] Mesh dropMesh, speckMesh;
    [SerializeField] Material material;
    [SerializeField] Vector2 direction;
    [SerializeField] float radius, lifetime, age, inkBudget, speckBudget;
    [SerializeField] bool radial;
    System.Random random;
    readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[256];
    public int ParticleCount { get { return (ink != null ? ink.particleCount : 0) + (specks != null ? specks.particleCount : 0); } }
    public float Age { get { return age; } }
    public static readonly Color InkDark = new Color(.025f, .19f, .33f, .95f);
    public static readonly Color InkBlue = new Color(.055f, .31f, .46f, .88f);

    public void Initialize(Vector2 heading, float range, float duration, bool circular)
    {
        direction = heading.sqrMagnitude > .001f ? heading.normalized : Vector2.right;
        radius = range; lifetime = duration; radial = circular;
        random = new System.Random(86593 ^ GetInstanceID());
        material = new Material(Resources.Load<Shader>("RegrowthInkParticles")) { name = "Ink blue particles", hideFlags = HideFlags.DontSave };
        material.mainTexture = Texture2D.whiteTexture;
        dropMesh = BuildDrop(false); speckMesh = BuildDrop(true);
        ink = CreateSystem("Ink-blue drop emitter", dropMesh, false);
        specks = CreateSystem("Ink-blue splash flecks", speckMesh, true);
        // The first release is a dense splash; smaller droplets continue to
        // shoot out for 320 ms before the surviving cloud drifts and dissolves.
        for (int i = 0; i < 18; i++) Emit(ink, false, i < 9);
        for (int i = 0; i < 24; i++) Emit(specks, true, false);
        Simulate(0);
    }
    ParticleSystem CreateSystem(string name, Mesh mesh, bool small)
    {
        var node = new GameObject(name); node.transform.SetParent(transform, false);
        var ps = node.AddComponent<ParticleSystem>();
        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false; main.loop = false; main.duration = lifetime;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = 256; main.startSpeed = 0; main.startLifetime = lifetime;
        main.gravityModifier = 0; main.startRotation3D = false;
        var emission = ps.emission; emission.enabled = false; // EmitParams controls the directional bursts.
        var shape = ps.shape; shape.enabled = false;
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(
            new Keyframe(0, small ? .7f : .65f), new Keyframe(.18f, small ? 1 : 1.65f),
            new Keyframe(.65f, small ? .85f : 2.05f), new Keyframe(1, small ? .3f : 2.2f)));
        var color = ps.colorOverLifetime; color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.85f, .68f), new GradientAlphaKey(0, 1) });
        color.color = gradient;
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true;
        limit.limit = small ? 4.5f : 2.6f; limit.dampen = .07f;
        var noise = ps.noise; noise.enabled = true; noise.separateAxes = true;
        noise.strengthX = small ? .18f : .32f; noise.strengthY = small ? .15f : .28f;
        noise.strengthZ = 0; noise.frequency = .8f; noise.scrollSpeed = .18f;
        noise.damping = true; noise.quality = ParticleSystemNoiseQuality.Low;
        var spin = ps.rotationOverLifetime; spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-.3f, .3f);
        var renderer = node.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh; renderer.mesh = mesh;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });
        renderer.alignment = ParticleSystemRenderSpace.World; renderer.sharedMaterial = material;
        // Native mesh particle RGB is kept in a material tint; the particle
        // vertex alpha still controls each individual drop's lifetime fade.
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_InkColor", Color.Lerp(InkDark, InkBlue, small ? .85f : .55f));
        renderer.SetPropertyBlock(tint);
        renderer.sortingLayerName = "GameObjects"; renderer.sortingOrder = 9;
        renderer.sortMode = ParticleSystemSortMode.OldestInFront;
        ps.useAutoRandomSeed = false; ps.randomSeed = (uint)random.Next(1, 100000);
        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }
    float Range(float min, float max) { return Mathf.Lerp(min, max, (float)random.NextDouble()); }
    void Emit(ParticleSystem ps, bool small, bool spread)
    {
        float baseAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        float angle = baseAngle + Range(radial || spread ? -175 : -31, radial || spread ? 175 : 31);
        Vector2 velocity = RegrowthSkillMesh.Direction(angle) * Range(small ? 4.5f : 2.5f, small ? 8.4f : 5.5f) * (radius / 4);
        Vector2 nozzle = radial ? Vector2.zero : direction * .55f + Vector2.down * .55f;
        Vector2 position = (Vector2)transform.position + nozzle + new Vector2(Range(-.12f, .12f), Range(-.12f, .12f));
        var p = new ParticleSystem.EmitParams
        {
            position = position, velocity = velocity, startLifetime = Range(small ? .75f : lifetime * .66f, small ? 1.6f : lifetime - .34f),
            startSize = Range(small ? .065f : .32f, small ? .16f : .78f) * Mathf.Sqrt(radius / 4),
            rotation = Range(-65, 65), startColor = Color.Lerp(InkDark, InkBlue, Range(0, 1)),
            randomSeed = (uint)random.Next(1, 100000)
        };
        ps.Emit(p, 1);
    }
    public void Advance(float seconds)
    {
        float dt = Mathf.Max(0, seconds), emitting = Mathf.Max(0, Mathf.Min(.32f, age + dt) - age);
        inkBudget += emitting * 95; speckBudget += emitting * 145;
        while (inkBudget >= 1) { Emit(ink, false, false); inkBudget--; }
        while (speckBudget >= 1) { Emit(specks, true, false); speckBudget--; }
        age += dt; Simulate(dt);
    }
    void Simulate(float dt)
    {
        Constrain(ink, dt); Constrain(specks, dt);
    }
    void Constrain(ParticleSystem ps, float dt)
    {
        // Simulate pauses the native system, avoiding a second automatic tick.
        ps.Simulate(dt, false, false, false);
        int count = ps.GetParticles(particles);
        for (int i = 0; i < count; i++)
        {
            var p = particles[i]; Vector2 delta = p.position - transform.position;
            float max = Mathf.Max(.1f, radius - p.GetCurrentSize(ps) * .65f);
            if (delta.magnitude > max) { p.position = transform.position + (Vector3)(delta.normalized * max); p.velocity *= .15f; }
            Vector3 pos = p.position; pos.z = transform.position.z; p.position = pos;
            particles[i] = p;
        }
        ps.SetParticles(particles, count);
    }
    public void Clear()
    {
        if (ink != null) ink.Clear(false); if (specks != null) specks.Clear(false);
    }
    static Mesh BuildDrop(bool small)
    {
        string[] mask = small ? new[] { " ## ", "####", "### ", " #  " } : new[] {
            "       ## ", "      ### ", "     #### ", "    ##### ", "    ####  ",
            "   ###### ", "  ####### ", " ######## ", "######### ", "########  ", " ## ## #  " };
        var vertices = new List<Vector3>(); var colors = new List<Color>(); var uv = new List<Vector2>(); var indices = new List<int>();
        float pixel = 1f / mask.Length;
        for (int y = 0; y < mask.Length; y++)
        for (int x = 0; x < mask[y].Length; x++)
        {
            if (mask[y][x] != '#') continue;
            int start = vertices.Count;
            float left = (x - mask[0].Length * .5f) * pixel, bottom = (mask.Length * .5f - y - 1) * pixel;
            vertices.Add(new Vector3(left, bottom)); vertices.Add(new Vector3(left + pixel, bottom));
            vertices.Add(new Vector3(left, bottom + pixel)); vertices.Add(new Vector3(left + pixel, bottom + pixel));
            Color color = y < mask.Length / 3 ? Color.white : new Color(.72f, .83f, .9f, 1);
            for (int corner = 0; corner < 4; corner++) { colors.Add(color); uv.Add(Vector2.one * .5f); }
            indices.Add(start); indices.Add(start + 2); indices.Add(start + 1);
            indices.Add(start + 1); indices.Add(start + 2); indices.Add(start + 3);
        }
        var mesh = new Mesh { name = small ? "Pixel ink fleck" : "Pixel ink splash droplet", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds();
        return mesh;
    }
    void OnDestroy()
    {
        if (Application.isPlaying) { if (dropMesh != null) Destroy(dropMesh); if (speckMesh != null) Destroy(speckMesh); if (material != null) Destroy(material); }
        else { if (dropMesh != null) DestroyImmediate(dropMesh); if (speckMesh != null) DestroyImmediate(speckMesh); if (material != null) DestroyImmediate(material); }
    }
}
