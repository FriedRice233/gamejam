using UnityEngine;

[CreateAssetMenu(menuName = "Regrowth/Enemy Art", fileName = "RegrowthEnemyArt")]
public sealed class RegrowthEnemyArt : ScriptableObject
{
    [Tooltip("Four equal-canvas poses. Ordinary animals loop; elites and the whale use attack-state poses.")]
    public Sprite[] poses = new Sprite[4];
    [Min(.1f)] public float worldSize = 1.3f;
    public bool facesLeft;
    [Min(1)] public int nativeWidth = 48;
    public Material material;
    [Tooltip("Core hurtbox size as a fraction of the sprite canvas, excluding fins, claws and transparent margins.")]
    public Vector2 bodySize = new Vector2(.65f, .55f);
    [Tooltip("Core hurtbox offset as a fraction of the sprite canvas; the canvas center is zero.")]
    public Vector2 bodyOffset;
    [Tooltip("Mouth position in the original painted facing, as a fraction of the sprite canvas.")]
    public Vector2 mouthOffset = new Vector2(-.34f, 0);
    [Tooltip("For crawling enemies: distance from the canvas center down to the planted feet, divided by canvas height.")]
    [Range(0, .5f)] public float groundOffset = .5f;

    public bool IsComplete
    {
        get
        {
            if (poses == null || poses.Length != 4 || worldSize <= 0 || nativeWidth <= 0 || material == null) return false;
            for (int i = 0; i < poses.Length; i++) if (poses[i] == null) return false;
            return bodySize.x > 0 && bodySize.y > 0;
        }
    }
}
