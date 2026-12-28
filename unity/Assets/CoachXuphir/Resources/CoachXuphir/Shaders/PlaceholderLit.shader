// Shader placeholder: lambert sederhana dengan cahaya dari variabel global (diatur LightingRig),
// jadi tampil sama di URP maupun pipeline lain dan tidak bergantung pada varian shader URP.
// Model 3D asli nanti memakai material URP/Lit miliknya sendiri.
Shader "CoachXuphir/PlaceholderLit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Emission ("Emission", Color) = (0,0,0,0)
        _MainTex ("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            fixed4 _Emission;
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _XuphirLightDir;
            float4 _XuphirLightColor;
            float4 _XuphirAmbient;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 lc = _XuphirLightColor.rgb;
                float3 amb = _XuphirAmbient.rgb;
                float3 l = -_XuphirLightDir.xyz;
                if (dot(lc, lc) + dot(amb, amb) < 1e-5)
                {
                    // Global belum diatur (misal di Scene view sebelum Play).
                    lc = float3(1, 1, 1);
                    amb = float3(0.35, 0.35, 0.35);
                    l = float3(0.3, 0.8, -0.5);
                }
                float d = saturate(dot(n, normalize(l)));
                // Wrap lighting supaya sisi gelap tidak hitam pekat.
                d = d * 0.75 + 0.25;
                fixed4 tex = tex2D(_MainTex, i.uv) * _Color;
                float3 c = tex.rgb * (amb + lc * d) + _Emission.rgb;
                return fixed4(c, tex.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
