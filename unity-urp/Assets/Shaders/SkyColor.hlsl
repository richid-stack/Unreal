// The colour of the night sky in a direction, shared by the sky and the sea that mirrors it.
float3 NightSkyColour(float3 d, float3 moon)
{
    float up = saturate(d.y);
    float3 col = lerp(float3(0.045, 0.075, 0.13), float3(0.004, 0.008, 0.026), pow(up, 0.45));
    float m = saturate(dot(d, moon));
    col += pow(m, 180) * float3(0.09, 0.11, 0.16) + pow(m, 12) * float3(0.02, 0.028, 0.05);
    return col;
}
