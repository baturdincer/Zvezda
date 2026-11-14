// Flat-colour shader with a fixed directional light and vertex colours.
//
// Why it exists: every model is created at runtime, so nothing in the scene references Unity's
// Standard shader and a player build strips it - everything then renders magenta. A shader inside
// a Resources folder is always included in the build. It has no pipeline-specific lighting pass,
// so it renders the same in the built-in pipeline and in URP.
//
// Vertex colour convention (see tools/modelgen): alpha = 1 marks a team-tinted vertex, whose rgb is
// multiplied by _Color (the owner's team colour); alpha = 0 vertices keep their own rgb.
// Unity primitives have no vertex colours and read as opaque white, so they simply take _Color.
Shader "Zvezda/Lit"
{
    Properties
    {
        _Color ("Team / tint colour", Color) = (1, 1, 1, 1)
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
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed3 col : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = UnityObjectToWorldNormal(v.normal);
                float3 l = normalize(float3(0.35, 0.8, -0.45));
                float light = 0.45 + 0.65 * saturate(dot(n, l));

                half3 base = v.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                base = GammaToLinearSpace(base);     // vertex colours are authored in sRGB
            #endif
                half3 tinted = base * _Color.rgb;
                o.col = lerp(base, tinted, step(0.5, v.color.a)) * light;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(i.col, 1);
            }
            ENDCG
        }
    }
}
