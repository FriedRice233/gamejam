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
        Rect image = new Rect(min.x, Screen.height - max.y, max.x - min.x, max.y - min.y);

        if (hitStyle == null) hitStyle = new GUIStyle(GUIStyle.none);

        if (showOptions)
        {
            DrawOptions();
            return;
        }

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

    private bool MenuButton(Rect image, Rect region)
    {
        Rect area = new Rect(image.x + region.x * image.width,
            image.y + region.y * image.height,
            region.width * image.width, region.height * image.height);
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
        float width = Mathf.Min(380f, Screen.width - 20f);
        Rect panel = new Rect((Screen.width - width) / 2f,
            Mathf.Max(10f, (Screen.height - 240f) / 2f), width, 240f);
        GUI.Box(panel, "OPTIONS");
        GUILayout.BeginArea(new Rect(panel.x + 24f, panel.y + 35f, width - 48f, 195f));
        GUILayout.Label("Master volume: " + Mathf.RoundToInt(AudioListener.volume * 100f) + "%");
        float volume = GUILayout.HorizontalSlider(AudioListener.volume, 0f, 1f);
        if (!Mathf.Approximately(volume, AudioListener.volume))
        {
            AudioListener.volume = volume;
            PlayerPrefs.SetFloat("MasterVolume", volume);
        }
        GUILayout.Space(16f);
        GUILayout.Label("Move: WASD   Tentacle Whip: Space   Skills: H J K L   Tentacles: Tab");
        GUILayout.Space(20f);
        if (GUILayout.Button("BACK", GUILayout.Height(36f)))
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
