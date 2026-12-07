Shader "ProjectC/UI/Fragment Dissolve"
{
    Properties
    {
        [PerRendererData] _MainTex("Fragment Artwork", 2D) = "white" {}
        _Dissolve("Dissolve", Range(0, 1)) = 0
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct MeshVertex
            {
                float4 position : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct PixelInput
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _ClipRect;
            half _Dissolve;

            PixelInput Vert(MeshVertex source)
            {
                PixelInput output;
                output.position = UnityObjectToClipPos(source.position);
                output.local = source.position.xy;
                output.color = source.color;
                output.uv = source.uv;
                return output;
            }

            fixed4 Frag(PixelInput input) : SV_Target
            {
                float2 cell = floor(input.uv * 79);
                half grain = frac(sin(dot(cell, float2(17.13, 91.7))) * 43758.5453);
                half edge = .47 * grain + .53 * input.uv.y - _Dissolve;
                fixed4 art = tex2D(_MainTex, input.uv) * input.color;
                art.rgb = lerp(art.rgb, fixed3(.86, .90, 1), (1 - smoothstep(.025, .105, edge)) * .70);
                art.a *= smoothstep(0, .04, edge + .025);
                #ifdef UNITY_UI_CLIP_RECT
                art.a *= UnityGet2DClipping(input.local, _ClipRect);
                #endif
                return art;
            }
            ENDCG
        }
    }
}
