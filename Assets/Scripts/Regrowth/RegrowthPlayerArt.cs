using UnityEngine;

[CreateAssetMenu(menuName = "Regrowth/Player Art", fileName = "RegrowthPlayerArt")]
public sealed class RegrowthPlayerArt : ScriptableObject
{
    [Tooltip("Seamless whole-character silhouettes, indexed by the number of living tentacles (0 to 8). All pivots share the same head center.")]
    public Sprite[] bodyForms = new Sprite[9];
    public Sprite faceIdle;
    public Sprite faceBlink;
    public Sprite faceBite;
    public Sprite faceHurt;
    public Sprite faceDash;
    public Sprite faceDead;
    public Sprite detachedTentacle;
    public Vector2 faceOffset;
    public Vector2 colliderSize = new Vector2(.8328125f, .9546875f);
    public Vector2 colliderOffset;
    [Tooltip("Tentacle-root height. The round head and face remain protected while surrounding tentacles respond to water drag.")]
    public float headLockY = -.28f;
    [Tooltip("Painted arm roots and tips in left-upper to right-upper fan order, one rig for each count 0 to 8.")]
    public RegrowthPlayerLimbRig[] formRigs = new RegrowthPlayerLimbRig[9];

    public bool IsComplete
    {
        get
        {
            if (bodyForms == null || bodyForms.Length != 9) return false;
            for (int i = 0; i < 9; i++) if (bodyForms[i] == null) return false;
            return faceIdle != null && faceBlink != null && faceBite != null && faceHurt != null &&
                faceDash != null && faceDead != null && detachedTentacle != null;
        }
    }
}

[System.Serializable]
public sealed class RegrowthPlayerLimbRig
{
    public Vector2[] roots = new Vector2[0];
    public Vector2[] tips = new Vector2[0];
}
