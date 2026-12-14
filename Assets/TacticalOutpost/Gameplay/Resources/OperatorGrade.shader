Shader "Blackout/OperatorGrade"
{
    Properties { [PerRendererData] _MainTex ("Portrait", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings output;
                output.position = TransformObjectToHClip(vertex.xyz);
                output.uv = uv;
                output.color = color;
                return output;
            }

            half4 Portrait(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 d = _MainTex_TexelSize.xy;
                half4 center = Portrait(uv);
                half4 adjacent = (Portrait(uv + d) + Portrait(uv - d)
                    + Portrait(uv + float2(d.x,-d.y)) + Portrait(uv + float2(-d.x,d.y))) * .25h;
                // Sharpen fabric and surface details while keeping partial coverage on the silhouette.
                half3 rgb = max(0, center.rgb + .52h * (center.rgb - adjacent.rgb) * adjacent.a);
                half luminance = dot(rgb, half3(.2126h,.7152h,.0722h));
                rgb = lerp(luminance.xxx, rgb, .84h);
                rgb *= lerp(half3(.51h,.62h,.78h), half3(1.46h,1.36h,1.19h), smoothstep(.01h,.22h,luminance));
                rgb *= .42h + .74h * smoothstep(.02h,.78h,uv.y);
                rgb = rgb / (1 + .34h * rgb);
                return half4(rgb, lerp(center.a, adjacent.a, .26h)) * input.color;
            }
            ENDHLSL
        }
    }
}
