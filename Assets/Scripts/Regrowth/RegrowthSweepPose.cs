using UnityEngine;

// One shared trajectory for the painted striking arm and its flattened C wake.
public static class RegrowthSweepPose
{
    public const float Duration = 1f;
    public const float Windup = Duration * .065f / .48f;
    public static float Strength(float age)
    {
        age *= .48f / Duration;
        if (age < .065f) return 0;
        if (age < .145f) return Mathf.SmoothStep(0, 1, (age - .065f) / .08f);
        if (age < .25f) return 1;
        return 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - .25f) / (.48f - .25f)));
    }
    public static float Angle(float age)
    {
        return Mathf.Lerp(-135, 135, Mathf.SmoothStep(0, 1, Mathf.Clamp01((age * .48f / Duration - .065f) / .185f)));
    }
    public static Vector2 Point(float radius, Vector2 direction, float angle)
    {
        Vector2 across = new Vector2(-direction.y, direction.x);
        float a = angle * Mathf.Deg2Rad;
        return direction * radius * (.52f + .43f * Mathf.Cos(a)) + across * radius * (.16f * Mathf.Sin(a));
    }
}
