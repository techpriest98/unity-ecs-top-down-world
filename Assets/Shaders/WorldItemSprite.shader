Shader "Game/World/ItemSprite"
{
    Properties
    {
        _MainTex("Sprite", 2D) = "white" {}
        [HideInInspector] _FogStencilRef("Fog Occlusion", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            ZWrite On
            ZTest LEqual
            Cull Off
            // Write only actual visible sprite pixels (alpha/occlusion clips
            // in Frag still apply). Below-fog sprites clear this same bit.
            Stencil { Ref [_FogStencilRef] ReadMask 8 WriteMask 8 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            TEXTURE2D(_GrassColors);
            TEXTURE2D(_GrassNormals);
            TEXTURE2D(_WillowColors);
            TEXTURE2D(_WillowNormals);
            float4 _GrassSun;
            TEXTURE2D(_LocalTileCoverage);
            float4 _LocalTileCoverageBounds;
            float _ItemLocalOnly;
            float4 _GrassWind; // world drift XZ, animation clock, strength
            float4 _GrassWindView;
            SamplerState item_point_clamp_sampler;
            float _TerrainDepthOrigin;
            float ItemSurfaceDepth(float anchorDepth, float projectedY, float centreY, float grounded)
            {
                float physicalDepth = anchorDepth + 2.0 * (projectedY - centreY) * grounded - _TerrainDepthOrigin - .002;
                return physicalDepth;
            }
            struct WorldItemDrawData
            {
                float4 Rect, Uv, Reserved, LightRect;
                float4 BottomLeft, BottomRight, TopLeft, TopRight;
                float4 Ambient, Sunlight, Flags;
            };
            StructuredBuffer<WorldItemDrawData> _WorldItems;
            struct Varyings { float4 positionCS : SV_POSITION; nointerpolation float sway : TEXCOORD0; float2 maskUv : TEXCOORD1; float2 lightUv : TEXCOORD2; nointerpolation uint instanceId : TEXCOORD3; };
            Varyings Vert(uint id : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                WorldItemDrawData data = _WorldItems[instanceId];
                const float2 corners[6] = { float2(0,0), float2(0,1), float2(1,1), float2(0,0), float2(1,1), float2(1,0) };
                Varyings output;
                float2 corner = corners[id];
                float2 projected = data.Rect.xy + corner * data.Rect.zw;
                float sway = 0;
                if (data.Reserved.z > 0 && data.Flags.x > 0.5 && _GrassWind.w > 0)
                {
                    float2 root = data.Reserved.xy;
                    float2 field = root - _GrassWind.xy * 24;
                    float gust = sin(dot(field, float2(.35, .19))) * .65
                               + sin(dot(field, float2(-.16, .41))) * .35;
                    float ripple = sin(_GrassWind.z * 1.25 + dot(root, float2(.32, .22)));
                    sway = _GrassWind.w * (_GrassWindView.x * (2 + gust)
                         + ripple * (.45 + .45 * abs(_GrassWindView.y)));
                    sway = clamp(sway, -3, 3);
                    // Extend the quad, never the atlas sample, for leaning tips.
                    corner.x += (corner.x * 2 - 1) * 3 / data.Reserved.z;
                    projected.x = data.Rect.x + corner.x * data.Rect.z;
                }
                float depth = ItemSurfaceDepth(data.Flags.w, projected.y,
                    data.Rect.y + data.Rect.w * .5, data.Flags.z);
                output.positionCS = TransformWorldToHClip(float3(projected, depth));
                output.sway = sway;
                output.instanceId = instanceId;
                output.maskUv = corner;
                output.lightUv = (data.Rect.xy + corner * data.Rect.zw - data.LightRect.xy) / max(data.LightRect.zw, 0.0001);
                return output;
            }
            #include "TorchFlame.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                WorldItemDrawData data = _WorldItems[input.instanceId];
                float2 localUv = input.maskUv;
                if (data.Reserved.z > 0)
                {
                    // Keep four stable bands, with roots fixed and tips moving together.
                    float2 pixel = floor(localUv * data.Reserved.zw);
                    float row = pixel.y;
                    float band = min(3, floor(row * 4 / data.Reserved.w));
                    pixel.x -= round(input.sway * (band / 3.0));
                    if (pixel.x < 0 || pixel.x >= data.Reserved.z) discard;
                    localUv = (pixel + .5) / data.Reserved.zw;
                }
                float4 color;
                float bladeLight = 1;
                if (data.Reserved.z < 0)
                    color = TorchFlame(localUv, data.Reserved.xy, data.Reserved.z < -1.5, data.Reserved.w);
                else if (data.Ambient.w > 0)
                {
                    uint variant = (uint)data.Ambient.w - 1;
                    bool willow = variant >= 16;
                    variant %= 16;
                    float2 uv = (float2(variant % 4, variant / 4) + localUv) * .25;
                    color = willow ? SAMPLE_TEXTURE2D_LOD(_WillowColors, item_point_clamp_sampler, uv, 0)
                                   : SAMPLE_TEXTURE2D_LOD(_GrassColors, item_point_clamp_sampler, uv, 0);
                    float3 encoded = willow ? SAMPLE_TEXTURE2D_LOD(_WillowNormals, item_point_clamp_sampler, uv, 0).rgb
                                            : SAMPLE_TEXTURE2D_LOD(_GrassNormals, item_point_clamp_sampler, uv, 0).rgb;
                    float3 normal = normalize(encoded * 2 - 1);
                    bladeLight = clamp(1 + .65 * (saturate(dot(normal, _GrassSun.xyz)) - _GrassSun.y), .4, 1.3);
                }
                else color = SAMPLE_TEXTURE2D(_MainTex, item_point_clamp_sampler, data.Uv.xy + localUv * data.Uv.zw);
                clip(color.a - 0.1);
                if (_ItemLocalOnly > .5)
                {
                    float2 projected = data.Rect.xy + input.maskUv * data.Rect.zw;
                    float2 uv = (projected - _LocalTileCoverageBounds.xy) / max(_LocalTileCoverageBounds.zw, .0001);
                    clip(all(uv >= 0) && all(uv < 1) ? 1.0 : -1.0);
                    clip(SAMPLE_TEXTURE2D_LOD(_LocalTileCoverage, item_point_clamp_sampler, uv, 0).r - .5);
                }
                if (data.Flags.y > 0.5)
                {
                    float2 tileUv = saturate(input.lightUv);
                    float4 lighting = lerp(lerp(data.BottomLeft, data.BottomRight, tileUv.x),
                        lerp(data.TopLeft, data.TopRight, tileUv.x), tileUv.y);
                    // Same ambient floor and corner interpolation as ChunkProcedural.
                    color.rgb *= saturate(data.Ambient.rgb * lerp(0.08, 1.0, lighting.a) + lighting.rgb + data.Sunlight.rgb * bladeLight);
                }
                return color;
            }
            ENDHLSL
        }
    }
}
