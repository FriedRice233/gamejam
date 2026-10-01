using UnityEngine;

[CreateAssetMenu(menuName = "Regrowth/Tuning")]
public class RegrowthTuning : ScriptableObject
{
    [Header("Prototype damage values - design document leaves these open")]
    [Tooltip("Ordinary creatures are passive; retained for legacy asset compatibility.")]
    [Min(0)] public int normalDamage = 0;
    [Min(1)] public int chargeEliteDamage = 2;
    [Min(1)] public int slowEliteDamage = 3;
    [Min(1)] public int prismEliteDamage = 2;
    [Min(1)] public int prismEliteHealth = 28;
    [Min(1)] public float prismCastRange = 9.5f;
    [Min(.5f)] public float prismCooldown = 2.2f;
    [Min(1)] public int bossDamage = 3;
    [Header("Combat")]
    public int biteDamage = 2;
    public int sweepDamage = 3;
    [Min(1)] public int remnantSweepDamage = 1;
    public float swimSpeed = 5;
    public float biteCooldown = .45f;
    public float sweepCooldown = 2;
    public float dashCooldown = 5;
    public float inkCooldown = 7;
    public float camouflageCooldown = 10;
    [Header("v0.9 skills")]
    [Min(.5f)] public float salivaCooldown = 8;
    [Min(.5f)] public float barrierCooldown = 12;
    [Min(.1f)] public float salivaRange = 3;
    [Min(.1f)] public float salivaDuration = 2;
    [Min(0)] public int salivaSizeAdvantage = 1;
    public int normalHealth = 4;
    public int eliteHealth = 24;
    public int bossHealth = 85;
    [Header("Fixed population")]
    public int shallowPopulation = 16;
    public int deepPopulation = 8;
    public float respawnSeconds = 5;
}
