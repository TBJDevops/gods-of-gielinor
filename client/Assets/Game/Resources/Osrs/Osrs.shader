// The OSRS look: flat vertex colours (or a texture layer), one soft sun with shadows. Used by every exported model.
Shader "Pantheon/Osrs"
{
    Properties
    {
        _Tint ("Tint (rgb, a = strength)", Color) = (0,0,0,0)
        _Alpha ("Alpha", Range(0,1)) = 1
        _Unlit ("Unlit", Range(0,1)) = 0
        _Detail ("Ground grain", Range(0,1)) = 0
        _Src ("Src blend", Float) = 1
        _Dst ("Dst blend", Float) = 0
        _ZWrite ("ZWrite", Float) = 1
        _Cutoff ("Cutoff", Float) = 0.5
        _Room ("Lit room (west, south, east, north)", Vector) = (0,0,0,0)
        _RoomFade ("Distance to black outside it", Float) = 0
        _RoomTop ("Height that is black; 0 = none", Float) = 0
        _Sway ("Grass and leaves: moved by the wind", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D_ARRAY(_OsrsTextures); SAMPLER(sampler_OsrsTextures);
        float4 _OsrsScroll[64]; // uv per second
        float _OsrsSolid; // the least alpha see-through faces get, except thin veils: portraits are small and need it
        float _OsrsHd; // 1 = each board's own light (BoardLights), 0 = one white sun, for portraits
        float4 _OsrsSky, _OsrsEarth; // light from above and below
        float4 _OsrsPaint; // rgb: on the map's colours; a: brightness far from the board
        #define LAMPS 32
        float _OsrsLampCount;
        float4 _OsrsLampAt[LAMPS]; // place, radius
        float4 _OsrsLampColour[LAMPS];
        TEXTURE2D(_OsrsShore); SAMPLER(sampler_OsrsShore); // how far water is from its bank, 1 = 4 tiles or more
        TEXTURE2D(_OsrsClouds); SAMPLER(sampler_OsrsClouds); // CloudMap.cs: r = height of the heaps, g = lumps
        float4 _OsrsShoreU, _OsrsShoreV; // place on the board -> place in that map; w: 1 when there is one, size of a tile
        float _OsrsLift; // small portraits: dark colours come up a lot, light ones a little
        CBUFFER_START(UnityPerMaterial)
        float4 _Tint; float _Alpha; float _Unlit; float _Detail; float _Src; float _Dst; float _ZWrite; float _Cutoff; float4 _Room; float _RoomFade; float _RoomTop; float _Sway;
        CBUFFER_END
        struct Attr { float4 pos : POSITION; float3 n : NORMAL; float4 col : COLOR; float3 uv : TEXCOORD0; float4 at : TEXCOORD1; };
        struct Vary { float4 pos : SV_POSITION; float4 col : COLOR; float3 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 ws : TEXCOORD2; float4 at : TEXCOORD3; };
        // What boards are made of (ArenaView.Stuff.cs): photographed surfaces, as a ratio to their own average colour, and their relief.
        TEXTURE2D_ARRAY(_OsrsStuff); SAMPLER(sampler_OsrsStuff);
        TEXTURE2D_ARRAY(_OsrsRelief); SAMPLER(sampler_OsrsRelief);
        static const float4 Stuffs[16] = { // repeats per unit, depth of the relief, shine, how much a second, larger pattern hides the repeats
            float4(0, 0, 0, 0), float4(0.45, 0.9, 0, 0.7), float4(0.4, 0.9, 0, 0.6), float4(0.42, 1.0, 0.12, 0.5),
            float4(0.45, 1.2, 0.1, 0), float4(0.38, 1.1, 0.05, 0), float4(0.38, 1.2, 0.3, 0), float4(0.35, 1.0, 0, 0.4),
            float4(0.28, 1.4, 0.08, 0.5), float4(0.42, 1.1, 0.1, 0), float4(0.4, 1.0, 0.2, 0), float4(0.6, 1.0, 0.08, 0),
            float4(0.8, 1.3, 0, 0), float4(0.4, 0.8, 0, 0.5), float4(0.3, 1.0, 0.35, 0.5), float4(0.35, 0.35, 0.6, 0.5) };
        half4 Albedo(Vary i)
        {
            half4 c = i.col;
            if (i.uv.z > 0.5)
            {
                int layer = (int)(i.uv.z - 0.5);
                float2 uv = i.uv.xy + _OsrsScroll[layer].xy * _Time.y;
                c *= SAMPLE_TEXTURE2D_ARRAY(_OsrsTextures, sampler_OsrsTextures, uv, layer);
            }
            return c;
        }
        float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
        }
        // The wind: gusts that travel over the field, and a quick shiver.
        float3 Sway(float3 ws, float much)
        {
            if (_Sway < 0.5 || much <= 0) return ws;
            float t = _Time.y, gust = Noise(ws.xz * 0.3 - t * float2(0.55, 0.25));
            ws.xz += much * float2(0.8, 0.45) * (gust * 1.3 - 0.45 + 0.22 * sin(t * 2.7 + ws.x * 2.1 + ws.z * 1.6 + ws.y * 3));
            return ws;
        }
        void Lay(int s, float share, float2 p, float2 px, float2 py, inout float3 col, inout float3 bump, inout float all)
        {
            if (share < 0.02) return;
            float3 c = 1, b = 0;
            if (s > 0)
            {
                float4 k = Stuffs[s];
                int layer = (s == 15 ? 13 : s) - 1;
                c = SAMPLE_TEXTURE2D_ARRAY_GRAD(_OsrsStuff, sampler_OsrsStuff, p * k.x, layer, px * k.x, py * k.x).rgb * 2.5;
                if (k.w > 0) c *= lerp(1, SAMPLE_TEXTURE2D_ARRAY_GRAD(_OsrsStuff, sampler_OsrsStuff, p.yx * k.x * 0.29 + 0.37, layer, px.yx * k.x * 0.29, py.yx * k.x * 0.29).rgb * 2.5, k.w);
                b = float3((SAMPLE_TEXTURE2D_ARRAY_GRAD(_OsrsRelief, sampler_OsrsRelief, p * k.x, layer, px * k.x, py * k.x).rg * 2 - 1) * k.y, k.z);
            }
            float h = share * (0.25 + dot(c, 0.25)); // where two meet, the higher parts of each stay on top
            h *= h * h;
            col += c * h; bump += b * h; all += h;
        }
        // Colour and shine of the board at a place; bends the normal.
        float3 Surface(Vary i, inout float3 n, out float shine)
        {
            int code = (int)(i.uv.y + 0.5);
            shine = 0;
            if (code == 0) return 1;
            bool ground = code >= 4096;
            code &= 4095;
            float2 p = i.at.xy, px = ddx(p), py = ddy(p);
            float3 wx = ddx(i.ws), wy = ddy(i.ws), t, b;
            if (ground)
            {
                t = float3(1, 0, 0); b = float3(0, 0, 1);
                if (n.y < 0.72) // a slope: seen from its side
                {
                    b = float3(0, 1, 0);
                    if (abs(n.x) > abs(n.z)) { t = float3(0, 0, 1); p = i.ws.zy; px = wx.zy; py = wy.zy; }
                    else { p = i.ws.xy; px = wx.xy; py = wy.xy; }
                }
            }
            else
            {
                float3 cx = cross(wy, n), cy = cross(n, wx);
                float turn = dot(wx, cx) < 0 ? -1 : 1;
                t = (cx * px.x + cy * py.x) * turn; b = (cx * px.y + cy * py.y) * turn;
                float size = rsqrt(max(max(dot(t, t), dot(b, b)), 1e-12));
                t *= size; b *= size;
            }
            float third = i.uv.z > -0.02 ? saturate(i.uv.x) : 0;
            float3 col = 0, bump = 0;
            float all = 0;
            Lay(code & 15, i.at.z, p, px, py, col, bump, all);
            Lay((code >> 4) & 15, i.at.w, p, px, py, col, bump, all);
            Lay((code >> 8) & 15, third, p, px, py, col, bump, all);
            Lay(0, 1 - i.at.z - i.at.w - third, p, px, py, col, bump, all);
            all = max(all, 1e-5);
            bump /= all;
            n = normalize(n + t * bump.x + b * bump.y);
            shine = bump.z;
            return col / all;
        }
        float Waves(float2 p)
        {
            float t = _Time.y;
            p += (Noise(p * 0.6 + t * 0.10) - 0.5) * 0.9;
            return Noise(p * float2(1.5, 2.3) + float2(t * 0.35, t * 0.22)) * 0.5
                 + Noise(p * float2(3.3, 2.7) - float2(t * 0.42, -t * 0.30)) * 0.32
                 + Noise(p * 6.1 + float2(-t * 0.5, t * 0.65)) * 0.18;
        }
        // Water: clear shallows, a deep middle, ripples that catch the sky and the sun, foam along the banks.
        float3 Water(float3 own, float3 ws, float3 light, float3 sun, float3 sunDir)
        {
            float2 p = ws.xz;
            float far = 1;
            if (_OsrsShoreU.w > 0.5) far = SAMPLE_TEXTURE2D_LOD(_OsrsShore, sampler_OsrsShore, float2(dot(_OsrsShoreU.xyz, float3(p, 1)), dot(_OsrsShoreV.xyz, float3(p, 1))), 0).r;
            float tiles = far * 4;
            float e = 0.07, h = Waves(p), hx = Waves(p + float2(e, 0)), hz = Waves(p + float2(0, e));
            float3 n = normalize(float3((h - hx) / e * 0.11, 1, (h - hz) / e * 0.11));
            float3 see = normalize(GetWorldSpaceViewDir(ws));
            float deep = smoothstep(0.1, 1.9, tiles), bank = tiles * _OsrsShoreV.w; // bank: on the board's own scale
            float3 c = lerp(own * float3(0.55, 0.95, 0.85) + float3(0.0, 0.035, 0.03), own * float3(0.16, 0.30, 0.42), deep);
            // light that the ripples gather on the bed
            float web = 1 - abs(Noise(p * 2.6 + n.xz * 3 + _Time.y * 0.25) - Noise(p * 2.9 - n.zx * 3 - _Time.y * 0.21)) * 3.2;
            c *= 0.9 + 0.45 * pow(saturate(web), 5) * (1 - deep);
            c *= light * (0.72 + 0.5 * h);
            float turn = 1 - saturate(dot(n, see));
            float mirror = 0.04 + 0.42 * turn * turn;
            float3 hue = own / max(max(own.r, own.g), max(own.b, 0.001));
            c = lerp(c, _OsrsSky.rgb * 0.8 * lerp(hue, 1, 0.25) + sun * 0.04, mirror);
            float3 half_ = normalize(sunDir + see);
            float glint = saturate(dot(n, half_));
            c += sun * (pow(glint, 320) * 0.9 + pow(glint, 60) * 0.04);
            float rough = Noise(p * 4.2 + _Time.y * 0.12) * 0.6 + Noise(p * 9.5 - _Time.y * 0.18) * 0.4;
            float ebb = 0.04 * sin(_Time.y * 0.8 + p.x * 0.7 + p.y * 0.5);
            float foam = smoothstep(0.17, 0.03, bank + ebb + (rough - 0.5) * 0.26) * 0.6;
            foam += smoothstep(0.035, 0.0, abs(bank - 0.34 - ebb * 2 + (rough - 0.5) * 0.18)) * 0.22 * smoothstep(0.35, 0.6, rough); // a ripple further out
            return lerp(c, light * 0.6, saturate(foam) * step(0.5, _OsrsShoreU.w));
        }
        // A sea of clouds below the board: the look goes down through a layer of air, thick where _OsrsClouds (CloudMap.cs) has heaps.
        float CloudTop(float2 p) { return SAMPLE_TEXTURE2D_LOD(_OsrsClouds, sampler_OsrsClouds, p / 40 + _Time.y * float2(0.0011, 0.0005), 0).r * 5.15 - 0.3; }
        float3 Clouds(float3 ws, float4 pos, float3 sun, float3 sunDir)
        {
            const int steps = 18;
            float low = ws.y - 5.4;
            float3 to = -normalize(GetWorldSpaceViewDir(ws));
            float stride = 5.4 / max(-to.y, 0.15) / steps;
            float near = 0; // they gather round the rocks
            if (_OsrsShoreU.w > 0.5) near = 1 - smoothstep(0, 0.55, SAMPLE_TEXTURE2D_LOD(_OsrsShore, sampler_OsrsShore, float2(dot(_OsrsShoreU.xyz, float3(ws.xz, 1)), dot(_OsrsShoreV.xyz, float3(ws.xz, 1))), 0).r);
            float3 shade = float3(0.17, 0.24, 0.50), mid = float3(0.50, 0.58, 0.80), white = float3(1.0, 0.96, 0.90);
            float3 side = normalize(sunDir * float3(1.6, 1, 1.6)), sum = 0;
            float open = 1, s = frac(52.9829189 * frac(dot(pos.xy, float2(0.06711056, 0.00583715)))) * stride;
            for (int k = 0; k < steps && open > 0.02; k++, s += stride)
            {
                float3 p = ws + to * s;
                float y = p.y - low;
                float grain = SAMPLE_TEXTURE2D_LOD(_OsrsClouds, sampler_OsrsClouds, (p.xz + y * float2(0.55, 0.35)) / 40 + _Time.y * float2(0.0016, 0.0002), 0).g;
                float thick = saturate((CloudTop(p.xz) + near * 2.2 - y) * 1.1 - grain * 1.5);
                if (thick <= 0.001) continue;
                float a = CloudTop(p.xz + side.xz * 0.7) - y - side.y * 0.7, b = CloudTop(p.xz + side.xz * 1.9) - y - side.y * 1.9;
                float lit = exp(-1.15 * (clamp(a * 1.1 - grain * 1.5, 0, 2) + clamp(b * 1.1 - 0.75, 0, 2))) * (0.35 + 0.65 * smoothstep(0.5, 4.6, y));
                float3 c = lerp(lerp(shade, mid, smoothstep(0.02, 0.4, lit)), white, smoothstep(0.3, 0.9, lit));
                float hides = 1 - exp(-thick * stride * 2.2);
                sum += c * (hides * open);
                open *= 1 - hides;
            }
            sum += float3(0.05, 0.17, 0.46) * open;
            return lerp(sum * 0.92, float3(0.56, 0.68, 0.86), smoothstep(14, 60, length(ws.xz)) * 0.75);
        }
        // Nothing but drifting mist and far stars.
        float3 Empty(float3 own, float3 ws)
        {
            float t = _Time.y;
            float2 p = ws.xz - float2(0, 3);
            float r = length(p), turn = t * 0.02 + 5 / (r + 6);
            p = float2(p.x * cos(turn) - p.y * sin(turn), p.x * sin(turn) + p.y * cos(turn));
            float2 q = p * 0.16;
            float2 bend = float2(Noise(q * 1.7 + t * 0.02), Noise(q * 1.7 + 23 - t * 0.02)) * 1.6;
            float mist = Noise(q + bend) * 0.55 + Noise(q * 2.7 + bend * 1.5) * 0.3 + Noise(q * 6 + bend) * 0.15;
            float3 c = own * (0.05 + 2.1 * pow(saturate(mist * 1.25 - 0.12), 3.2)) + own.gbr * 0.35 * pow(saturate(Noise(q * 1.1 + 40) * 1.2 - 0.3), 3);
            for (int k = 0; k < 2; k++)
            {
                float2 s = p * (k ? 2.6 : 1.3), cell = floor(s);
                float h = Hash(cell + k * 13.7);
                float2 at = cell + 0.2 + 0.6 * float2(Hash(cell + 3.1), Hash(cell + 8.3));
                float spark = saturate(1 - length(s - at) * (k ? 7 : 9));
                c += step(0.72, h) * spark * spark * (0.55 + 0.45 * sin(t * (1 + h * 2) + h * 40)) * lerp(own * 2, 1, 0.6) * (k ? 0.8 : 1.5);
            }
            return c;
        }
        // How near a crack between plates of crust is (0 = in it), and which plate it is.
        float2 Plates(float2 p)
        {
            float2 cell = floor(p);
            float a = 9, b = 9, id = 0;
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float2 q = cell + float2(x, y);
                    float2 to = q + 0.15 + 0.7 * float2(Hash(q), Hash(q + 57.3)) - p;
                    float d = dot(to, to);
                    if (d < a) { b = a; a = d; id = Hash(q + 11.7); } else if (d < b) b = d;
                }
            return float2(sqrt(b) - sqrt(a), id);
        }
        // Lava: dark plates of cooled crust that drift apart on what glows below.
        float3 Molten(float3 ws, float3 light, float glow)
        {
            float t = _Time.y;
            float2 p = ws.xz + float2(t * 0.05, t * 0.03);
            float2 bend = float2(Noise(p * 0.8 + t * 0.03), Noise(p * 0.8 + 31 - t * 0.03)) - 0.5;
            float2 small = float2(Noise(p * 3.1), Noise(p * 3.1 + 17)) - 0.5;
            float2 at = p + bend * 1.5 + small * 0.28;
            float2 big = Plates(at * 0.42), bits = Plates(at * 1.25 + 5);
            float soft = fwidth(at.x) + fwidth(at.y);
            float pool = smoothstep(0.56, 0.80, Noise(p * 0.24 + 7 + t * 0.015)); // where it lies open
            float grain = Noise(p * 5.3) * 0.6 + Noise(p * 13) * 0.4;
            float open = 0.05 + pool * 0.42;
            float crack = 1 - smoothstep(open * 0.35, open + 0.05 + soft * 0.4, big.x);
            float fine = (1 - smoothstep(0.0, 0.07 + soft, bits.x)) * smoothstep(0.35, 0.75, Noise(p * 0.55 + 3));
            float near = exp(-big.x * 6.5); // crust beside a crack is still red
            float pulse = 0.82 + 0.36 * Noise(p * 0.5 + t * 0.22);
            float heat = saturate(max(crack * (0.72 + 0.28 * Noise(at * 2.2 - t * 0.25)), fine * 0.50)) * pulse;
            heat = max(heat, near * 0.30 * pulse * (0.6 + 0.8 * grain));
            float3 fire = float3(1.05 * pow(heat, 1.15), 0.34 * pow(heat, 2.6), 0.05 * pow(heat, 5));
            float lift = Noise(p * 5.3 + 0.12) * 0.6 + Noise(p * 13 + 0.12) * 0.4 - grain; // bumps, lit from one side
            float3 crust = float3(0.040, 0.030, 0.031) * (0.65 + 0.7 * big.y) * (0.6 + 0.9 * grain + lift * 2.5);
            return crust * (1 - crack) * light * 0.75 + fire * glow;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend [_Src] [_Dst], One OneMinusSrcAlpha // the alpha only matters in portraits
            ZWrite [_ZWrite]
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            Vary vert(Attr v)
            {
                Vary o;
                o.ws = Sway(TransformObjectToWorld(v.pos.xyz), v.uv.x);
                o.pos = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(v.n);
                o.col = float4(SRGBToLinear(v.col.rgb), v.col.a);
                o.uv = v.uv;
                o.at = v.at;
                return o;
            }
            half4 frag(Vary i) : SV_Target
            {
                half4 c = Albedo(i);
                clip(c.a - _Cutoff);
                float3 n = normalize(i.n);
                float shine = 0;
                bool top = n.y > 0.6;
                if (_Detail > 0 && abs(i.uv.z) < 0.5) c.rgb *= Surface(i, n, shine);
                if (_Detail > 0 && i.uv.z < 0.5)
                {
                    // Flat-coloured ground gets soft patches and a pixelly grain, so big areas don't look like plastic.
                    float up = saturate(normalize(i.n).y * 3 - 2);
                    float patches = Noise(i.ws.xz * 0.55) * 0.6 + Noise(i.ws.xz * 1.9) * 0.4;
                    float grain = Hash(floor(i.ws.xz * 14)) * 0.5 + Hash(floor(i.ws.xz * 6)) * 0.5;
                    c.rgb *= 1 + _Detail * up * ((patches - 0.5) * 0.45 + (grain - 0.5) * (i.uv.y > 0.5 ? 0 : 0.2));
                }
                Light l = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float sun = saturate(dot(n, l.direction)) * l.shadowAttenuation;
                float dark = 1; // corners and the ground under feet
                #if defined(_SCREEN_SPACE_OCCLUSION)
                if (_ZWrite > 0.5) dark = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.pos)).indirectAmbientOcclusion;
                #endif
                float3 light, see = normalize(GetWorldSpaceViewDir(i.ws)), gleam = 0;
                if (shine > 0) gleam = l.color * (l.shadowAttenuation * 0.8 * pow(saturate(dot(n, normalize(l.direction + see))), 40));
                if (_OsrsHd > 0.5)
                {
                    light = lerp(_OsrsEarth.rgb, _OsrsSky.rgb, n.y * 0.5 + 0.5);
                    bool map = _Detail > 0;
                    if (map) c.rgb *= _OsrsPaint.rgb;
                    else light += 0.16; // units stand out from the ground
                    light = light * dark + sun * l.color;
                    if (map) light *= lerp(1, _OsrsPaint.a, smoothstep(6.5, 19, length((i.ws.xz - float2(0, 0.5)) * float2(0.85, 1))));
                    int lamps = (int)_OsrsLampCount;
                    for (int k = 0; k < lamps; k++)
                    {
                        float3 to = _OsrsLampAt[k].xyz - i.ws;
                        float far = dot(to, to), r = _OsrsLampAt[k].w;
                        float near = saturate(1 - far / (r * r));
                        if (shine > 0.1) gleam += _OsrsLampColour[k].rgb * (near * near * pow(saturate(dot(n, normalize(to * rsqrt(far + 0.01) + see))), 28));
                        light += _OsrsLampColour[k].rgb * (near * near * saturate(dot(n, to) * rsqrt(far + 0.01) * 0.7 + 0.3)) * lerp(dark, 1, 0.5);
                    }
                    if (!map) // an edge of light round units
                    {
                        float edge = 1 - saturate(dot(n, normalize(GetWorldSpaceViewDir(i.ws))));
                        light += edge * edge * edge * (0.25 + _OsrsSky.rgb * 1.6) * saturate(n.y + 0.6);
                    }
                    bool glows = i.uv.z < -0.5 && i.uv.x < 1.5 || (i.uv.z > 0.5 && _OsrsScroll[(int)(i.uv.z - 0.5)].z > 0.5);
                    if (glows) light = map ? lerp(0.75, 2.1, smoothstep(5, 11, length(i.ws.xz * float2(0.8, 1)))) : 1.9; // lava and magic light themselves, less so under the units
                }
                else light = (lerp(float3(0.50, 0.52, 0.60), float3(0.66, 0.67, 0.70), n.y * 0.5 + 0.5) + sun * l.color * 0.6) * dark;
                int surface = 0; // 1 = water, 2 = lava, 3 = clouds, 4 = the void
                float3 own = 0;
                if (_OsrsHd > 0.5 && _Detail > 0 && (top || i.uv.z < -0.5 && i.uv.x > 2.5))
                {
                    if (i.uv.z < -0.5 && i.uv.x > 0.5)
                    {
                        surface = i.uv.x < 1.5 ? 2 : i.uv.x < 2.5 ? 1 : i.uv.x < 3.5 ? 3 : 4;
                        own = i.col.rgb;
                    }
                    else if (i.uv.z > 0.5)
                    {
                        float4 kind = _OsrsScroll[(int)(i.uv.z - 0.5)];
                        own = SAMPLE_TEXTURE2D_ARRAY_LOD(_OsrsTextures, sampler_OsrsTextures, float2(0.5, 0.5), (int)(i.uv.z - 0.5), 7).rgb * i.col.rgb;
                        if (kind.w > 0.5 && own.b > own.r * 1.2) surface = 1; // the map file calls every textured floor water
                        else if (kind.z > 0.5 && own.r > own.b * 3) surface = 2;
                    }
                }
                if (surface == 1) c.rgb = Water(own * _OsrsPaint.rgb, i.ws, light, l.color * l.shadowAttenuation, l.direction);
                else if (surface == 3) c.rgb = Clouds(i.ws, i.pos, l.color, l.direction);
                else if (surface == 4) c.rgb = Empty(own, i.ws);
                else if (surface == 2)
                {
                    float3 lit = _OsrsSky.rgb * dark + sun * l.color;
                    c.rgb = Molten(i.ws, lit, light.r);
                }
                else c.rgb = c.rgb * lerp(light, float3(1.45, 1.45, 1.45), _Unlit) + gleam * shine;
                float tint = _OsrsHd > 0.5 ? 0 : _Tint.a;
                if (_RoomFade > 0) tint *= saturate(dot(c.rgb, 1) * 12); // black stays black
                c.rgb = lerp(c.rgb, _Tint.rgb, tint);
                if (_RoomFade > 0) // boards under the ground end in darkness, not at the map's ragged edge
                {
                    float2 past = max(max(_Room.xy - i.ws.xz, i.ws.xz - _Room.zw), 0);
                    c.rgb *= 1 - smoothstep(0, _RoomFade, length(past));
                    if (_RoomTop > 0) c.rgb *= 1 - smoothstep(_RoomTop * 0.4, _RoomTop, i.ws.y);
                }
                c.rgb = lerp(c.rgb, pow(max(c.rgb, 0.0001), 0.62) * 0.95, _OsrsLift);
                c.rgb *= 1 + _OsrsSolid * 0.3; // portraits: dark robes must stay readable at 36 px
                c.a = (c.a > 0.4 ? max(c.a, _OsrsSolid) : c.a) * _Alpha;
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Vary vert(Attr v)
            {
                Vary o = (Vary)0;
                float3 ws = Sway(TransformObjectToWorld(v.pos.xyz), v.uv.x);
                o.pos = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(v.n), _LightDirection)));
                o.col = v.col;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Vary i) : SV_Target { clip(Albedo(i).a * _Alpha - 0.5); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            Vary vert(Attr v) { Vary o = (Vary)0; o.pos = TransformWorldToHClip(Sway(TransformObjectToWorld(v.pos.xyz), v.uv.x)); o.col = v.col; o.uv = v.uv; return o; }
            half4 frag(Vary i) : SV_Target { clip(Albedo(i).a - 0.5); return i.pos.z; }
            ENDHLSL
        }
    }
}
