Shader "projectG/AvatarVerify/ExperimentalViewHud" {
    Properties {
        _Logo("Logo", 2D) = "white" {}
        _ViewSize("View Size (meters)", Vector) = (0.45, 0.13, 0, 0)
        _ViewOffset("View Offset (meters)", Vector) = (0, -0.3, 0, 0)
        _ViewDistance("View Distance (meters)", Float) = 1.25
        _State("State", Float) = 0
        _Transition("Transition", Range(0,1)) = 0
        _Progress("Progress", Range(0,1)) = 1
        _Width("Width", Float) = 3.5
        _Glint("Glint", Range(0,1)) = 0
        _Breathe("Breathe", Range(0,1)) = 0
        _CardMode("CardMode", Float) = 0
        _CardH("CardH", Float) = 484
        _OverCount("OverCount", Float) = 1
        _OkCount("OkCount", Float) = 2
        _RowRatios("RowRatios", Vector) = (1.1, 0.9, 0.375, 0)
        _CardContentAlpha("CardContentAlpha", Range(0,1)) = 1
        _BarFill("BarFill", Range(0,1)) = 1
        _CardAspect("CardAspect", Float) = 1.45
        _PillWidths("PillWidths", Vector) = (100, 110, 172, 74)
    }
    SubShader {
        Tags { "Queue"="Overlay-1" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _Logo;
            float4 _ViewSize, _ViewOffset;
            float _ViewDistance;
            float _State, _Transition, _Progress, _Width, _Glint, _Breathe;
            float _CardMode, _CardH, _OverCount, _OkCount, _CardContentAlpha, _BarFill, _CardAspect;
            float4 _RowRatios, _PillWidths;

            v2f vert(appdata v) {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // Prototype: camera-relative quad, rendered separately for each eye.
                // The source renderer must remain visible to Unity's culling system.
                float3 viewPosition = float3(v.vertex.x * _ViewSize.x + _ViewOffset.x,
                                             v.vertex.y * _ViewSize.y + _ViewOffset.y,
                                             -max(0.7, _ViewDistance));
                o.pos = mul(UNITY_MATRIX_P, float4(viewPosition, 1.0));
                o.uv = v.uv;
                return o;
            }

            float seg(float2 p, float2 a, float2 b) {
                float2 pa = p - a, ba = b - a;
                return length(pa - ba * saturate(dot(pa, ba) / max(dot(ba, ba), 1e-5)));
            }

            float sdRRect(float2 p, float2 minP, float2 maxP, float r) {
                float2 center = 0.5 * (minP + maxP);
                float2 halfSize = 0.5 * (maxP - minP) - r;
                float2 d = abs(p - center) - max(halfSize, 0.0);
                return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r;
            }

            void blendRect(inout float3 rgb, float2 p, float2 minP, float2 maxP, float r, float3 fillCol, float3 bdrCol, float bdrW) {
                float sd = sdRRect(p, minP, maxP, r);
                float aa = max(fwidth(sd), 0.75);
                float fillM = 1.0 - smoothstep(-aa, aa, sd);
                rgb = lerp(rgb, fillCol, fillM);
                if (bdrW > 0.0) {
                    float bdrM = fillM * smoothstep(-(bdrW + aa), -(bdrW - aa), sd);
                    rgb = lerp(rgb, bdrCol, bdrM);
                }
            }

            void drawBar(inout float3 rgb, float2 p, float x0, float x1, float y0, float h, float r, float ratio, float3 trackCol, float3 fillCol) {
                float w = x1 - x0;
                blendRect(rgb, p, float2(x0, y0), float2(x1, y0 + h), r, trackCol, float3(0, 0, 0), 0.0);
                float animRatio = ratio * saturate(_BarFill);
                float fillW = max(12.0 * saturate(_BarFill * 3.0), w * saturate(animRatio / 1.5));
                if (fillW > 1.0) {
                    blendRect(rgb, p, float2(x0, y0), float2(x0 + fillW, y0 + h), r, fillCol, float3(0, 0, 0), 0.0);
                }
                float tickX = x0 + w * (1.0 / 1.5);
                float dTick = sdRRect(p, float2(tickX - 1.0, y0 - 3.0), float2(tickX + 1.0, y0 + h + 3.0), 0.5);
                float aaT = max(fwidth(dTick), 0.5);
                float tickM = 1.0 - smoothstep(-aaT, aaT, dTick);
                rgb = lerp(rgb, float3(0.847, 0.871, 0.910), tickM);
            }

            float getRatio(int idx) {
                if (idx == 0) return _RowRatios.x;
                if (idx == 1) return _RowRatios.y;
                return _RowRatios.z;
            }

            fixed4 renderCard(v2f i) {
                float H = max(140.0, _CardH);
                float aspect = max(0.5, _CardAspect);
                float2 px = float2(i.uv.x * 700.0, (1.0 - i.uv.y) * H);

                // Outer rounded shape in true isotropic quad coordinates so age=0 matches the Checking capsule 1:1
                float2 isoP = (i.uv - 0.5) * float2(aspect, 1.0);
                float morphT = smoothstep(0.0, 1.0, _Transition);
                float outerR = lerp(0.47, 18.0 / H, morphT);
                float2 halfExt = float2(max(0.0, aspect * 0.5 - outerR - 0.012), max(0.0, 0.5 - outerR - 0.012));
                float2 qIso = abs(isoP) - halfExt;
                float cardSd = length(max(qIso, 0.0)) + min(max(qIso.x, qIso.y), 0.0) - outerR;
                float cardAA = max(fwidth(cardSd), 0.004);
                float inside = 1.0 - smoothstep(-cardAA, cardAA, cardSd);
                if (inside <= 0.001) return fixed4(0, 0, 0, 0);

                // Smoothly morph base from neutral black capsule -> dark obsidian-crimson (limit) or warm dark charcoal (amber unable)
                bool isAmberCard = _CardMode > 1.5;
                float3 cardBaseCol = isAmberCard ? float3(0.075, 0.063, 0.047) : float3(0.075, 0.051, 0.063);
                float3 baseRgb = lerp(float3(0.0, 0.0, 0.0), cardBaseCol, morphT);
                float3 rgb = baseRgb;
                float bdrW = lerp(0.014, 2.2 / H, morphT);
                float bdrMask = inside * smoothstep(-(bdrW + cardAA), -(bdrW - cardAA), cardSd);
                float3 monoBdr = float3(0.72, 0.74, 0.77);
                float3 redBdr = lerp(float3(0.729, 0.267, 0.306), float3(1.0, 0.43, 0.47), saturate(_Breathe * 0.45));
                float3 amberBdr = float3(0.961, 0.718, 0.310);
                float3 cardBdr = lerp(monoBdr, isAmberCard ? amberBdr : redBdr, smoothstep(0.0, 0.85, _Transition));

                // Smoothly fade out the Checking capsule's left ring + Project G logo instead of dropping on frame 0
                float oldIconFade = 1.0 - smoothstep(0.0, 0.38, _Transition);
                if (oldIconFade > 0.002) {
                    float2 oldIcon = isoP - float2(-aspect * 0.5 + 0.50, 0.0);
                    float od = length(oldIcon);
                    float oAngle = atan2(oldIcon.y, oldIcon.x);
                    float oSpin = frac((oAngle / 6.2831853) - _Time.y * 0.55);
                    float oRing = (1.0 - smoothstep(0.012, 0.023, abs(od - 0.255))) * step(oSpin, 0.72);
                    float2 luv = oldIcon / 0.28 + 0.5;
                    float oLogo = (all(luv >= 0.0) && all(luv <= 1.0)) ? tex2D(_Logo, luv).a : 0.0;
                    float oMask = saturate(oRing + oLogo) * oldIconFade;
                    rgb = lerp(rgb, float3(0.824, 0.847, 0.878), oMask);
                }

                float ca = saturate(_CardContentAlpha);
                if (ca > 0.002 && isAmberCard) {
                    float3 contentRgb = baseRgb;
                    px.y -= 16.0;

                    // Header left Amber ! circle icon
                    float2 ic = px - float2(46.0, 46.0);
                    float icD = length(ic) - 20.0;
                    float icAA = max(fwidth(icD), 0.75);
                    float icFill = 1.0 - smoothstep(-icAA, icAA, icD);
                    float icRing = icFill * smoothstep(-(2.2 + icAA), -(2.2 - icAA), icD);
                    contentRgb = lerp(contentRgb, float3(0.255, 0.173, 0.055), icFill);
                    contentRgb = lerp(contentRgb, float3(0.961, 0.718, 0.310), icRing);
                    float stemD = seg(ic, float2(0.0, -9.0), float2(0.0, 1.5));
                    float dotD = length(ic - float2(0.0, 7.5));
                    float exclM = max(1.0 - smoothstep(1.3, 2.2, stemD), 1.0 - smoothstep(1.6, 2.5, dotD));
                    contentRgb = lerp(contentRgb, float3(1.0, 0.824, 0.486), exclM);

                    // Header divider
                    blendRect(contentRgb, px, float2(24.0, 87.5), float2(676.0, 88.8), 0.0,
                              float3(0.255, 0.200, 0.125), float3(0, 0, 0), 0.0);

                    // Compact TRY guidance box (no metric bars, no OVER pill)
                    float gY0 = 102.0;
                    float gY1 = 204.0;
                    blendRect(contentRgb, px, float2(24.0, gY0), float2(676.0, gY1), 12.0,
                              float3(0.110, 0.094, 0.075), float3(0.450, 0.330, 0.165), 1.2);

                    // TRY amber pill (dynamic width from _PillWidths.w)
                    float unablePillW = clamp(_PillWidths.w, 56.0, 210.0);
                    blendRect(contentRgb, px, float2(38.0, gY0 + 14.0), float2(38.0 + unablePillW, gY0 + 44.0), 6.0,
                              float3(0.245, 0.168, 0.070), float3(0.680, 0.490, 0.210), 1.2);

                    rgb = lerp(baseRgb, contentRgb, ca);
                } else if (ca > 0.002) {
                    float3 contentRgb = baseRgb;
                    // Extra top padding for the enlarged header; keep all content aligned.
                    px.y -= 16.0;

                    // Header left X circle icon
                    float2 ic = px - float2(46.0, 46.0);
                    float icD = length(ic) - 20.0;
                    float icAA = max(fwidth(icD), 0.75);
                    float icFill = 1.0 - smoothstep(-icAA, icAA, icD);
                    float icRing = icFill * smoothstep(-(2.2 + icAA), -(2.2 - icAA), icD);
                    contentRgb = lerp(contentRgb, float3(0.282, 0.094, 0.118), icFill);
                    contentRgb = lerp(contentRgb, float3(1.0, 0.400, 0.439), icRing);
                    float xD = min(seg(ic, float2(-7.0, -7.0), float2(7.0, 7.0)),
                                   seg(ic, float2(-7.0, 7.0), float2(7.0, -7.0)));
                    float xM = 1.0 - smoothstep(1.2, 2.1, xD);
                    contentRgb = lerp(contentRgb, float3(1.0, 0.541, 0.569), xM);

                    // Header right "N OVER" pill (dynamic width from _PillWidths.x, right-aligned to 676)
                    float overPillW = clamp(_PillWidths.x, 76.0, 220.0);
                    blendRect(contentRgb, px, float2(676.0 - overPillW, 28.0), float2(676.0, 62.0), 17.0,
                              float3(0.282, 0.094, 0.118), float3(0.690, 0.243, 0.282), 1.3);

                    // Header divider
                    blendRect(contentRgb, px, float2(24.0, 87.5), float2(676.0, 88.8), 0.0,
                              float3(0.212, 0.141, 0.157), float3(0, 0, 0), 0.0);

                    // Unified Red OVER group box
                    int overN = clamp((int)(_OverCount + 0.5), 1, 3);
                    int okN = clamp((int)(_OkCount + 0.5), 0, 2);
                    float grpY0 = 102.0;
                    float grpH = 12.0 + overN * 72.0;
                    float grpY1 = grpY0 + grpH;
                    blendRect(contentRgb, px, float2(24.0, grpY0), float2(676.0, grpY1), 14.0,
                              float3(0.149, 0.067, 0.086), float3(0.541, 0.188, 0.227), 1.2);

                    for (int k = 0; k < 3; k++) {
                        if (k >= overN) break;
                        float ry = grpY0 + 6.0 + k * 72.0;
                        if (k > 0) {
                            blendRect(contentRgb, px, float2(40.0, ry - 0.5), float2(660.0, ry + 0.7), 0.0,
                                      float3(0.290, 0.125, 0.149), float3(0, 0, 0), 0.0);
                        }
                        drawBar(contentRgb, px, 40.0, 660.0, ry + 45.0, 10.0, 5.0, getRatio(k),
                                float3(0.188, 0.118, 0.133), float3(1.0, 0.400, 0.439));
                    }

                    // Unified Calm Green OK group box (only when okN > 0)
                    float nextY = grpY1;
                    if (okN > 0) {
                        float okY0 = grpY1 + 12.0;
                        float okH = 12.0 + okN * 62.0;
                        float okY1 = okY0 + okH;
                        blendRect(contentRgb, px, float2(24.0, okY0), float2(676.0, okY1), 14.0,
                                  float3(0.082, 0.106, 0.098), float3(0.180, 0.337, 0.259), 1.2);

                        for (int m = 0; m < 2; m++) {
                            if (m >= okN) break;
                            float ry = okY0 + 6.0 + m * 62.0;
                            if (m > 0) {
                                blendRect(contentRgb, px, float2(40.0, ry - 0.5), float2(660.0, ry + 0.7), 0.0,
                                          float3(0.149, 0.212, 0.180), float3(0, 0, 0), 0.0);
                            }
                            drawBar(contentRgb, px, 40.0, 660.0, ry + 38.0, 8.0, 4.0, getRatio(overN + m),
                                    float3(0.125, 0.165, 0.149), float3(0.180, 0.780, 0.380));
                        }
                        nextY = okY1;
                    }

                    // Unified Guidance Box (2-row TRY NOW + OPTIMIZE LATER sized to match metric rows)
                    float gY0 = nextY + 14.0;
                    float gY1 = gY0 + 108.0;
                    blendRect(contentRgb, px, float2(24.0, gY0), float2(676.0, gY1), 12.0,
                              float3(0.086, 0.094, 0.125), float3(0.212, 0.243, 0.314), 1.2);

                    // TRY NOW blue pill (dynamic width from _PillWidths.y)
                    float tryPillW = clamp(_PillWidths.y, 68.0, 250.0);
                    blendRect(contentRgb, px, float2(38.0, gY0 + 12.0), float2(38.0 + tryPillW, gY0 + 42.0), 6.0,
                              float3(0.110, 0.188, 0.298), float3(0.298, 0.502, 0.769), 1.2);

                    // Guidance inner divider
                    blendRect(contentRgb, px, float2(38.0, gY0 + 53.5), float2(662.0, gY0 + 54.7), 0.0,
                              float3(0.165, 0.188, 0.243), float3(0, 0, 0), 0.0);

                    // OPTIMIZE LATER amber pill (dynamic width from _PillWidths.z)
                    float optPillW = clamp(_PillWidths.z, 78.0, 265.0);
                    blendRect(contentRgb, px, float2(38.0, gY0 + 66.0), float2(38.0 + optPillW, gY0 + 96.0), 6.0,
                              float3(0.204, 0.141, 0.086), float3(0.486, 0.345, 0.180), 1.2);

                    rgb = lerp(baseRgb, contentRgb, ca);
                }

                // Outer uniform border + subtle rim glint sweep
                rgb = lerp(rgb, cardBdr, bdrMask);
                if (_Glint > 0.001 && _Glint < 0.999) {
                    float gx = lerp(-40.0, 740.0, smoothstep(0.0, 1.0, _Glint));
                    float band = exp(-pow((px.x - gx) / 70.0, 2.0));
                    float glint = bdrMask * band * sin(_Glint * 3.14159265) * 0.85;
                    rgb = lerp(rgb, float3(1.0, 1.0, 1.0), saturate(glint));
                }

                #if !defined(UNITY_COLORSPACE_GAMMA)
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb, inside * _Progress * 0.985);
            }

            fixed4 frag(v2f i) : SV_Target {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_CardMode > 0.5) {
                    return renderCard(i);
                }
                float w = max(1.0, _Width);
                float2 p = (i.uv - 0.5) * float2(w, 1.0);
                float2 q = abs(p) - float2(max(0.0, w * 0.5 - 0.49), 0.0);
                float sd = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - 0.47;

                float inside = 1.0 - smoothstep(-0.012, 0.012, sd);
                float edge = inside * smoothstep(-0.024, -0.008, sd);

                float3 mono = float3(0.824, 0.847, 0.878);
                float3 target = _State < 1.5 ? float3(0.341, 0.910, 0.722)
                              : (_State < 2.5 ? float3(1.0, 0.400, 0.439)
                              : float3(0.961, 0.718, 0.310));
                float f = _State < 0.5 ? 0.0 : smoothstep(0.0, 1.0, _Transition);
                float3 accent = lerp(mono, target, f);

                // Neutral black base; status colour stays on the border and icon.
                float3 baseBg = float3(0.0, 0.0, 0.0);

                // Icon center (padded inside left capsule cap)
                float2 icon = p - float2(-w * 0.5 + 0.50, 0.0);
                float d = length(icon);
                float angle = atan2(icon.y, icon.x);
                float spin = frac((angle / 6.2831853) - _Time.y * 0.55);
                float arcSpan = lerp(0.72, 1.0, smoothstep(0.0, 0.65, f));
                float ringMask = (1.0 - smoothstep(0.012, 0.023, abs(d - 0.255))) * step(spin, arcSpan);

                // Padded Project G logo inside ring (zero overlap) -> fades out before mark draws
                float logoFade = saturate(1.0 - smoothstep(0.0, 0.45, f));
                float2 luv = icon / 0.28 + 0.5;
                float logo = 0.0;
                if (all(luv >= 0.0) && all(luv <= 1.0)) {
                    logo = tex2D(_Logo, luv).a * logoFade;
                }

                // Result marks (progressive draw for checkmark, clean reveal for X and !)
                float markP = smoothstep(0.30, 0.85, f);
                float mark = 0.0;
                if (_State > 0.5 && _State < 1.5 && markP > 0.01) {
                    float2 p1 = float2(-0.115, 0.005);
                    float2 p2 = float2(-0.020, -0.095);
                    float2 p3 = float2(0.125, 0.090);
                    float u1 = saturate(markP / 0.45);
                    float d1 = seg(icon, p1, lerp(p1, p2, u1));
                    float d2 = 10.0;
                    if (markP > 0.45) {
                        float u2 = saturate((markP - 0.45) / 0.55);
                        d2 = seg(icon, p2, lerp(p2, p3, u2));
                    }
                    mark = (1.0 - smoothstep(0.016, 0.030, min(d1, d2))) * smoothstep(0.0, 0.15, markP);
                } else if (_State >= 1.5 && _State < 2.5 && markP > 0.01) {
                    float dx = min(seg(icon, float2(-0.095, -0.095), float2(0.095, 0.095)),
                                   seg(icon, float2(-0.095, 0.095), float2(0.095, -0.095)));
                    mark = (1.0 - smoothstep(0.016, 0.030, dx)) * markP;
                } else if (_State >= 2.5 && markP > 0.01) {
                    float stem = 1.0 - smoothstep(0.017, 0.030, seg(icon, float2(0.0, -0.025), float2(0.0, 0.115)));
                    float dotm = 1.0 - smoothstep(0.020, 0.033, length(icon - float2(0.0, -0.105)));
                    mark = max(stem, dotm) * markP;
                }

                // Border intensity + fail slow breathe + signature Rim Glint sweep
                float borderAlpha = saturate(0.45 + 0.40 * f + 0.18 * _Breathe);
                float glint = 0.0;
                if (_Glint > 0.001 && _Glint < 0.999) {
                    float gx = lerp(-w * 0.55, w * 0.55, smoothstep(0.0, 1.0, _Glint));
                    float passGlint = step(0.5, _State) * (1.0 - step(1.5, _State));
                    float band = exp(-pow((p.x - gx) / lerp(0.38, 0.56, passGlint), 2.0));
                    float sweep = sin(_Glint * 3.14159265);
                    glint = edge * band * lerp(sweep * 0.95, sqrt(max(0.0, sweep)) * 1.45, passGlint);
                }

                float iconMask = saturate(ringMask + logo + mark);
                float3 rgb = lerp(baseBg, accent, saturate(edge * borderAlpha + iconMask));
                rgb = lerp(rgb, float3(1.0, 1.0, 1.0), saturate(glint));

                float outAlpha = inside * _Progress * lerp(0.98, 1.0, saturate(edge + iconMask));
                return float4(rgb, outAlpha);
            }
            ENDCG
        }
    }
}
