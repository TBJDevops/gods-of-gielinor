// Particles, rings and trails: a small texture times the vertex colour. Boost above 1 feeds the bloom.
Shader "Pantheon/Glow"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Colour", Color) = (1,1,1,1)
        _Boost ("Boost", Float) = 1
        _Dst ("Dst blend", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha [_Dst]
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST; float4 _Color; float _Boost; float _Dst;
            CBUFFER_END
            struct Attr { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct Vary { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            Vary vert(Attr v)
            {
                Vary o;
                o.pos = TransformObjectToHClip(v.pos.xyz);
                o.col = v.col * _Color;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Vary i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.col;
                c.rgb *= _Boost;
                return c;
            }
            ENDHLSL
        }
    }
}
