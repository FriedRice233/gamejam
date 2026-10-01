using UnityEngine;

[CreateAssetMenu(menuName = "Regrowth/Tuning")]
public class RegrowthTuning : ScriptableObject
{
    [Header("Prototype damage values - design document leaves these open")]
    [Tooltip("Ordinary creatures are passive; retained for legacy asset compatibility.")]
    [Min(0)] public int normalDamage = 0;
    [Min(1)] public int chargeEliteDamage = 2;
    [Min(1)] public int slowEliteDamage = 3;
    [Min(1)] public int bossDamage = 3;
    [Header("Combat")]
    public int biteDamage = 2;
    public int sweepDamage = 3;
    [Min(1)] public int remnantSweepDamage = 1;
    public float swimSpeed = 5;
    public float biteCooldown = .45f;
    public float sweepCooldown = 2.5f;
    public float dashCooldown = 3;
    public float inkCooldown = 7;
    public float camouflageCooldown = 9;
    public int normalHealth = 4;
    public int eliteHealth = 24;
    public int bossHealth = 85;
    [Header("Fixed population")]
    public int shallowPopulation = 16;
    public int deepPopulation = 8;
    public float respawnSeconds = 5;
}
