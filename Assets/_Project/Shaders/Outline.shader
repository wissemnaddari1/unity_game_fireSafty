// Inverted-hull outline used for hover highlight on equipment (FS-T1). Appended as an extra
// material slot while hovered. URP, SRP-Batcher compatible, single-pass instanced (VR) safe.
Shader "Project/Outline"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (1, 0.62, 0.12, 1)
        _OutlineWidth ("Outline Width (m)", Float) = 0.006
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                float dist = distance(posWS, GetCameraPositionWS());
                posWS += nWS * _OutlineWidth * clamp(dist, 0.5, 4.0);
                o.positionCS = TransformWorldToHClip(posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half pulse = 0.8h + 0.2h * sin(_Time.y * 6.0);
                return half4(_OutlineColor.rgb * pulse * 1.6h, 1.0h);
            }
            ENDHLSL
        }
    }
}
