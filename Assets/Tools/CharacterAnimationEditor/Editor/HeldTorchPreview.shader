Shader "Hidden/Game/HeldTorchPreview"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _ClockSeed, _GrassWind, _GrassWindView;
            #include "Assets/Shaders/TorchFlame.hlsl"
            float4 frag(v2f_img input) : SV_Target
            {
                return TorchFlame(input.uv, _ClockSeed.xy, true, _ClockSeed.z);
            }
            ENDCG
        }
    }
}
