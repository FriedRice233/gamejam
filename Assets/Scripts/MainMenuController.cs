using UnityEngine;
using UnityEngine.SceneManagement;

// The original menu labels are baked into a sprite. Match their hit areas
// to that sprite so they remain aligned at different Game view aspect ratios.
[RequireComponent(typeof(SpriteRenderer))]
public class MainMenuController : MonoBehaviour
{
    private SpriteRenderer menu;
    private bool showOptions;
    private bool loading;
    private GUIStyle hitStyle;
    private GUIStyle labelStyle, optionButton, optionTitle, menuLabel;
    private void OnEnable()
    {
        menu = GetComponent<SpriteRenderer>();
        hitStyle = labelStyle = optionButton = optionTitle = menuLabel = null;
    }

    private void Awake()
    {
        menu = GetComponent<SpriteRenderer>();
        AudioListener.volume = PlayerPrefs.GetFloat("MasterVolume", 1f);
    }

    private void OnGUI()
    {
        Camera camera = Camera.main;
        if (camera == null || menu.sprite == null || loading) return;

        Bounds bounds = menu.bounds;
        Vector3 min = camera.WorldToScreenPoint(bounds.min);
        Vector3 max = camera.WorldToScreenPoint(bounds.max);
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        Vector2 offset = new Vector2((Screen.width - 1280 * scale) / 2, (Screen.height - 720 * scale) / 2);
        Rect image = new Rect((min.x - offset.x) / scale, (Screen.height - max.y - offset.y) / scale,
            (max.x - min.x) / scale, (max.y - min.y) / scale);

        if (hitStyle == null) hitStyle = new GUIStyle(GUIStyle.none);
        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label) { font = RegrowthLocalization.Font, fontSize = 16, wordWrap = true };
            optionButton = new GUIStyle(GUI.skin.button) { font = RegrowthLocalization.Font, fontSize = 16 };
            optionTitle = new GUIStyle(labelStyle) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            menuLabel = new GUIStyle(optionTitle);
        }
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one * scale);
        try { DrawMenu(image); }
        finally { GUI.matrix = previous; }
    }
    private void DrawMenu(Rect image)
    {
        DrawTranslatedMenuLabel(image, new Rect(.42f, .54f, .16f, .075f), "menu.play");
        DrawTranslatedMenuLabel(image, new Rect(.39f, .635f, .22f, .075f), "menu.options");
        DrawTranslatedMenuLabel(image, new Rect(.43f, .73f, .14f, .075f), "menu.quit");
        if (showOptions)
        {
            DrawOptions();
            return;
        }

        RegrowthLanguageSelector.Draw(new Rect(1030, 662, 234, 42));
        if (MenuButton(image, new Rect(0.42f, 0.54f, 0.16f, 0.075f)))
        {
            loading = true;
            SceneManager.LoadScene("Level");
        }
        if (MenuButton(image, new Rect(0.39f, 0.635f, 0.22f, 0.075f)))
            showOptions = true;
        if (MenuButton(image, new Rect(0.43f, 0.73f, 0.14f, 0.075f)))
            Quit();
    }

    private static Rect MenuArea(Rect image, Rect region)
    {
        return new Rect(image.x + region.x * image.width,
            image.y + region.y * image.height,
            region.width * image.width, region.height * image.height);
    }
    private void DrawTranslatedMenuLabel(Rect image, Rect region, string key)
    {
        if (RegrowthLocalization.IsChinese)
        {
            Rect area = MenuArea(image, region);
            Color previous = GUI.color;
            GUI.color = new Color(.015f, .10f, .13f, 1);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = previous;
            menuLabel.fontSize = Mathf.Clamp(Mathf.RoundToInt(area.height * .56f), 12, 40);
            menuLabel.normal.textColor = new Color(.42f, .88f, .86f);
            GUI.Label(area, RegrowthLocalization.Text(key), menuLabel);
        }
    }
    private bool MenuButton(Rect image, Rect region)
    {
        Rect area = MenuArea(image, region);
        if (area.Contains(Event.current.mousePosition))
        {
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.18f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = previous;
        }
        return GUI.Button(area, GUIContent.none, hitStyle);
    }

    private void DrawOptions()
    {
        const float width = 420f;
        Rect panel = new Rect((1280 - width) / 2f, (720 - 390f) / 2f, width, 390f);
        Color previous = GUI.color;
        GUI.color = new Color(.015f, .035f, .065f, .88f);
        GUI.DrawTexture(new Rect(0, 0, 1280, 720), Texture2D.whiteTexture);
        GUI.color = new Color(.025f, .07f, .12f, 1);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = previous;
        GUI.Box(panel, GUIContent.none);
        GUI.Label(new Rect(panel.x, panel.y + 8, width, 30), RegrowthLocalization.Text("menu.options"), optionTitle);
        GUILayout.BeginArea(new Rect(panel.x + 24f, panel.y + 48f, width - 48f, 330f));
        GUILayout.Label(RegrowthLocalization.Text("menu.volume", Mathf.RoundToInt(AudioListener.volume * 100f)), labelStyle);
        float volume = GUILayout.HorizontalSlider(AudioListener.volume, 0f, 1f);
        if (!Mathf.Approximately(volume, AudioListener.volume))
        {
            AudioListener.volume = volume;
            PlayerPrefs.SetFloat("MasterVolume", volume);
        }
        GUILayout.Space(12f);
        GUILayout.Label(RegrowthLocalization.Text("menu.controls"), labelStyle);
        GUILayout.Space(12f);
        GUILayout.Label(RegrowthLocalization.Text("common.language"), labelStyle);
        RegrowthLanguageSelector.Draw(GUILayoutUtility.GetRect(1, 40, GUILayout.ExpandWidth(true)));
        GUILayout.Space(16f);
        if (GUILayout.Button(RegrowthLocalization.Text("menu.back"), optionButton, GUILayout.Height(36f)))
        {
            PlayerPrefs.Save();
            showOptions = false;
        }
        GUILayout.EndArea();
    }

    private void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
