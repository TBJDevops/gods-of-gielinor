// A clear sky over boards under the open air: haze at the horizon, deep blue overhead. Only the menu's camera looks up to it.
Shader "Pantheon/Sky"
{
    Properties
    {
        _Low ("Haze at the horizon", Color) = (0.95,0.87,0.72,1)
        _Mid ("Above the haze", Color) = (0.5,0.7,0.9,1)
        _High ("Overhead", Color) = (0.1,0.3,0.7,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Background" "Queue"="Background" "PreviewType"="Skybox" }
        Pass
        {
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Low, _Mid, _High;
            CBUFFER_END
            struct Attr { float4 pos : POSITION; };
            struct Vary { float4 pos : SV_POSITION; float3 to : TEXCOORD0; };
            Vary vert(Attr v)
            {
                Vary o;
                o.pos = TransformObjectToHClip(v.pos.xyz);
                o.to = v.pos.xyz;
                return o;
            }
            half4 frag(Vary i) : SV_Target
            {
                float up = normalize(i.to).y;
                float3 sky = lerp(_Low.rgb, _Mid.rgb, smoothstep(-0.02, 0.15, up));
                sky = lerp(sky, _High.rgb, smoothstep(0.09, 0.42, up));
                sky *= 1 + (frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) - 0.5) * 0.015; // no bands
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
