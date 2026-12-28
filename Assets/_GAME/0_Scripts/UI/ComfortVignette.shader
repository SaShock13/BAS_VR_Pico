Shader "BAS VR/Comfort Vignette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Radial gradient", 2D) = "white" {}
        _Coverage ("Peripheral coverage", Range(0.1, 0.5)) = 0.1
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 screen : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            float _Coverage;
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // This head-locked UI ring uses the same aperture in each eye.
                // Clip-space placement prevents IPD from shifting the transparent mesh hole.
                o.vertex = float4(v.uv * 2 - 1, 0, 1);
                o.screen = ComputeNonStereoScreenPos(o.vertex);
                o.color = v.color;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Per-eye screen coordinates keep the aperture centred despite IPD / asymmetric projections.
                float2 uv = i.screen.xy / i.screen.w;
                uv = (uv - .5) * (.9 / (1 - _Coverage)) + .5;
                return fixed4(0, 0, 0, tex2D(_MainTex, uv).a * i.color.a);
            }
            ENDCG
        }
    }
}
