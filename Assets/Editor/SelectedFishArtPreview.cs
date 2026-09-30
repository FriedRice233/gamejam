using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Preview the actual imported sprites without changing the open scene.
public sealed class SelectedFishArtPreview : EditorWindow
{
    private Sprite[][] sprites;
    private bool animate = true;
    private int row;
    private int frame;
    private bool bite;
    private double nextRepaint;
    private readonly string[] names = { "MELVIN", "PHILLIP", "CRAB" };
    private readonly string[] paths = { "Assets/Graphics/Whole/Melvin Orange.png", "Assets/Graphics/Whole/Phillip.png", "Assets/Graphics/Whole/Crab.png" };
    private readonly string[] directions = { "Right / Crab idle", "Left / Crab walk left", "Right up / Crab walk right", "Left up / Crab attack", "Right down / Crab turn left", "Left down / Crab turn right" };

    [MenuItem("Tools/Codex/Preview Selected Fish Art")]
    public static void Open()
    {
        var window = GetWindow<SelectedFishArtPreview>("Fish Art Preview", true, typeof(SceneView));
        window.minSize = new Vector2(700, 420);
        window.LoadSprites();
    }
    private void OnEnable() { LoadSprites(); }
    private void LoadSprites()
    {
        sprites = paths.Select(path => AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
            .OrderBy(s => int.Parse(s.name.Substring(s.name.LastIndexOf('_') + 1))).ToArray()).ToArray();
    }
    private void Update()
    {
        if (animate && EditorApplication.timeSinceStartup >= nextRepaint)
        {
            nextRepaint = EditorApplication.timeSinceStartup + 1.0 / 6;
            frame = (frame + 1) % 5;
            Repaint();
        }
    }
    private static void DrawSprite(Rect region, Sprite sprite, float scale)
    {
        if (sprite == null) return;
        Rect source = sprite.rect;
        float width = source.width / sprite.pixelsPerUnit * scale;
        float height = source.height / sprite.pixelsPerUnit * scale;
        Rect target = new Rect(region.center.x - width / 2, region.center.y - height / 2, width, height);
        GUI.DrawTextureWithTexCoords(target, sprite.texture,
            new Rect(source.x / sprite.texture.width, source.y / sprite.texture.height, source.width / sprite.texture.width, source.height / sprite.texture.height), true);
    }
    private void OnGUI()
    {
        if (sprites == null || sprites.Any(s => s.Length == 0)) { EditorGUILayout.HelpBox("Install the selected art before previewing.", MessageType.Info); return; }
        EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), new Color(0.055f, 0.09f, 0.13f));
        var title = new GUIStyle(EditorStyles.boldLabel) { fontSize = 23, normal = { textColor = new Color(0.9f, 0.96f, 1f) } };
        var muted = new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(0.6f, 0.74f, 0.83f) } };
        var label = new GUIStyle(EditorStyles.boldLabel) { fontSize = 18, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        GUI.Label(new Rect(24, 16, position.width - 48, 32), "SELECTED CHARACTER ART", title);
        GUI.Label(new Rect(24, 50, position.width - 48, 22), "Live Unity sprite preview  /  6 directions  /  original assets backed up", muted);
        animate = GUI.Toggle(new Rect(24, 88, 110, 20), animate, "Animate");
        row = EditorGUI.Popup(new Rect(135, 88, 230, 20), row, directions);
        bite = GUI.Toggle(new Rect(385, 88, 125, 20), bite, "Melvin bite");
        if (!animate) frame = EditorGUI.IntSlider(new Rect(525, 88, 180, 20), frame, 0, 4);
        float gap = 14;
        float cardWidth = (position.width - 48 - gap * 2) / 3;
        float cardHeight = Mathf.Max(240, position.height - 174);
        for (int i = 0; i < 3; i++)
        {
            Rect card = new Rect(24 + i * (cardWidth + gap), 128, cardWidth, cardHeight);
            EditorGUI.DrawRect(card, new Color(0.075f, 0.15f, 0.20f));
            GUI.Label(new Rect(card.x, card.y + 16, card.width, 30), names[i], label);
            int columns = i == 0 ? 6 : 5;
            int selected = row * columns + (i == 0 && bite ? 5 : frame);
            DrawSprite(new Rect(card.x + 12, card.y + 50, card.width - 24, card.height - 145), sprites[i][selected], Mathf.Min(110, cardWidth / 2.5f));
            float miniWidth = (card.width - 12) / 6;
            for (int direction = 0; direction < 6; direction++)
            {
                Rect mini = new Rect(card.x + 6 + direction * miniWidth, card.yMax - 100, miniWidth, 54);
                if (direction == row) EditorGUI.DrawRect(mini, new Color(0.12f, 0.24f, 0.3f));
                DrawSprite(mini, sprites[i][direction * columns + frame], miniWidth / 2.3f);
            }
            if (GUI.Button(new Rect(card.x + 12, card.yMax - 34, card.width - 24, 23), i == 2 ? "30 frames  |  Separate art prefab" : sprites[i].Length + " frames  |  Replacement installed"))
                EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(paths[i]));
        }
        GUI.Label(new Rect(24, position.height - 30, position.width - 48, 22), "Melvin and Phillip are connected. Crab is a new art asset; existing fish are preserved.", muted);
    }
}
