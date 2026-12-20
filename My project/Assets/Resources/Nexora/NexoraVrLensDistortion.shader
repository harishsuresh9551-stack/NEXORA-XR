Shader "NEXORA/VrBarrelDistortion"
{
    Properties
    {
        _MainTex ("Eye Texture", 2D) = "black" {}
        _K1 ("Barrel Distortion K1", Range(0.0, 0.6)) = 0.22
        _K2 ("Barrel Distortion K2", Range(0.0, 0.4)) = 0.06
        _Zoom ("Projection Scale", Range(0.6, 1.3)) = 0.88
    }

    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float _K1;
            float _K2;
            float _Zoom;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * 2.0 / max(0.55, _Zoom);
                float r2 = dot(p, p);
                float factor = 1.0 + _K1 * r2 + _K2 * r2 * r2;
                float2 warped = p * factor * 0.5 + 0.5;

                if (warped.x < 0.0 || warped.x > 1.0 || warped.y < 0.0 || warped.y > 1.0)
                {
                    return fixed4(0.0, 0.0, 0.0, 1.0);
                }

                fixed4 col = tex2D(_MainTex, warped);
                float edge = length(p * float2(0.76, 0.78));
                float vig = saturate(1.0 - smoothstep(0.84, 1.08, edge));
                col.rgb *= lerp(0.08, 1.0, vig);
                return fixed4(col.rgb, 1.0);
            }
            ENDCG
        }
    }
}
