float4 _EnvironmentTint;
float _Exposure;
float _Saturation;
float _Vignette;

fixed3 GradeReef(fixed3 color, float2 screenUV)
{
    float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
    color = lerp(luminance.xxx, color, _Saturation);
    color = pow(saturate(color), 1.05) * _EnvironmentTint.rgb * _Exposure;
    float2 offset = screenUV - 0.5;
    color *= 1.0 - _Vignette * smoothstep(0.05, 0.5, dot(offset, offset));
    return max(color, fixed3(0.007, 0.016, 0.035));
}
