using System.Collections.Generic;
using UnityEngine;

// Each live count is one painted silhouette. Gameplay slots remain independent
// of its topology, so severing a slot never reveals a modular art attachment.
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class RegrowthPlayerVisual : MonoBehaviour
{
    const string RuntimeMaterialName = "Regrowth Hero Art (Runtime)";
    const string BodyName = "Illustrated Player Body";
    const string FaceName = "Illustrated Player Face";
    const string MeshName = "Regrowth Whole Player Mesh";

    [SerializeField, HideInInspector] RegrowthGame game;
    [SerializeField, HideInInspector] RegrowthPlayerArt art;
    [SerializeField, HideInInspector] SpriteRenderer body;
    [SerializeField, HideInInspector] MeshRenderer wholeBody;
    [SerializeField, HideInInspector] SpriteRenderer face;
    [SerializeField, HideInInspector] Mesh mesh;
    [SerializeField, HideInInspector] Material material;
    [SerializeField, HideInInspector] Material originalMaterial;
    [SerializeField, HideInInspector] bool originalBodyEnabled;
    [SerializeField, HideInInspector] FishPixelStyle previousPixelStyle;
    [SerializeField, HideInInspector] bool pixelStyleWasEnabled;
    [SerializeField, HideInInspector] int previewCount = 4;
    [SerializeField, HideInInspector] float previewTime;
    [SerializeField, HideInInspector] bool previewFlip;
    [System.NonSerialized] Vector3[] rest, positions;
    [System.NonSerialized] Color[] colors;
    [System.NonSerialized] float[] freeWeights;
    [System.NonSerialized] Vector2[] limbDirections;
    [System.NonSerialized] float[] waveDelays;
    [System.NonSerialized] Sprite currentBody;
    [System.NonSerialized] RegrowthPlayerLimbRig currentRig;
    [System.NonSerialized] int[] vertexLimbs;
    [System.NonSerialized] float[] growthDistances, growthWeights, growthBends;
    [System.NonSerialized] Vector2[] growthAxes;
    [System.NonSerialized] float[] growthStemLengths;
    [SerializeField, HideInInspector] int[] paintedSlots = { -1, -1, -1, -1, -1, -1, -1, -1 };
    [SerializeField, HideInInspector] int mappedMask, mappedCount = -1;
    [SerializeField, HideInInspector] float[] limbGrowth = new float[8];
    [SerializeField, HideInInspector] float[] previewBirthTimes;
    [SerializeField, HideInInspector] Mesh portraitMesh, portraitFaceMesh;
    [SerializeField, HideInInspector] Material portraitMaterial;
    [SerializeField, HideInInspector] RenderTexture portraitTexture;
    [SerializeField, HideInInspector] Vector2 fluidOffset, fluidVelocity, smoothedVelocity;
    [SerializeField, HideInInspector] float fluidTime, fluidPhase;
    [SerializeField, HideInInspector] bool fluidInitialized;
    int visibleCount, visibleMask;
    float biteUntil, hurtUntil, dashUntil, lastTime, swim;
    bool feeding;
    RegrowthMealEffect feedingSource;
    Vector3 lastPosition;

    public RegrowthPlayerArt Art { get { return art; } }
    public Sprite CurrentBodySprite { get { return EnsureRig() ? currentBody : null; } }
    public Sprite CurrentFaceSprite { get { return EnsureRig() ? face.sprite : null; } }
    public Renderer BodyRenderer { get { return EnsureRig() ? wholeBody : null; } }
    public SpriteRenderer FaceRenderer { get { return EnsureRig() ? face : null; } }
    public int CurrentVisibleTentacles { get { return EnsureRig() ? visibleCount : 0; } }
    public bool IsTentacleVisible(int slot)
    {
        return slot >= 0 && slot < 8 && EnsureRig() && (visibleMask & (1 << slot)) != 0;
    }
    public float GetLimbGrowth(int slot) { return slot >= 0 && slot < 8 && EnsureRig() ? limbGrowth[slot] : 0; }
    public int GetPaintedLimbSlot(int ordinal) { return ordinal >= 0 && ordinal < mappedCount ? paintedSlots[ordinal] : -1; }
    public int GetVertexLimbSlot(int index)
    {
        if (!EnsureRig() || index < 0 || index >= vertexLimbs.Length) return -1;
        int ordinal = vertexLimbs[index];
        return ordinal >= 0 && ordinal < mappedCount ? paintedSlots[ordinal] : -1;
    }
    public float GetVertexGrowthWeight(int index)
    {
        return EnsureRig() && index >= 0 && index < growthWeights.Length ? growthWeights[index] : 0;
    }

    public void Initialize(RegrowthGame owner, SpriteRenderer renderer)
    {
        game = owner;
        Setup(owner.playerArt, renderer);
        mappedMask = 0;
        mappedCount = -1;
        ResetMotionPreview();
        lastPosition = transform.position;
        lastTime = Time.time;
        RefreshVisual(Time.time);
    }

    public void ConfigurePreview(RegrowthPlayerArt source, int count, float time, bool flip = false)
    {
        if (source == null || !source.IsComplete) return;
        game = null;
        previewCount = Mathf.Clamp(count, 0, 8);
        previewTime = time;
        previewFlip = flip;
        previewBirthTimes = null;
        Setup(source, GetComponent<SpriteRenderer>());
        ResetMotionPreview();
        AdvanceFluid(time, Vector2.zero);
        RenderPose(previewCount, (1 << previewCount) - 1, time, flip, Color.white, art.faceIdle, 0);
    }

    // Preview and gameplay feed the same water response. Velocity is in actor-local
    // coordinates before sprite mirroring, so upward motion always drags downward.
    public void ConfigureMotionPreview(RegrowthPlayerArt source, int count, float time, Vector2 localVelocity, bool flip = false)
    {
        if (source == null || !source.IsComplete) return;
        game = null;
        previewCount = Mathf.Clamp(count, 0, 8);
        previewTime = time;
        previewFlip = flip;
        previewBirthTimes = null;
        Setup(source, GetComponent<SpriteRenderer>());
        AdvanceFluid(time, localVelocity);
        RenderPose(previewCount, (1 << previewCount) - 1, time, flip, Color.white, art.faceIdle, swim);
    }

    public void ConfigureGrowthPreview(RegrowthPlayerArt source, int count, float time, float[] birthTimes, bool flip = false)
    {
        if (source == null || !source.IsComplete) return;
        game = null;
        previewCount = Mathf.Clamp(count, 0, 8);
        previewTime = time;
        previewFlip = flip;
        previewBirthTimes = birthTimes == null ? null : (float[])birthTimes.Clone();
        Setup(source, GetComponent<SpriteRenderer>());
        ResetMotionPreview();
        AdvanceFluid(time, Vector2.zero);
        RenderPose(previewCount, (1 << previewCount) - 1, time, flip, Color.white, art.faceIdle, 0);
    }

    public void ResetMotionPreview()
    {
        fluidOffset = fluidVelocity = smoothedVelocity = Vector2.zero;
        fluidInitialized = false;
        fluidPhase = 0;
        swim = 0;
    }

    void AdvanceFluid(float time, Vector2 velocity)
    {
        float elapsed = time - fluidTime;
        if (!fluidInitialized || elapsed < 0 || elapsed > .5f)
        {
            ResetMotionPreview();
            fluidInitialized = true;
            fluidTime = time;
            fluidPhase = time * 2.4f;
            return;
        }
        // LateUpdate and the paused skill portrait may request the same pose.
        if (elapsed <= 0) return;
        fluidTime = time;
        velocity = Vector2.ClampMagnitude(velocity, 16f);
        int steps = Mathf.CeilToInt(elapsed * 120f);
        float dt = elapsed / steps;
        for (int step = 0; step < steps; step++)
        {
            smoothedVelocity = Vector2.Lerp(smoothedVelocity, velocity, 1f - Mathf.Exp(-10f * dt));
            Vector2 current = Vector2.ClampMagnitude(smoothedVelocity / 4f, 1.25f);
            Vector2 target = -Vector2.Scale(current, new Vector2(.14f, .18f));
            fluidVelocity += ((target - fluidOffset) * 75f - fluidVelocity * 12f) * dt;
            fluidOffset += fluidVelocity * dt;
            swim = Mathf.Clamp(smoothedVelocity.magnitude / 4f, 0, 1.5f);
            fluidPhase += dt * (2.4f + 2.1f * swim);
        }
    }

    void Setup(RegrowthPlayerArt source, SpriteRenderer renderer)
    {
        if (source == null || !source.IsComplete) return;
        if (source == art && body == renderer && RigIsComplete()) return;
        bool changedArt = source != art;
        Release();
        if (changedArt) { mappedMask = 0; mappedCount = -1; }
        art = source;
        body = renderer;
        originalMaterial = body.sharedMaterial;
        originalBodyEnabled = body.enabled;
        previousPixelStyle = body.GetComponent<FishPixelStyle>();
        if (previousPixelStyle != null)
        {
            pixelStyleWasEnabled = previousPixelStyle.enabled;
            previousPixelStyle.enabled = false;
        }
        body.enabled = false;
        body.SetPropertyBlock(null);
        material = new Material(Shader.Find("Sprites/Default"))
        {
            name = RuntimeMaterialName,
            hideFlags = HideFlags.DontSave
        };
        var surface = new GameObject(BodyName);
        surface.transform.SetParent(transform, false);
        wholeBody = surface.AddComponent<MeshRenderer>();
        wholeBody.sharedMaterial = material;
        wholeBody.sortingLayerID = body.sortingLayerID;
        wholeBody.sortingOrder = body.sortingOrder;
        mesh = new Mesh { name = MeshName, hideFlags = HideFlags.DontSave };
        mesh.MarkDynamic();
        portraitMesh = new Mesh { name = "Regrowth Portrait Mesh", hideFlags = HideFlags.DontSave };
        portraitMesh.MarkDynamic();
        portraitFaceMesh = new Mesh { name = "Regrowth Portrait Face", hideFlags = HideFlags.DontSave };
        portraitMaterial = new Material(material) { name = "Regrowth Portrait Material", hideFlags = HideFlags.DontSave };
        surface.AddComponent<MeshFilter>().sharedMesh = mesh;
        var expression = new GameObject(FaceName);
        expression.transform.SetParent(transform, false);
        face = expression.AddComponent<SpriteRenderer>();
        face.sharedMaterial = material;
        face.sortingLayerID = body.sortingLayerID;
        face.sortingOrder = body.sortingOrder + 1;
        SetBodyForm(Mathf.Clamp(previewCount, 0, 8));
        face.sprite = art.faceIdle;
    }

    bool RigIsComplete()
    {
        int count = rest == null ? 0 : rest.Length;
        return body != null && !body.enabled && material != null && wholeBody != null &&
            face != null && mesh != null && wholeBody.sharedMaterial == material &&
            face.sharedMaterial == material && count > 0 &&
            positions != null && positions.Length == count && colors != null && colors.Length == count &&
            freeWeights != null && freeWeights.Length == count && limbDirections != null &&
            limbDirections.Length == count && waveDelays != null && waveDelays.Length == count &&
            vertexLimbs != null && vertexLimbs.Length == count && growthDistances != null &&
            growthDistances.Length == count && currentRig != null && growthAxes != null &&
            growthAxes.Length == currentRig.roots.Length && growthStemLengths != null && growthStemLengths.Length == growthAxes.Length &&
            growthBends != null && growthBends.Length == count &&
            growthWeights != null && growthWeights.Length == count && portraitMesh != null &&
            portraitFaceMesh != null && portraitMaterial != null && currentBody != null;
    }

    bool EnsureRig()
    {
        if (game == null && Application.isPlaying)
        {
            foreach (var candidate in FindObjectsOfType<RegrowthGame>())
                if (candidate.actor == transform) { game = candidate; break; }
        }
        RegrowthPlayerArt source = game != null ? game.playerArt : art;
        if (source == null || !source.IsComplete) return false;
        if (source == art && RigIsComplete()) return true;
        Setup(source, GetComponent<SpriteRenderer>());
        if (!RigIsComplete()) throw new System.InvalidOperationException("The seamless player visual could not be rebuilt.");
        if (game != null) RefreshVisual(Time.time);
        else RenderPose(previewCount, (1 << previewCount) - 1, previewTime, previewFlip, Color.white, art.faceIdle, 0);
        return true;
    }

    void OnEnable()
    {
        if (art != null || game != null) EnsureRig();
    }

    void SetBodyForm(int count)
    {
        Sprite sprite = art.bodyForms[count];
        if (currentBody == sprite) return;
        currentBody = sprite;
        currentRig = GetFormRig(count);
        body.sprite = sprite;
        int width = Mathf.RoundToInt(sprite.rect.width), height = Mathf.RoundToInt(sprite.rect.height);
        Color32[] pixels = sprite.texture.isReadable ? sprite.texture.GetPixels32() : null;
        int[] labels = BuildLimbLabels(sprite, count, pixels);
        var cells = new List<int>();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (pixels == null || pixels[(Mathf.RoundToInt(sprite.rect.y) + y) * sprite.texture.width +
                    Mathf.RoundToInt(sprite.rect.x) + x].a > 0) cells.Add(y * width + x);
        // Each painted pixel belongs to one branch. Sharing a triangle across
        // the transparent valley between two arms stretches that valley into a
        // visible sliver when only one arm grows. Adjacent pixels of the same
        // branch still meet at exactly identical deformed coordinates.
        int vertices = cells.Count * 4;
        rest = new Vector3[vertices];
        positions = new Vector3[vertices];
        colors = new Color[vertices];
        freeWeights = new float[vertices];
        limbDirections = new Vector2[vertices];
        waveDelays = new float[vertices];
        vertexLimbs = new int[vertices];
        growthDistances = new float[vertices];
        growthBends = new float[vertices];
        growthWeights = new float[vertices];
        var uv = new Vector2[vertices];
        var triangles = new int[cells.Count * 6];
        Rect r = sprite.rect;
        for (int cell = 0; cell < cells.Count; cell++)
        {
            int x = cells[cell] % width, y = cells[cell] / width;
            int owner = FindPixelOwner(sprite, count, labels, x, y);
            for (int corner = 0; corner < 4; corner++)
            {
                int i = cell * 4 + corner;
                float px = x + (corner % 2), py = y + (corner / 2);
                rest[i] = new Vector3((px - sprite.pivot.x) / sprite.pixelsPerUnit,
                    (py - sprite.pivot.y) / sprite.pixelsPerUnit, 0);
                Vector2 headSpace = new Vector2(rest[i].x / .70f,
                    (rest[i].y - (art.headLockY + .39f)) / .78f);
                // Protect the round head, not a horizontal band: curled side tips
                // sit above the face yet must still yield to the water.
                freeWeights[i] = Mathf.SmoothStep(0, 1, (headSpace.magnitude - 1f) / .7f);
                Vector2 fromRoot = (Vector2)rest[i] - new Vector2(0, art.headLockY);
                limbDirections[i] = fromRoot.normalized;
                waveDelays[i] = -fromRoot.magnitude * 4.8f + limbDirections[i].x * 1.3f;
                positions[i] = rest[i];
                colors[i] = Color.white;
                uv[i] = new Vector2((r.x + px) / sprite.texture.width, (r.y + py) / sprite.texture.height);
                vertexLimbs[i] = GrowthHeadProtected(rest[i]) ? -1 : owner;
            }
            int a = cell * 4, index = cell * 6;
            triangles[index] = a;
            triangles[index + 1] = a + 2;
            triangles[index + 2] = a + 1;
            triangles[index + 3] = a + 1;
            triangles[index + 4] = a + 2;
            triangles[index + 5] = a + 3;
        }
        mesh.Clear();
        mesh.indexFormat = vertices > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = positions;
        mesh.uv = uv;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        portraitMesh.Clear();
        portraitMesh.indexFormat = mesh.indexFormat;
        portraitMesh.vertices = positions;
        portraitMesh.uv = uv;
        portraitMesh.colors = colors;
        portraitMesh.triangles = triangles;
        portraitMesh.RecalculateBounds();
        BuildGrowthCoordinates(sprite, pixels);
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_MainTex", sprite.texture);
        wholeBody.SetPropertyBlock(properties);
    }

    RegrowthPlayerLimbRig GetFormRig(int count)
    {
        if (art.formRigs != null && count < art.formRigs.Length)
        {
            var configured = art.formRigs[count];
            if (configured != null && configured.roots != null && configured.tips != null &&
                configured.roots.Length == count && configured.tips.Length == count) return configured;
        }
        // Keeps previously installed data loadable until the editor imports rigs.
        var fallback = new RegrowthPlayerLimbRig { roots = new Vector2[count], tips = new Vector2[count] };
        for (int i = 0; i < count; i++)
        {
            float a = (count == 1 ? 270 : Mathf.Lerp(160, 380, i / (float)(count - 1))) * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            fallback.roots[i] = new Vector2(0, -.4f) + direction * .25f;
            fallback.tips[i] = new Vector2(0, -.4f) + direction * (.9f - .23f * Mathf.Abs(direction.y));
        }
        return fallback;
    }

    void UpdateLimbMapping(int count, int mask, bool flip)
    {
        if (count == mappedCount && mask == mappedMask) return;
        if (paintedSlots == null || paintedSlots.Length != 8) paintedSlots = new int[8];
        if (limbGrowth == null || limbGrowth.Length != 8) limbGrowth = new float[8];
        if (mappedCount < 0 && game == null && count > 4)
        {
            MatchLimbMapping(4, 15, flip);
            for (int stage = 5; stage <= count; stage++) MatchLimbMapping(stage, (1 << stage) - 1, flip);
            if (mappedMask == mask) return;
        }
        MatchLimbMapping(count, mask, flip);
    }

    void MatchLimbMapping(int count, int mask, bool flip)
    {
        var survivors = new List<int>();
        var oldTips = new List<Vector2>();
        RegrowthPlayerLimbRig previous = GetFormRig(Mathf.Max(0, mappedCount));
        for (int ordinal = 0; ordinal < mappedCount; ordinal++)
        {
            int slot = paintedSlots[ordinal];
            if (slot < 0 || (mask & (1 << slot)) == 0) continue;
            survivors.Add(slot);
            oldTips.Add(previous.tips[ordinal]);
        }
        RegrowthPlayerLimbRig next = GetFormRig(count);
        // Reserve the visible outer edge for the fifth/seventh newborn before
        // matching survivors. Keep that attachment when the actor later turns.
        int newbornEdge = -1;
        if (survivors.Count == count - 1 && (count == 5 || count == 7))
            newbornEdge = (count == 5) != flip ? 0 : count - 1;
        var chosen = new int[survivors.Count];
        var best = new int[survivors.Count];
        float bestCost = float.PositiveInfinity;
        MatchTargets(oldTips, next.tips, 0, 0, 0, chosen, best, ref bestCost, newbornEdge);
        for (int i = 0; i < 8; i++) paintedSlots[i] = -1;
        int assigned = 0;
        for (int i = 0; i < survivors.Count; i++)
        {
            paintedSlots[best[i]] = survivors[i];
            assigned |= 1 << survivors[i];
        }
        for (int slot = 0; slot < 8; slot++)
        {
            if ((mask & (1 << slot)) == 0 || (assigned & (1 << slot)) != 0) continue;
            for (int ordinal = 0; ordinal < count; ordinal++)
                if (paintedSlots[ordinal] < 0) { paintedSlots[ordinal] = slot; break; }
        }
        mappedMask = mask;
        mappedCount = count;
    }

    void MatchTargets(List<Vector2> oldTips, Vector2[] targets, int index, int start, float cost,
        int[] chosen, int[] best, ref float bestCost, int newbornEdge)
    {
        if (cost >= bestCost) return;
        if (index == oldTips.Count)
        {
            bestCost = cost;
            System.Array.Copy(chosen, best, chosen.Length);
            return;
        }
        Vector2 origin = new Vector2(0, art.headLockY);
        Vector2 oldDirection = (oldTips[index] - origin).normalized;
        int last = targets.Length - (oldTips.Count - index);
        for (int target = start; target <= last; target++)
        {
            if (target == newbornEdge) continue;
            Vector2 direction = (targets[target] - origin).normalized;
            float distance = (oldDirection - direction).sqrMagnitude + .15f * (oldTips[index] - targets[target]).sqrMagnitude;
            chosen[index] = target;
            MatchTargets(oldTips, targets, index + 1, target + 1, cost + distance, chosen, best, ref bestCost, newbornEdge);
        }
    }

    bool GrowthHeadProtected(Vector2 point)
    {
        if (point.y < art.headLockY) return false;
        Vector2 head = new Vector2(point.x / .70f, (point.y - (art.headLockY + .39f)) / .78f);
        return head.sqrMagnitude <= 1;
    }

    int[] BuildLimbLabels(Sprite sprite, int count, Color32[] pixels)
    {
        int width = Mathf.RoundToInt(sprite.rect.width), height = Mathf.RoundToInt(sprite.rect.height);
        int[] labels = null;
        if (count > 0 && pixels != null)
        {
            var allowed = new bool[width * height];
            labels = new int[allowed.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    Vector2 p = new Vector2(x + .5f - sprite.pivot.x, y + .5f - sprite.pivot.y) / sprite.pixelsPerUnit;
                    int source = (Mathf.RoundToInt(sprite.rect.y) + y) * sprite.texture.width + Mathf.RoundToInt(sprite.rect.x) + x;
                    int solidAlpha = count == 8 ? 128 : 16;
                    allowed[index] = pixels[source].a > solidAlpha && !GrowthHeadProtected(p);
                    labels[index] = -1;
                }
            }
            var queue = new Queue<int>();
            for (int limb = 0; limb < count; limb++)
            {
                Vector2 tip = currentRig.tips[limb] * sprite.pixelsPerUnit + sprite.pivot;
                float best = float.PositiveInfinity;
                int seed = -1;
                for (int index = 0; index < allowed.Length; index++)
                {
                    if (!allowed[index] || labels[index] >= 0) continue;
                    float dx = index % width + .5f - tip.x, dy = index / width + .5f - tip.y;
                    float d = dx * dx + dy * dy;
                    if (d < best) { best = d; seed = index; }
                }
                if (seed >= 0) { labels[seed] = limb; queue.Enqueue(seed); }
            }
            while (queue.Count > 0)
            {
                int pixel = queue.Dequeue(), x = pixel % width, y = pixel / width;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if ((dx == 0 && dy == 0) || x + dx < 0 || x + dx >= width || y + dy < 0 || y + dy >= height) continue;
                        int neighbor = (y + dy) * width + x + dx;
                        if (!allowed[neighbor] || labels[neighbor] >= 0) continue;
                        labels[neighbor] = labels[pixel];
                        queue.Enqueue(neighbor);
                    }
                }
            }
        }
        return labels;
    }

    int FindPixelOwner(Sprite sprite, int count, int[] labels, int x, int y)
    {
        Vector2 point = new Vector2(x + .5f - sprite.pivot.x, y + .5f - sprite.pivot.y) / sprite.pixelsPerUnit;
        if (count == 0 || GrowthHeadProtected(point)) return -1;
        int width = Mathf.RoundToInt(sprite.rect.width), height = Mathf.RoundToInt(sprite.rect.height);
        if (labels != null && labels[y * width + x] >= 0) return labels[y * width + x];
        int owner = -1;
        float nearest = float.PositiveInfinity;
        if (labels != null)
        {
            for (int dy = -3; dy <= 3; dy++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px < 0 || px >= width || py < 0 || py >= height) continue;
                    int label = labels[py * width + px];
                    float d = dx * dx + dy * dy;
                    if (label >= 0 && d < nearest) { nearest = d; owner = label; }
                }
            }
            // The eight-arm painting has a faint outer glow. It follows the
            // nearest solid branch but must not create false stem connections.
            if (count == 8)
            {
                for (int radius = 4; radius <= Mathf.Max(width, height) && radius * radius <= nearest; radius++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius) continue;
                            int px = x + dx, py = y + dy;
                            if (px < 0 || px >= width || py < 0 || py >= height) continue;
                            int label = labels[py * width + px];
                            float d = dx * dx + dy * dy;
                            if (label >= 0 && d < nearest) { nearest = d; owner = label; }
                        }
                    }
                }
            }
        }
        else
        {
            for (int limb = 0; limb < count; limb++)
            {
                float d = (point - currentRig.tips[limb]).sqrMagnitude;
                if (d < nearest) { nearest = d; owner = limb; }
            }
        }
        return owner;
    }

    void BuildGrowthCoordinates(Sprite sprite, Color32[] pixels)
    {
        growthAxes = new Vector2[currentRig.roots.Length];
        growthStemLengths = new float[growthAxes.Length];
        var anchors = new float[growthAxes.Length];
        for (int limb = 0; limb < growthAxes.Length; limb++)
        {
            Vector2 axis = (currentRig.tips[limb] - currentRig.roots[limb]).normalized;
            if (axis.sqrMagnitude < .5f) axis = Vector2.down;
            growthAxes[limb] = axis;
            anchors[limb] = Vector2.Dot(currentRig.roots[limb], axis);
        }
        // Every branch has one fixed cross-section. Place it beyond its painted
        // joins with the head and adjacent roots, so shortening cannot open a seam. A
        // single plane also avoids shearing pixels along a curved head contour.
        var joins = new Dictionary<Vector3, int>();
        var solid = new bool[rest.Length];
        int solidAlpha = growthAxes.Length == 8 ? 128 : 16;
        for (int first = 0; first < rest.Length; first += 4)
        {
            int x = Mathf.RoundToInt(rest[first].x * sprite.pixelsPerUnit + sprite.pivot.x + sprite.rect.x);
            int y = Mathf.RoundToInt(rest[first].y * sprite.pixelsPerUnit + sprite.pivot.y + sprite.rect.y);
            bool painted = pixels == null || pixels[y * sprite.texture.width + x].a > solidAlpha;
            for (int corner = first; corner < first + 4; corner++) solid[corner] = painted;
        }
        for (int index = 0; index < rest.Length; index++)
        {
            if (!solid[index]) continue;
            int owner = vertexLimbs[index];
            if (owner < 0 && !GrowthHeadProtected(rest[index])) continue;
            int mask = 1 << (owner < 0 ? 8 : owner);
            int existing;
            joins.TryGetValue(rest[index], out existing);
            joins[rest[index]] = existing | mask;
        }
        for (int index = 0; index < rest.Length; index++)
        {
            int owner = vertexLimbs[index];
            if (owner < 0) continue;
            int joined;
            joins.TryGetValue(rest[index], out joined);
            bool rootJoin = (joined & (1 << 8)) != 0 ||
                Vector2.Distance(rest[index], currentRig.roots[owner]) <= .12f;
            // A curled tip touching a neighbour (or a faint glow between arms)
            // is not a root attachment: it may separate as this arm shortens.
            if (solid[index] && rootJoin && (joined & (joined - 1)) != 0)
                anchors[owner] = Mathf.Max(anchors[owner], Vector2.Dot(rest[index], growthAxes[owner]));
            int first = index - index % 4;
            for (int corner = first; corner < first + 4; corner++)
                if (GrowthHeadProtected(rest[corner]))
                    anchors[owner] = Mathf.Max(anchors[owner], Vector2.Dot(rest[corner], growthAxes[owner]));
        }
        for (int index = 0; index < rest.Length; index++)
        {
            Vector2 point = rest[index];
            int owner = vertexLimbs[index];
            if (owner < 0) continue;
            Vector2 axis = growthAxes[owner];
            float distance = Vector2.Dot(point, axis) - anchors[owner];
            growthDistances[index] = Mathf.Max(0, distance);
            growthWeights[index] = Mathf.SmoothStep(0, 1, Mathf.Clamp01(distance * sprite.pixelsPerUnit / 2f));
        }
        // Shorten the centre curve along with the arm, while retaining every
        // cross-section's painted thickness. Keeping a full-size curl on a short
        // stem otherwise folds its silhouette into a sharp hook.
        float step = 2f / sprite.pixelsPerUnit;
        for (int limb = 0; limb < growthAxes.Length; limb++)
        {
            Vector2 axis = growthAxes[limb], normal = new Vector2(-axis.y, axis.x);
            float length = 0;
            var samples = new List<Vector2>();
            for (int first = 0; first < rest.Length; first += 4)
            {
                if (!solid[first] || vertexLimbs[first] != limb) continue;
                Vector2 center = (rest[first] + rest[first + 3]) * .5f;
                float along = Vector2.Dot(center, axis) - anchors[limb];
                samples.Add(new Vector2(along, Vector2.Dot(center, normal)));
                length = Mathf.Max(length, along);
            }
            // Keep the rounded tip at its native size, including its outline.
            // Only the connecting stem shortens; the cap moves as one piece.
            float capLength = Mathf.Min(8f / sprite.pixelsPerUnit, length * .3f);
            growthStemLengths[limb] = Mathf.Max(step, length - capLength);
            int sections = Mathf.Max(2, Mathf.CeilToInt(length / step) + 1);
            var centers = new float[sections];
            for (int section = 0; section < sections; section++)
            {
                float total = 0, weight = 0, closest = float.PositiveInfinity, fallback = 0;
                foreach (Vector2 sample in samples)
                {
                    float d = Mathf.Abs(sample.x - section * step);
                    if (d < closest) { closest = d; fallback = sample.y; }
                    float w = Mathf.Max(0, 1 - d / (step * 3));
                    total += sample.y * w; weight += w;
                }
                centers[section] = weight > 0 ? total / weight : fallback;
            }
            for (int index = 0; index < rest.Length; index++)
            {
                if (vertexLimbs[index] != limb || growthDistances[index] <= 0) continue;
                float section = Mathf.Clamp(Mathf.Min(growthDistances[index], growthStemLengths[limb]) / step, 0, sections - 1);
                int lower = Mathf.FloorToInt(section);
                float center = Mathf.Lerp(centers[lower], centers[Mathf.Min(lower + 1, sections - 1)], section - lower);
                growthBends[index] = (center - centers[0]) * growthWeights[index];
            }
        }
    }

    static float GrowthAt(float age)
    {
        float size = .25f;
        for (int milestone = 1; milestone <= 3; milestone++)
            size += .25f * Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - milestone + .15f) / .15f));
        return size;
    }

    public void PlayBite() { biteUntil = Time.time + .18f; }
    public void SetFeeding(RegrowthMealEffect source, bool value)
    {
        if (value) { feedingSource = source; feeding = true; }
        else if (feedingSource == source) { feedingSource = null; feeding = false; }
    }
    public void PlayHurt() { hurtUntil = Time.time + .7f; }
    public void PlayDash() { dashUntil = Time.time + .24f; }

    public void RefreshVisual(float time)
    {
        if (!EnsureRig() || game == null) return;
        float elapsed = Mathf.Max(0, time - lastTime);
        Vector2 velocity = Vector2.zero;
        if (elapsed > 0)
        {
            Vector3 travel = transform.position - lastPosition;
            // A scene reposition or respawn must not become a violent water impulse.
            if (elapsed <= .5f && travel.sqrMagnitude < 4f)
                velocity = transform.InverseTransformDirection(travel / elapsed);
        }
        AdvanceFluid(time, velocity);
        lastPosition = transform.position;
        lastTime = time;
        Sprite expression = art.faceIdle;
        if (game.Phase == RegrowthPhase.Dead) expression = art.faceDead;
        else if (time < hurtUntil) expression = art.faceHurt;
        else if (time < dashUntil) expression = art.faceDash;
        else if (feeding) expression = art.faceBite;
        else if (Mathf.Repeat(time + .8f, 4.6f) > 4.43f) expression = art.faceBlink;
        Color tint = time < hurtUntil ? new Color(1, .68f, .79f) :
            game.SkillVisual != null ? game.SkillVisual.BodyTint :
            time < game.CamoUntil ? new Color(.5f, 1, 1, .4f) : Color.white;
        int count = 0, mask = 0;
        for (int i = 0; i < 8; i++)
        {
            if (!game.SlotAlive(i)) continue;
            count++;
            mask |= 1 << i;
        }
        RenderPose(count, mask, time, game.facing.x < 0, tint, expression,
            time < dashUntil ? 1.5f : swim);
    }

    void RenderPose(int count, int mask, float time, bool flip, Color tint, Sprite expression, float motion)
    {
        if (!EnsureRig()) return;
        count = Mathf.Clamp(count, 0, 8);
        UpdateLimbMapping(count, mask, flip);
        SetBodyForm(count);
        float[] births = game != null ? game.regrewAt : previewBirthTimes;
        for (int slot = 0; slot < 8; slot++)
            limbGrowth[slot] = (mask & (1 << slot)) == 0 ? 0 :
                births != null && slot < births.Length ? GrowthAt(time - births[slot]) : 1;
        visibleCount = count;
        visibleMask = mask;
        body.flipX = flip;
        body.color = tint;
        wholeBody.transform.localScale = new Vector3(flip ? -1 : 1, 1, 1);
        Vector2 drag = fluidOffset;
        if (flip) drag.x = -drag.x;
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 point = rest[i];
            float blend = freeWeights[i];
            int ordinal = vertexLimbs[i];
            float size = ordinal >= 0 && ordinal < count ? limbGrowth[paintedSlots[ordinal]] : 1;
            if (size < 1 && growthDistances[i] > 0)
            {
                float distance = growthDistances[i];
                float collar = 2f / currentBody.pixelsPerUnit;
                float t = Mathf.Clamp01(distance / collar);
                // Integrating the collar's smoothstep keeps axial derivatives
                // between size and one, even for a quarter-length newborn arm.
                float integral = collar * (t * t * t - .5f * t * t * t * t) + Mathf.Max(0, distance - collar);
                float capDistance = Mathf.Max(0, distance - growthStemLengths[ordinal]);
                float capT = Mathf.Clamp01(capDistance / collar);
                integral -= collar * (capT * capT * capT - .5f * capT * capT * capT * capT) + Mathf.Max(0, capDistance - collar);
                Vector2 shortening = growthAxes[ordinal] * ((1 - size) * integral);
                Vector2 normal = new Vector2(-growthAxes[ordinal].y, growthAxes[ordinal].x);
                shortening += normal * ((1 - size) * growthBends[i]);
                point.x -= shortening.x;
                point.y -= shortening.y;
            }
            Vector2 radial = limbDirections[i];
            Vector2 tangent = new Vector2(-radial.y, radial.x);
            float phase = fluidPhase + waveDelays[i];
            float amplitude = .028f + .05f * motion;
            Vector2 flow = drag + tangent * (Mathf.Sin(phase) * amplitude) +
                radial * (Mathf.Sin(phase - .8f) * amplitude * .24f);
            // Upward strokes gather the free tips; descending lets them open out.
            // The central arm in odd counts crosses x=0. A sign step would
            // squeeze its two halves through each other during upward travel.
            flow.x += Mathf.Clamp(rest[i].x / .45f, -1f, 1f) * fluidOffset.y * .22f;
            if (count == 4 && (ordinal == 0 || ordinal == 3) && flow.y > 0) flow.y *= .65f;
            flow = Vector2.ClampMagnitude(flow, .24f) * blend * size * size;
            point.x += flow.x;
            point.y += flow.y;
            if (game != null && game.MeleeAttack != null)
                point = game.MeleeAttack.DeformArm(point, rest[i], ordinal, currentRig, flip);
            if (game != null && game.SkillVisual != null)
                point = game.SkillVisual.DeformArm(point, rest[i], ordinal, currentRig, flip, size, growthDistances[i],
                    ordinal >= 0 && ordinal < growthAxes.Length ? growthAxes[ordinal] : Vector2.zero);
            positions[i] = point;
            colors[i] = tint;
        }
        mesh.vertices = positions;
        mesh.colors = colors;
        mesh.RecalculateBounds();
        face.sprite = expression;
        face.flipX = flip;
        face.color = tint;
        face.transform.localPosition = new Vector3(art.faceOffset.x * (flip ? -1 : 1), art.faceOffset.y, 0);
    }

    public void DrawPortrait(Rect area)
    {
        if (!EnsureRig()) return;
        if (game != null) RefreshVisual(Time.time);
        if (Event.current == null || Event.current.type == EventType.Repaint)
            RenderPortrait(Mathf.CeilToInt(area.width), Mathf.CeilToInt(area.height));
        if (portraitTexture == null) return;
        Color previous = GUI.color;
        try
        {
            GUI.color = body.color;
            GUI.DrawTexture(area, portraitTexture, ScaleMode.StretchToFill, true);
        }
        finally { GUI.color = previous; }
    }

    // The caller may read this target but must not destroy it. Both the game UI
    // and editor checks receive the actual deformed silhouette, including buds.
    public RenderTexture RenderPortrait(int width, int height)
    {
        if (!EnsureRig()) return null;
        width = Mathf.Clamp(width, 32, 2048);
        height = Mathf.Clamp(height, 32, 2048);
        if (portraitTexture == null || portraitTexture.width != width || portraitTexture.height != height)
        {
            if (portraitTexture != null) { portraitTexture.Release(); DestroyOwned(portraitTexture); }
            portraitTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "Regrowth Live Portrait",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            portraitTexture.Create();
        }
        Bounds bounds = art.bodyForms[0].bounds;
        for (int i = 1; i < art.bodyForms.Length; i++) bounds.Encapsulate(art.bodyForms[i].bounds);
        float density = Mathf.Min(width / (bounds.size.x + .16f), height / (bounds.size.y + .16f));
        Vector2 origin = new Vector2(width * .5f - bounds.center.x * density,
            height * .5f + bounds.center.y * density);
        float mirror = body.flipX ? -1 : 1;
        portraitMesh.vertices = positions;
        portraitMesh.RecalculateBounds();
        PreparePortraitFace();
        RenderTexture previousTarget = RenderTexture.active;
        bool pushed = false;
        try
        {
            RenderTexture.active = portraitTexture;
            GL.PushMatrix();
            pushed = true;
            GL.LoadPixelMatrix(0, width, height, 0);
            GL.modelview = Matrix4x4.identity;
            GL.Clear(true, true, Color.clear);
            portraitMaterial.SetColor("_Color", Color.white);
            portraitMaterial.SetTexture("_MainTex", currentBody.texture);
            if (portraitMaterial.SetPass(0))
                Graphics.DrawMeshNow(portraitMesh, Matrix4x4.TRS(origin, Quaternion.identity,
                    new Vector3(density * mirror, -density, 1)));
            portraitMaterial.SetTexture("_MainTex", face.sprite.texture);
            Vector2 faceOrigin = origin + new Vector2(art.faceOffset.x * mirror, -art.faceOffset.y) * density;
            if (portraitMaterial.SetPass(0))
                Graphics.DrawMeshNow(portraitFaceMesh, Matrix4x4.TRS(faceOrigin, Quaternion.identity,
                    new Vector3(density * mirror, -density, 1)));
        }
        finally
        {
            if (pushed) GL.PopMatrix();
            RenderTexture.active = previousTarget;
        }
        return portraitTexture;
    }

    void PreparePortraitFace()
    {
        Sprite sprite = face.sprite;
        Vector2 min = -sprite.pivot / sprite.pixelsPerUnit;
        Vector2 size = sprite.rect.size / sprite.pixelsPerUnit;
        Rect r = sprite.rect;
        float left = r.x / sprite.texture.width, right = r.xMax / sprite.texture.width;
        float bottom = r.y / sprite.texture.height, top = r.yMax / sprite.texture.height;
        portraitFaceMesh.Clear();
        portraitFaceMesh.vertices = new[]
        {
            new Vector3(min.x, min.y), new Vector3(min.x + size.x, min.y),
            new Vector3(min.x, min.y + size.y), new Vector3(min.x + size.x, min.y + size.y)
        };
        portraitFaceMesh.uv = new[] { new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(left, top), new Vector2(right, top) };
        portraitFaceMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        portraitFaceMesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        portraitFaceMesh.RecalculateBounds();
    }

    public void AddDetachedVisual(Transform remnant, int slot)
    {
        if (slot < 0 || slot >= 8 || !EnsureRig()) return;
        int side = slot == 0 || slot == 2 || slot == 5 || slot == 7 ? -1 : 1;
        if (body.flipX) side *= -1;
        var detached = new GameObject("Detached Illustrated Tentacle");
        detached.transform.SetParent(remnant, false);
        detached.transform.localPosition = Vector3.Scale(new Vector3(side * .32f, -.6f, 0), transform.localScale);
        detached.transform.localRotation = Quaternion.Euler(0, 0, -side * 12);
        detached.transform.localScale = Vector3.Scale(new Vector3(side, 1, 1), transform.localScale);
        var renderer = detached.AddComponent<SpriteRenderer>();
        renderer.sprite = art.detachedTentacle;
        renderer.sharedMaterial = new Material(material) { name = "Regrowth Detached Art (Runtime)", hideFlags = HideFlags.DontSave };
        renderer.sortingLayerID = body.sortingLayerID;
        renderer.sortingOrder = body.sortingOrder;
        detached.AddComponent<RegrowthDetachedTentacle>().Initialize(renderer);
    }

    void OnDestroy() { Release(false); }

    void Release(bool detachRoots = true)
    {
        var meshes = new HashSet<Mesh>();
        var materials = new HashSet<Material>();
        var roots = new HashSet<GameObject>();
        if (mesh != null) meshes.Add(mesh);
        if (portraitMesh != null) meshes.Add(portraitMesh);
        if (portraitFaceMesh != null) meshes.Add(portraitFaceMesh);
        if (material != null) materials.Add(material);
        if (portraitMaterial != null) materials.Add(portraitMaterial);
        if (portraitTexture != null)
        {
            portraitTexture.Release();
            DestroyOwned(portraitTexture);
        }
        if (wholeBody != null) roots.Add(wholeBody.gameObject);
        if (face != null) roots.Add(face.gameObject);
        // Cache objects are not serialized. Recover exact owned native objects
        // after a domain reload, including obsolete modular children on upgrade.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            bool owned = child.name == BodyName || child.name == FaceName;
            for (int slot = 0; !owned && slot < 8; slot++)
                owned = child.name == "Tentacle " + (slot + 1) + " - Illustrated";
            if (!owned) continue;
            roots.Add(child.gameObject);
            var filter = child.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null &&
                (filter.sharedMesh.name == MeshName || filter.sharedMesh.name.StartsWith("Player Tentacle ")))
                meshes.Add(filter.sharedMesh);
            var renderer = child.GetComponent<Renderer>();
            if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.name == RuntimeMaterialName)
                materials.Add(renderer.sharedMaterial);
        }
        if (body != null)
        {
            body.enabled = originalBodyEnabled;
            if (body.sharedMaterial != null && body.sharedMaterial.name == RuntimeMaterialName)
            {
                materials.Add(body.sharedMaterial);
                body.sharedMaterial = originalMaterial;
            }
        }
        foreach (var root in roots)
        {
            if (detachRoots)
            {
                root.SetActive(false);
                root.transform.SetParent(null, false);
            }
            DestroyOwned(root);
        }
        foreach (var item in meshes) DestroyOwned(item);
        foreach (var item in materials) DestroyOwned(item);
        if (previousPixelStyle != null) previousPixelStyle.enabled = pixelStyleWasEnabled;
        wholeBody = null;
        face = null;
        mesh = null;
        material = null;
        portraitMesh = portraitFaceMesh = null;
        portraitMaterial = null;
        portraitTexture = null;
        currentBody = null;
        currentRig = null;
        rest = positions = null;
        colors = null;
        freeWeights = waveDelays = null;
        limbDirections = null;
        vertexLimbs = null;
        growthDistances = growthWeights = growthBends = growthStemLengths = null;
        growthAxes = null;
    }

    static void DestroyOwned(Object value)
    {
        if (Application.isPlaying) Destroy(value);
        else DestroyImmediate(value);
    }
}

[RequireComponent(typeof(SpriteRenderer))]
sealed class RegrowthDetachedTentacle : MonoBehaviour
{
    [SerializeField, HideInInspector] SpriteRenderer visual;
    [SerializeField, HideInInspector] Vector3 origin;
    [SerializeField, HideInInspector] Quaternion rotation;
    [SerializeField, HideInInspector] float born;
    [SerializeField, HideInInspector] Material ownedMaterial;
    [SerializeField, HideInInspector] bool initialized;

    void OnEnable()
    {
        if (visual == null) visual = GetComponent<SpriteRenderer>();
        if (!initialized) Initialize(visual);
        else if (ownedMaterial == null && visual.sharedMaterial != null &&
            visual.sharedMaterial.name == "Regrowth Detached Art (Runtime)")
            ownedMaterial = visual.sharedMaterial;
    }

    public void Initialize(SpriteRenderer renderer)
    {
        visual = renderer;
        ownedMaterial = renderer.sharedMaterial;
        origin = transform.localPosition;
        rotation = transform.localRotation;
        born = Time.time;
        initialized = true;
    }

    void LateUpdate()
    {
        float age = Time.time - born;
        transform.localPosition = origin + new Vector3(Mathf.Sin(age * 1.8f) * .08f, -.12f * age, 0);
        transform.localRotation = rotation * Quaternion.Euler(0, 0, Mathf.Sin(age * 2) * 8);
        visual.color = new Color(1, 1, 1, Mathf.Clamp01((6f - age) / 1.2f));
    }

    void OnDestroy()
    {
        if (ownedMaterial == null) return;
        if (Application.isPlaying) Destroy(ownedMaterial);
        else DestroyImmediate(ownedMaterial);
    }
}
