using UnityEngine;

public static class RegrowthLanguageSelector
{
    static GUIStyle style;
    public static void Draw(Rect rect, int fontSize = 16)
    {
        if (style == null) style = new GUIStyle(GUI.skin.button) { font = RegrowthLocalization.Font, alignment = TextAnchor.MiddleCenter };
        style.fontSize = fontSize;
        float width = (rect.width - 8) / 2;
        Button(new Rect(rect.x, rect.y, width, rect.height), "English", RegrowthLanguage.English);
        Button(new Rect(rect.x + width + 8, rect.y, width, rect.height), "中文", RegrowthLanguage.Chinese);
    }
    static void Button(Rect rect, string label, RegrowthLanguage language)
    {
        Color old = GUI.backgroundColor;
        if (RegrowthLocalization.Language == language) GUI.backgroundColor = new Color(.25f, .88f, .83f);
        if (RegrowthPixelText.Button(rect, label, style)) RegrowthLocalization.SetLanguage(language);
        GUI.backgroundColor = old;
    }
}
