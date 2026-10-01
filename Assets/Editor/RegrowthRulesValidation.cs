#if UNITY_EDITOR
using System.IO;
using UnityEditor;

// Compatibility command for the updated document. The v0.6 threshold assertions
// are retained in ArtDirection/skill-expansion-v02/before, not run against v0.9.
public static class RegrowthRulesValidation
{
    [MenuItem("Tools/Codex/Regrowth/Verify Current Gameplay Rules")]
    public static void RunLive()
    {
        RegrowthAbilityExpansionValidation.Verify();
        Directory.CreateDirectory("Logs/RulesUpdate");
        File.Copy("ArtDirection/skill-expansion-v02/validation.txt","Logs/RulesUpdate/rules-validation.txt",true);
    }
}
#endif
