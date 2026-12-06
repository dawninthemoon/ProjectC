Shader "ProjectC/UI/Slim Turn Backdrop"
{
    Properties { [PerRendererData] _MainTex ("Board", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Pixel { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };

            Pixel vert(Vertex input)
            {
                Pixel output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Pixel input) : SV_Target
            {
                half3 board = 0;
                float2 boardUv = input.uv;
                #if UNITY_UV_STARTS_AT_TOP
                    boardUv.y = 1 - boardUv.y;
                #endif
                float2 stride = float2(0.0031, 0.0055);
                [unroll] for (int y = -2; y <= 2; y++)
                {
                    [unroll] for (int x = -2; x <= 2; x++)
                    {
                        board += tex2D(_MainTex, saturate(boardUv + float2(x, y) * stride)).rgb *
                            (3 - abs(x)) * (3 - abs(y));
                    }
                }
                float2 coordinate = (input.uv - .5) * float2(1920, 1080);
                float2 lattice = frac(float2(.866 * coordinate.x - .5 * coordinate.y,
                    .5 * coordinate.x + .866 * coordinate.y) / 156.0);
                float grid = 1 - smoothstep(.004, .009, min(lattice.x, lattice.y));
                return half4(lerp(board / 81, half3(.047, .039, .086), .38) + grid * .06, input.color.a);
            }
            ENDCG
        }
    }
}
