#if UNITY_EDITOR
// Keep the existing bridge command compatible. The old contact test expected
// a chewing sound on nonlethal hits; combat audio now distinguishes tentacle
// swings, actual feeding and each active skill.
public static class RegrowthHitAudioValidation
{
    public static void Run()
    {
        RegrowthCombatAudioValidation.Sample();
    }
}
#endif
