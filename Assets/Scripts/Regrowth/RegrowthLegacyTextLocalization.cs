using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Compatibility for the original reef's serialized control label. Never
// enables an inactive HUD or restores hints removed from the new HUD.
[RequireComponent(typeof(Text))]
public sealed class RegrowthLegacyTextLocalization : MonoBehaviour
{
    [SerializeField] string key;
    Text label;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        SceneManager.sceneLoaded -= BindScene;
        SceneManager.sceneLoaded += BindScene;
    }
    static void BindScene(Scene scene, LoadSceneMode mode)
    {
        foreach (var root in scene.GetRootGameObjects())
        foreach (var text in root.GetComponentsInChildren<Text>(true))
        {
            RegrowthPixelText.Apply(text);
            if (!RegrowthLocalization.Matches("legacy.controls",text.text)) continue;
            var binding = text.GetComponent<RegrowthLegacyTextLocalization>();
            if (binding == null) binding = text.gameObject.AddComponent<RegrowthLegacyTextLocalization>();
            binding.key = "legacy.controls";
            binding.Refresh();
        }
    }
    void OnEnable() { RegrowthLocalization.Changed += Refresh; Refresh(); }
    void OnDisable() { RegrowthLocalization.Changed -= Refresh; }
    void Refresh()
    {
        if (string.IsNullOrEmpty(key)) return;
        if (label == null) label = GetComponent<Text>();
        RegrowthPixelText.Apply(label);
        label.text = RegrowthLocalization.Text(key);
    }
}
