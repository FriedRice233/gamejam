using UnityEngine;
using UnityEngine.UI;

// Keep regular pixel glyphs at every UI entry point. Requesting synthetic bold
// from a regular-only font can make Unity substitute a smooth system font.
public static class RegrowthPixelText
{
    static void Prepare(GUIStyle style)
    {
        style.font = RegrowthLocalization.Font;
        style.fontStyle = FontStyle.Normal;
    }
    static void Fit(Rect rect, string value, GUIStyle style)
    {
        var content = new GUIContent(value);
        while (style.fontSize > 8 &&
            (style.CalcHeight(content, rect.width) > rect.height ||
             (!style.wordWrap && style.CalcSize(content).x > rect.width)))
            style.fontSize--;
    }
    public static void Label(Rect rect, string value, GUIStyle style)
    {
        Font previousFont = style.font;
        FontStyle previousStyle = style.fontStyle;
        int previousSize = style.fontSize;
        Prepare(style);
        try { Fit(rect, value, style); GUI.Label(rect, value, style); }
        finally { style.font = previousFont; style.fontStyle = previousStyle; style.fontSize = previousSize; }
    }
    public static bool Button(Rect rect, string value, GUIStyle style)
    {
        Font previousFont = style.font;
        FontStyle previousStyle = style.fontStyle;
        int previousSize = style.fontSize;
        bool previousWrap = style.wordWrap;
        Prepare(style);
        style.wordWrap = false;
        try { Fit(rect, value, style); return GUI.Button(rect, value, style); }
        finally
        {
            style.font = previousFont; style.fontStyle = previousStyle;
            style.fontSize = previousSize; style.wordWrap = previousWrap;
        }
    }
    public static void Box(Rect rect, string value, GUIStyle style)
    {
        Prepare(style);
        GUI.Box(rect, value, style);
    }
    public static void Apply(Text label)
    {
        label.font = RegrowthLocalization.Font;
        label.fontStyle = FontStyle.Normal;
    }
}
