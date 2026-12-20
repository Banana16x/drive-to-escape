// Stylized URP water: summed sine waves move the vertices; the fragment adds a
// deep/shallow colour gradient, drifting foam on crests, a sharp sun glint and a
// fresnel sky tint. Opaque on purpose (cheap over the large sea area) and it
// receives the main light's shadows, so buildings shade the lakes.
Shader "Escape/Water"
{
    Properties
    {
        _ShallowColor ("Shallow / crest colour", Color) = (0.27, 0.68, 0.92, 1)
        _DeepColor ("Deep / trough colour", Color) = (0.07, 0.34, 0.68, 1)
        _FoamColor ("Foam colour", Color) = (0.93, 0.97, 1, 1)
        _SkyColor ("Reflected sky colour", Color) = (0.56, 0.79, 0.94, 1)
        _WaveHeight ("Wave height", Float) = 0.14
        _WaveScale ("Wave frequency", Float) = 0.35
        _WaveSpeed ("Wave speed", Float) = 1.1
        _FoamAmount ("Foam amount", Range(0, 1)) = 0.22
        _GlintPower ("Sun glint sharpness", Float) = 160
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ShallowColor;
            half4 _DeepColor;
            half4 _FoamColor;
            half4 _SkyColor;
            float _WaveHeight;
            float _WaveScale;
            float _WaveSpeed;
            float _FoamAmount;
            float _GlintPower;
        CBUFFER_END

        // Three directional sines; returns height (about -1.75..1.75) and its gradient.
        float Wave(float2 p, float t, out float2 grad)
        {
            const float2 d1 = float2(0.857, 0.514);
            const float2 d2 = float2(-0.573, 0.819);
            const float2 d3 = float2(0.196, -0.981);
            float k1 = _WaveScale, k2 = _WaveScale * 1.7, k3 = _WaveScale * 2.9;
            float f1 = dot(d1, p) * k1 + t;
            float f2 = dot(d2, p) * k2 + t * 1.3;
            float f3 = dot(d3, p) * k3 + t * 0.7;
            grad = d1 * cos(f1) * k1 + d2 * 0.5 * cos(f2) * k2 + d3 * 0.25 * cos(f3) * k3;
            return sin(f1) + 0.5 * sin(f2) + 0.25 * sin(f3);
        }

        struct Attributes { float4 positionOS : POSITION; };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float wave : TEXCOORD2;
            float fogFactor : TEXCOORD3;
        };

        Varyings WaterVert(Attributes input)
        {
            Varyings o;
            float3 ws = TransformObjectToWorld(input.positionOS.xyz);
            float2 grad;
            float h = Wave(ws.xz, _Time.y * _WaveSpeed, grad);
            ws.y += h * _WaveHeight;
            o.positionWS = ws;
            o.normalWS = normalize(float3(-grad.x * _WaveHeight, 1.0, -grad.y * _WaveHeight));
            o.wave = h;
            o.positionCS = TransformWorldToHClip(ws);
            o.fogFactor = ComputeFogFactor(o.positionCS.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex WaterVert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));

                float crest = saturate(input.wave * 0.35 + 0.5);
                half3 col = lerp(_DeepColor.rgb, _ShallowColor.rgb, crest);

                // Blocky foam flecks (snapped to a grid to match the voxel look), drifting on crests.
                float2 cell = floor(input.positionWS.xz * 1.5 + _Time.y * float2(0.25, 0.15));
                float foam = Hash(cell) * crest;
                col = lerp(col, _FoamColor.rgb, step(1.0 - _FoamAmount, foam) * 0.85);

                float ndl = saturate(dot(n, sun.direction));
                half3 lit = col * (SampleSH(n) + sun.color * (0.35 + 0.65 * ndl) * sun.shadowAttenuation);

                float3 halfDir = normalize(sun.direction + v);
                float glint = pow(saturate(dot(n, halfDir)), _GlintPower) * 2.5 * sun.shadowAttenuation;
                float fresnel = pow(1.0 - saturate(dot(n, v)), 4.0);
                lit += sun.color * glint + _SkyColor.rgb * fresnel * 0.5;

                lit = MixFog(lit, input.fogFactor);
                return half4(lit, 1.0);
            }
            ENDHLSL
        }

        // Depth passes so SSAO and depth effects see the same moving surface.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex WaterVert
            #pragma fragment DepthFrag
            half4 DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex WaterVert
            #pragma fragment NormalsFrag
            half4 NormalsFrag(Varyings input) : SV_Target
            {
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
