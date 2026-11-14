// Simple flat-colour shader with a fixed directional light.
//
// Why it exists: all models are built from primitives at runtime, so nothing in the scene references
// Unity's Standard shader and a player build strips it - everything then renders magenta. A shader
// inside a Resources folder is always included in the build. It has no pipeline-specific lighting
// pass, so it renders the same in the built-in pipeline and in URP.
Shader "Zvezda/Lit"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed light : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = UnityObjectToWorldNormal(v.normal);
                float3 l = normalize(float3(0.35, 0.8, -0.45));
                o.light = 0.45 + 0.65 * saturate(dot(n, l));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(_Color.rgb * i.light, 1);
            }
            ENDCG
        }
    }
}
