// MRS/SkinAnchor
// 表现层替换着色器：一张 SpriteRenderer 完成「现实 ↔ 映界」交叉淡入 + 呼吸波纹。
//
// 设计要点：
// 1. 交叉淡入放在 GPU 做，CPU 只传一个 _Blend 值，避免换 Sprite 的瞬切。
// 2. 呼吸用 UV 正弦波纹，幅度极小（0.01~0.02），产生「活着」的感觉而非「果冻」。
// 3. 两张贴图都带 alpha，交叉淡入时用亮度差做 soft-light，
//    让「卷帘变布幔」这类材质变化在过渡中更明显。

Shader "MRS/SkinAnchor"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _SurfaceTex ("现实贴图", 2D) = "white" {}
        _ReflectiaTex ("映界贴图", 2D) = "black" {}
        _Blend ("混合值 0=现实 1=映界", Range(0,1)) = 0
        _BreatheAmplitude ("呼吸幅度", Range(0,0.05)) = 0.012
        _BreatheSpeed ("呼吸速度 (Hz)", Range(0,1.5)) = 0.35
        _BreatheTime ("呼吸时间", Float) = 0
        _Tint ("附加着色", Color) = (1,1,1,1)
        _PixelSnap ("像素对齐", Range(0,1)) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
        CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float2 texcoord : TEXCOORD0;
                float4 color    : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                float4 color    : COLOR;
                float  blend    : TEXCOORD1;
                float  breathe  : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            sampler2D _SurfaceTex;
            sampler2D _ReflectiaTex;

            float  _Blend;
            float  _BreatheAmplitude;
            float  _BreatheSpeed;
            float  _BreatheTime;
            float4 _Tint;
            float  _PixelSnap;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.vertex = UnityObjectToClipPos(IN.vertex);

                // ---- 呼吸：UV 方向的极小正弦位移 ----
                // 注意：这里位移 UV 而不是顶点，是有意为之。
                // 位移 UV 不会破坏碰撞体与精灵边界，成本也更低；
                // 位移顶点会让画面「变形」，正是我们要避免的廉价感来源。
                float wave = sin(_BreatheTime * _BreatheSpeed * 6.28318
                                  + IN.texcoord.y * 3.14159)
                             * _BreatheAmplitude;

                float2 uv = IN.texcoord + float2(wave, wave * 0.5);

                // 像素对齐：采样时对齐到像素网格，消除波纹导致的画面抖动
                if (_PixelSnap > 0.5)
                {
                    float2 texel = 1.0 / _ScreenParams.xy;
                    uv = floor(uv / texel) * texel;
                }

                OUT.texcoord = uv;
                OUT.color    = IN.color * _Tint;
                OUT.blend    = _Blend;
                OUT.breathe  = _BreatheAmplitude;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // _MainTex 若未指定则回退为白色（不使用图集时会遇到）
                float4 baseTex = tex2D(_MainTex, IN.texcoord);
                float mask = baseTex.a;
                if (mask < 0.003) discard;

                float4 s = tex2D(_SurfaceTex,  IN.texcoord);
                float4 r = tex2D(_ReflectiaTex, IN.texcoord);

                // 色彩交叉淡入：直接在两张贴图间插值
                float4 col = lerp(s, r, IN.blend);

                // 过渡期（0.15~0.85）额外加一点柔光，
                // 模拟「现实正在变成梦」的那一瞬，也是薄雾遮罩的补充
                float mid = 1.0 - abs(IN.blend * 2.0 - 1.0);   // 0.5 处为 1
                col.rgb += mid * 0.10 * float3(1.0, 0.94, 0.82);

                col.a *= mask;
                col.rgb *= col.a;      // 预乘处理，避免边缘发黑
                col.rgb *= IN.color.rgb;
                col.a   *= IN.color.a;

                return col;
            }
        ENDCG
        }
    }

    Fallback "Sprites/Default"
}
