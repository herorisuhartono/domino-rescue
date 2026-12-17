Shader "Domino Rescue/Workshop" {
    Properties {
        _Color ("Paint", Color) = (1,1,1,1)
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        LOD 150
        CGPROGRAM
        #pragma surface surfacePaint Lambert addshadow
        #pragma target 2.0
        fixed4 _Color;
        struct Input { float3 worldPos; };
        void surfacePaint(Input IN, inout SurfaceOutput o) {
            o.Albedo=_Color.rgb;
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
