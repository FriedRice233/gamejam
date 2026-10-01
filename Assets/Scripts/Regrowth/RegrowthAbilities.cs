using UnityEngine;

// Stable library IDs; up to four active abilities can be held at once.
public static class RegrowthAbilities
{
    public const int Siphon = 7, Saliva = 8, Barrier = 9, Count = 10;
    public static readonly int[] ActiveCandidates = {0,1,4,6,8,9};
    public static readonly int[] PassiveCandidates = {2,3,5,7};
    public static bool IsActive(int id) { return id==0||id==1||id==4||id==6||id==8||id==9; }
    public static string[] Names { get { return RegrowthLocalization.AbilityNames; } }
    public static string[] Effects { get { return RegrowthLocalization.AbilityEffects; } }
    public static string[] Remnants { get { return RegrowthLocalization.AbilityRemnants; } }
    public static Color ColorFor(int id)
    {
        if(id==8)return new Color(.81f,.95f,.38f);
        if(id==9)return new Color(.3f,.8f,1);
        if(id==7||id==5)return new Color(.57f,.96f,.53f);
        if(id==4||id==6)return new Color(.7f,.67f,1);
        return new Color(.36f,.94f,.89f);
    }
}
