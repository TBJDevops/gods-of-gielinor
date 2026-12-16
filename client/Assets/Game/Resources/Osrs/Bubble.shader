// A shield: bright at the rim, nearly clear in the middle, with faint bands moving up it.
Shader "Pantheon/Bubble"
{
    Properties { _Color ("Colour", Color) = (0.5,0.7,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            CBUFFER_END
            struct Attr { float4 pos : POSITION; float3 n : NORMAL; };
            struct Vary { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 ws : TEXCOORD1; };
            Vary vert(Attr v)
            {
                Vary o;
                o.ws = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(v.n);
                return o;
            }
            half4 frag(Vary i) : SV_Target
            {
                float rim = 1 - saturate(dot(normalize(i.n), normalize(GetWorldSpaceViewDir(i.ws))));
                float band = 0.5 + 0.5 * sin(i.ws.y * 14 - _Time.y * 4);
                return half4(_Color.rgb * 1.3, _Color.a * (pow(rim, 2.2) * 0.75 + 0.05 + band * 0.05));
            }
            ENDHLSL
        }
    }
}
