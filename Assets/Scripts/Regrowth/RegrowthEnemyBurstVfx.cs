using UnityEngine;

public enum RegrowthEnemyBurstKind { CrabSlam, ChargeImpact, WhaleImpact }

// Detached world-space splashes finish after the attacker moves away. They
// remain presentation-only and follow the same pause state as combat.
public sealed class RegrowthEnemyBurstVfx : MonoBehaviour
{
    [SerializeField] RegrowthGame game;
    [SerializeField] RegrowthSkillMesh pixels;
    [SerializeField] float age, radius;
    [SerializeField] RegrowthEnemyBurstKind kind;
    bool finished;
    public int VertexCount { get { return pixels == null ? 0 : pixels.VertexCount; } }
    public float Age { get { return age; } }
    public RegrowthEnemyBurstKind Kind { get { return kind; } }
    public static RegrowthEnemyBurstVfx Spawn(RegrowthGame owner, Vector2 center, float size, RegrowthEnemyBurstKind type)
    {
        var node = new GameObject("Enemy burst - " + type);
        if(owner.actor!=null)node.transform.SetParent(owner.actor.parent,true);
        node.transform.position = center;
        var effect = node.AddComponent<RegrowthEnemyBurstVfx>();
        effect.game = owner; effect.radius = size; effect.kind = type;
        effect.pixels = RegrowthSkillMesh.Create(node.transform, "Enemy impact pixel batch", 20);
        effect.Render(); return effect;
    }
    void Update() { Advance(Time.deltaTime); }
    public void Advance(float seconds)
    {
        if (finished) return;
        if (game == null || game.Phase != RegrowthPhase.Playing) { Finish(); return; }
        if (Time.timeScale <= 0 || game.MenuOpen || game.PendingUpgrades > 0) return;
        age += Mathf.Max(0, seconds);
        if (age >= .65f) { Finish(); return; }
        Render();
    }
    void Finish() { finished = true; enabled = false; if (pixels != null) pixels.Clear(); Destroy(gameObject); }
    void Render()
    {
        pixels.Begin(); float t = Mathf.Clamp01(age / .65f), fade = 1 - t;
        Color water = new Color(.34f, .85f, 1, fade * .7f), foam = new Color(.89f, 1, 1, fade * .95f);
        float ring = radius * Mathf.Clamp01(t * 2.5f);
        pixels.Arc(Vector2.zero, Mathf.Max(.1f, ring), 0, 360, .11f * fade + .03f, water);
        pixels.Arc(Vector2.zero, Mathf.Max(.08f, ring * .83f), 0, 360, .055f, foam);
        if(age<.13f)pixels.Ellipse(Vector2.zero,Vector2.one*(.24f+radius*.10f),new Color(.85f,1,1,(1-age/.13f)*.6f));
        for(int i=0;i<24;i++)
        {
            Vector2 d=RegrowthSkillMesh.Direction(i*137.508f);
            Vector2 p=d*(radius*(.12f+t*(.55f+(i%5)*.1f)))+Vector2.up*(Mathf.Sin(t*Mathf.PI)*.25f-t*t*.2f);
            Color color=kind==RegrowthEnemyBurstKind.CrabSlam&&i%3==0?new Color(.89f,.62f,.30f,fade*.9f):foam;
            pixels.Line(p,p+d*.13f*fade,.045f+(i%3)*.016f,color);
        }
        pixels.End();
    }
    void OnDisable() { if(pixels!=null)pixels.Clear(); }
}
