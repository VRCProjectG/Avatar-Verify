// (texture pass only - rendered by PolygonScanner only when a player's textures need re-checking)
// Used as a REPLACEMENT shader by PolygonScanner (Camera.RenderWithShader).
// Every rendered triangle is assigned to the nearest player and accumulated (additive blend) into a
// 1-row float RenderTexture, STRIDE (20) pixels per player slot:
//   +0  mesh triangles              +1  particle / trail triangles
//   +2  material slots (draw calls) +3  estimated texture memory KB (all known slots)
//   +4..+7   texture KB by type:   color, normal, emission, other
//   +8..+11  mesh triangles by shader family:  lilToon, Poiyomi, Standard, other/unclear
//   +12..+15 material slots by shader family
//   +16..+19 texture KB by shader family
// Second region (pass 2, BlendOp Max) at UNIQUE_BASE + slot * NSLOTS + slotIndex:
//   the LARGEST texture seen in each texture slot for that player -> summing these gives a
//   "deduplicated" estimate (assumes materials that use the same slot share the same texture).
//
// Player data comes from VRCShader globals (set from Udon):
//   _UdonPCPlayers[i*4 + 0..2] = feet position, [i*4 + 3] = avatar height (m)
//   _UdonPCCount  = number of player slots
//   _UdonPCWidth  = RenderTexture width
Shader "Hidden/projectG/AvatarVerify/TriangleCounterTex"
{
    CGINCLUDE
            #include "UnityCG.cginc"
            #include "UnityStandardParticleInstancing.cginc"
            // GPU-instanced MESH particles: without this, Unity draws every particle mesh at the
            // world origin (instance matrices ignored). With it, vertInstancingSetup() loads each
            // particle's own matrix, and UNITY_PARTICLE_INSTANCING_ENABLED tells us it is a particle.

            #define MAX_PLAYERS 80
            #define UNIQUE_BASE (MAX_PLAYERS * STRIDE)
            #define NSLOTS 167
            #define STRIDE 20

            float _UdonPCPlayers[MAX_PLAYERS * 4];
            float _UdonPCCount;
            float _UdonPCWidth;

            // ---- shader family detection --------------------------------------------------------
            // A replacement shader receives the ORIGINAL material's property values (0 if absent).
            // Markers verified in the real shader files (lilToon lts.shader, Poiyomi Toon 9.0.61):
            //   lilToon : _lilToonVersion (Int, default 45)           - not in Poiyomi/Standard
            //   Poiyomi : _ForgotToLockMaterial (Int, default 1), shader_is_using_thry_editor (69 once
            //             opened in the Thry editor); both kept in locked (optimized) Poiyomi shaders
            //   Standard: _SpecularHighlights / _GlossyReflections (default 1) - not in lilToon/Poiyomi
            // A material keeps old properties when its shader is switched, so a material showing BOTH
            // lilToon and Poiyomi markers is put in "other/unclear" instead of guessing
            // (5 of 300 real materials checked had both).
            float _lilToonVersion;
            float _ForgotToLockMaterial;
            float shader_is_using_thry_editor;
            float _SpecularHighlights;
            float _GlossyReflections;

            int shaderFamily()   // 0 lilToon, 1 Poiyomi, 2 Standard, 3 other/unclear
            {
                bool lil = _lilToonVersion > 0.5;
                bool poi = _ForgotToLockMaterial > 0.5 || shader_is_using_thry_editor > 0.5;
                if (lil && poi) return 3;
                if (lil) return 0;
                if (poi) return 1;
                if (_SpecularHighlights > 0.5 || _GlossyReflections > 0.5) return 2;
                return 3;
            }

            // ---- texture slots ------------------------------------------------------------------
            // *_TexelSize zw = width/height of the texture the avatar's material has in that slot
            // (verified: 1x1 = empty slot, 0 = no such property).
            // Only the slots of the DETECTED shader family are counted (Lil 54, Poi 122, Std 10, Other 3; 167 unique):
            // materials keep leftover slots from shaders they used before, and counting those inflated the
            // estimate ~10x on a real avatar (VRChat Avatar Stats 130 MB vs 1,411 MB). lilToon's
            // _BaseMap/_BaseColorMap are excluded: lilToon marks them as dummy copies of _MainTex
            // (lilPropertyNameChecker.IsDummyProperty). "Other" shaders only count _MainTex/_BumpMap/_EmissionMap.
            // Still an estimate: the same texture used by several materials is counted once per material.
            float4 _ALDecalColorMask_TexelSize;
            float4 _AlphaMask_TexelSize;
            float4 _AlphaTexture_TexelSize;
            float4 _AnisoColorMap_TexelSize;
            float4 _AnisoNoiseMap_TexelSize;
            float4 _AnisotropyScaleMask_TexelSize;
            float4 _AnisotropyShiftNoiseMask_TexelSize;
            float4 _AnisotropyTangentMap_TexelSize;
            float4 _AudioLinkLocalMap_TexelSize;
            float4 _AudioLinkMask_TexelSize;
            float4 _BackFaceMask_TexelSize;
            float4 _BackFaceTexture_TexelSize;
            float4 _BacklightColorTex_TexelSize;
            float4 _BlueTexture_TexelSize;
            float4 _Bump2ndMap_TexelSize;
            float4 _Bump2ndScaleMask_TexelSize;
            float4 _BumpMap_TexelSize;
            float4 _ClearCoatMaps_TexelSize;
            float4 _ClothDFG_TexelSize;
            float4 _ClothMetallicSmoothnessMap_TexelSize;
            float4 _CubeMapMask_TexelSize;
            float4 _DecalMask_TexelSize;
            float4 _DecalTexture_TexelSize;
            float4 _DecalTexture1_TexelSize;
            float4 _DecalTexture2_TexelSize;
            float4 _DecalTexture3_TexelSize;
            float4 _DepthBulgeMask_TexelSize;
            float4 _DepthMask_TexelSize;
            float4 _DepthTexture_TexelSize;
            float4 _DetailAlbedoMap_TexelSize;
            float4 _DetailMask_TexelSize;
            float4 _DetailNormalMap_TexelSize;
            float4 _DetailTex_TexelSize;
            float4 _DissolveDetailNoise_TexelSize;
            float4 _DissolveEdgeGradient_TexelSize;
            float4 _DissolveMask_TexelSize;
            float4 _DissolveNoiseMask_TexelSize;
            float4 _DissolveNoiseTexture_TexelSize;
            float4 _DissolveToTexture_TexelSize;
            float4 _DistortionFlowTexture_TexelSize;
            float4 _DistortionFlowTexture1_TexelSize;
            float4 _DistortionMask_TexelSize;
            float4 _DitherTex_TexelSize;
            float4 _Emission2ndBlendMask_TexelSize;
            float4 _Emission2ndGradTex_TexelSize;
            float4 _Emission2ndMap_TexelSize;
            float4 _EmissionBlendMask_TexelSize;
            float4 _EmissionGradTex_TexelSize;
            float4 _EmissionMap_TexelSize;
            float4 _EmissionMap1_TexelSize;
            float4 _EmissionMap2_TexelSize;
            float4 _EmissionMap3_TexelSize;
            float4 _EmissionMask_TexelSize;
            float4 _EmissionMask1_TexelSize;
            float4 _EmissionMask2_TexelSize;
            float4 _EmissionMask3_TexelSize;
            float4 _EmissionScrollingCurve_TexelSize;
            float4 _EmissionScrollingCurve1_TexelSize;
            float4 _EmissionScrollingCurve2_TexelSize;
            float4 _EmissionScrollingCurve3_TexelSize;
            float4 _FlipbookMask_TexelSize;
            float4 _GlitterColorMap_TexelSize;
            float4 _GlitterColorTex_TexelSize;
            float4 _GlitterMask_TexelSize;
            float4 _GlitterShapeTex_TexelSize;
            float4 _GlitterTexture_TexelSize;
            float4 _GlobalMaskTexture0_TexelSize;
            float4 _GlobalMaskTexture1_TexelSize;
            float4 _GlobalMaskTexture2_TexelSize;
            float4 _GlobalMaskTexture3_TexelSize;
            float4 _GreenTexture_TexelSize;
            float4 _HeightMap_TexelSize;
            float4 _Heightmask_TexelSize;
            float4 _HighColorMask_TexelSize;
            float4 _LightingAOMaps_TexelSize;
            float4 _LightingDetailShadowMaps_TexelSize;
            float4 _LightingShadowMasks_TexelSize;
            float4 _Main2ndBlendMask_TexelSize;
            float4 _Main2ndDissolveMask_TexelSize;
            float4 _Main2ndDissolveNoiseMask_TexelSize;
            float4 _Main2ndTex_TexelSize;
            float4 _Main3rdBlendMask_TexelSize;
            float4 _Main3rdDissolveMask_TexelSize;
            float4 _Main3rdDissolveNoiseMask_TexelSize;
            float4 _Main3rdTex_TexelSize;
            float4 _MainColorAdjustMask_TexelSize;
            float4 _MainColorAdjustTexture_TexelSize;
            float4 _MainGradationTex_TexelSize;
            float4 _MainTex_TexelSize;
            float4 _MatCap2ndBlendMask_TexelSize;
            float4 _MatCap2ndBumpMap_TexelSize;
            float4 _MatCap2ndTex_TexelSize;
            float4 _MatCapBlendMask_TexelSize;
            float4 _MatCapBumpMap_TexelSize;
            float4 _MatCapTex_TexelSize;
            float4 _Matcap_TexelSize;
            float4 _Matcap0NormalMap_TexelSize;
            float4 _Matcap1NormalMap_TexelSize;
            float4 _Matcap2_TexelSize;
            float4 _Matcap2Mask_TexelSize;
            float4 _Matcap2NormalMap_TexelSize;
            float4 _Matcap3_TexelSize;
            float4 _Matcap3Mask_TexelSize;
            float4 _Matcap3NormalMap_TexelSize;
            float4 _Matcap4_TexelSize;
            float4 _Matcap4Mask_TexelSize;
            float4 _MatcapMask_TexelSize;
            float4 _MetallicGlossMap_TexelSize;
            float4 _MirrorTexture_TexelSize;
            float4 _MochieMetallicMaps_TexelSize;
            float4 _MultilayerMathBlurMap_TexelSize;
            float4 _OcclusionMap_TexelSize;
            float4 _OutlineMask_TexelSize;
            float4 _OutlineTex_TexelSize;
            float4 _OutlineTexture_TexelSize;
            float4 _OutlineVectorTex_TexelSize;
            float4 _OutlineWidthMask_TexelSize;
            float4 _PPMask_TexelSize;
            float4 _ParallaxInternalMap_TexelSize;
            float4 _ParallaxInternalMapMask_TexelSize;
            float4 _ParallaxMap_TexelSize;
            float4 _PathingColorMap_TexelSize;
            float4 _PathingMap_TexelSize;
            float4 _RGBAMetallicMaps_TexelSize;
            float4 _RGBASmoothnessMaps_TexelSize;
            float4 _RGBMask_TexelSize;
            float4 _Ramp_TexelSize;
            float4 _RedTexture_TexelSize;
            float4 _ReflectionColorTex_TexelSize;
            float4 _RgbNormalA_TexelSize;
            float4 _RgbNormalB_TexelSize;
            float4 _RgbNormalG_TexelSize;
            float4 _RgbNormalR_TexelSize;
            float4 _Rim2ColorTex_TexelSize;
            float4 _Rim2LightMask_TexelSize;
            float4 _Rim2Mask_TexelSize;
            float4 _Rim2Tex_TexelSize;
            float4 _RimColorTex_TexelSize;
            float4 _RimEnviroMask_TexelSize;
            float4 _RimLightMask_TexelSize;
            float4 _RimMask_TexelSize;
            float4 _RimShadeMask_TexelSize;
            float4 _RimTex_TexelSize;
            float4 _SDFShadingTexture_TexelSize;
            float4 _SSSThicknessMap_TexelSize;
            float4 _ShadeMap_TexelSize;
            float4 _Shadow2ndColorTex_TexelSize;
            float4 _Shadow3rdColorTex_TexelSize;
            float4 _ShadowBlurMask_TexelSize;
            float4 _ShadowBorderMask_TexelSize;
            float4 _ShadowColorTex_TexelSize;
            float4 _ShadowStrengthMask_TexelSize;
            float4 _SkinLUT_TexelSize;
            float4 _SkinThicknessMap_TexelSize;
            float4 _SmoothnessTex_TexelSize;
            float4 _SpecGlossMap_TexelSize;
            float4 _Tex_TexelSize;
            float4 _TextGlyphs_TexelSize;
            float4 _ToonRamp_TexelSize;
            float4 _VertexGlitchMap_TexelSize;
            float4 _VertexManipulationHeightMask_TexelSize;
            float4 _VideoGameboyRamp_TexelSize;
            float4 _VideoMaskTexture_TexelSize;
            float4 _VideoPixelTexture_TexelSize;
            float4 _VideoTex_TexelSize;
            float4 _VoronoiMask_TexelSize;
            float4 _VoronoiNoise_TexelSize;

            // estimated GPU memory of one texture slot in KB:
            // assume block-compressed (BC7/DXT5 ~ 1 byte per pixel) + full mip chain (x 4/3)
            float texKB(float4 texelSize)
            {
                float w = texelSize.z, h = texelSize.w;
                if (w <= 4 || h <= 4) return 0;      // empty slot (Unity's default) or no such property
                return w * h * (4.0 / 3.0) / 1024.0;
            }

            float texLilColor()
            {
                float kb = 0;
                kb += texKB(_Main2ndTex_TexelSize);
                kb += texKB(_Main3rdTex_TexelSize);
                kb += texKB(_MainTex_TexelSize);
                return kb;
            }
            float texLilNormal()
            {
                float kb = 0;
                kb += texKB(_Bump2ndMap_TexelSize);
                kb += texKB(_Bump2ndScaleMask_TexelSize);
                kb += texKB(_BumpMap_TexelSize);
                kb += texKB(_MatCap2ndBumpMap_TexelSize);
                kb += texKB(_MatCapBumpMap_TexelSize);
                return kb;
            }
            float texLilEmission()
            {
                float kb = 0;
                kb += texKB(_Emission2ndBlendMask_TexelSize);
                kb += texKB(_Emission2ndGradTex_TexelSize);
                kb += texKB(_Emission2ndMap_TexelSize);
                kb += texKB(_EmissionBlendMask_TexelSize);
                kb += texKB(_EmissionGradTex_TexelSize);
                kb += texKB(_EmissionMap_TexelSize);
                return kb;
            }
            float texLilRest()
            {
                float kb = 0;
                kb += texKB(_AlphaMask_TexelSize);
                kb += texKB(_AnisotropyScaleMask_TexelSize);
                kb += texKB(_AnisotropyShiftNoiseMask_TexelSize);
                kb += texKB(_AnisotropyTangentMap_TexelSize);
                kb += texKB(_AudioLinkLocalMap_TexelSize);
                kb += texKB(_AudioLinkMask_TexelSize);
                kb += texKB(_BacklightColorTex_TexelSize);
                kb += texKB(_DissolveMask_TexelSize);
                kb += texKB(_DissolveNoiseMask_TexelSize);
                kb += texKB(_DitherTex_TexelSize);
                kb += texKB(_GlitterColorTex_TexelSize);
                kb += texKB(_GlitterShapeTex_TexelSize);
                kb += texKB(_Main2ndBlendMask_TexelSize);
                kb += texKB(_Main2ndDissolveMask_TexelSize);
                kb += texKB(_Main2ndDissolveNoiseMask_TexelSize);
                kb += texKB(_Main3rdBlendMask_TexelSize);
                kb += texKB(_Main3rdDissolveMask_TexelSize);
                kb += texKB(_Main3rdDissolveNoiseMask_TexelSize);
                kb += texKB(_MainColorAdjustMask_TexelSize);
                kb += texKB(_MainGradationTex_TexelSize);
                kb += texKB(_MatCap2ndBlendMask_TexelSize);
                kb += texKB(_MatCap2ndTex_TexelSize);
                kb += texKB(_MatCapBlendMask_TexelSize);
                kb += texKB(_MatCapTex_TexelSize);
                kb += texKB(_MetallicGlossMap_TexelSize);
                kb += texKB(_OutlineTex_TexelSize);
                kb += texKB(_OutlineVectorTex_TexelSize);
                kb += texKB(_OutlineWidthMask_TexelSize);
                kb += texKB(_ParallaxMap_TexelSize);
                kb += texKB(_Ramp_TexelSize);
                kb += texKB(_ReflectionColorTex_TexelSize);
                kb += texKB(_RimColorTex_TexelSize);
                kb += texKB(_RimShadeMask_TexelSize);
                kb += texKB(_Shadow2ndColorTex_TexelSize);
                kb += texKB(_Shadow3rdColorTex_TexelSize);
                kb += texKB(_ShadowBlurMask_TexelSize);
                kb += texKB(_ShadowBorderMask_TexelSize);
                kb += texKB(_ShadowColorTex_TexelSize);
                kb += texKB(_ShadowStrengthMask_TexelSize);
                kb += texKB(_SmoothnessTex_TexelSize);
                return kb;
            }
            float texPoiColor()
            {
                float kb = 0;
                kb += texKB(_DecalTexture_TexelSize);
                kb += texKB(_DecalTexture1_TexelSize);
                kb += texKB(_DecalTexture2_TexelSize);
                kb += texKB(_DecalTexture3_TexelSize);
                kb += texKB(_DetailTex_TexelSize);
                kb += texKB(_MainTex_TexelSize);
                return kb;
            }
            float texPoiNormal()
            {
                float kb = 0;
                kb += texKB(_BumpMap_TexelSize);
                kb += texKB(_DetailNormalMap_TexelSize);
                kb += texKB(_Matcap0NormalMap_TexelSize);
                kb += texKB(_Matcap1NormalMap_TexelSize);
                kb += texKB(_Matcap2NormalMap_TexelSize);
                kb += texKB(_Matcap3NormalMap_TexelSize);
                kb += texKB(_RgbNormalA_TexelSize);
                kb += texKB(_RgbNormalB_TexelSize);
                kb += texKB(_RgbNormalG_TexelSize);
                kb += texKB(_RgbNormalR_TexelSize);
                return kb;
            }
            float texPoiEmission()
            {
                float kb = 0;
                kb += texKB(_EmissionMap_TexelSize);
                kb += texKB(_EmissionMap1_TexelSize);
                kb += texKB(_EmissionMap2_TexelSize);
                kb += texKB(_EmissionMap3_TexelSize);
                kb += texKB(_EmissionMask_TexelSize);
                kb += texKB(_EmissionMask1_TexelSize);
                kb += texKB(_EmissionMask2_TexelSize);
                kb += texKB(_EmissionMask3_TexelSize);
                kb += texKB(_EmissionScrollingCurve_TexelSize);
                kb += texKB(_EmissionScrollingCurve1_TexelSize);
                kb += texKB(_EmissionScrollingCurve2_TexelSize);
                kb += texKB(_EmissionScrollingCurve3_TexelSize);
                return kb;
            }
            float texPoiRest()
            {
                float kb = 0;
                kb += texKB(_ALDecalColorMask_TexelSize);
                kb += texKB(_AlphaMask_TexelSize);
                kb += texKB(_AlphaTexture_TexelSize);
                kb += texKB(_AnisoColorMap_TexelSize);
                kb += texKB(_AnisoNoiseMap_TexelSize);
                kb += texKB(_BackFaceMask_TexelSize);
                kb += texKB(_BackFaceTexture_TexelSize);
                kb += texKB(_BacklightColorTex_TexelSize);
                kb += texKB(_BlueTexture_TexelSize);
                kb += texKB(_ClearCoatMaps_TexelSize);
                kb += texKB(_ClothDFG_TexelSize);
                kb += texKB(_ClothMetallicSmoothnessMap_TexelSize);
                kb += texKB(_CubeMapMask_TexelSize);
                kb += texKB(_DecalMask_TexelSize);
                kb += texKB(_DepthBulgeMask_TexelSize);
                kb += texKB(_DepthMask_TexelSize);
                kb += texKB(_DepthTexture_TexelSize);
                kb += texKB(_DetailMask_TexelSize);
                kb += texKB(_DissolveDetailNoise_TexelSize);
                kb += texKB(_DissolveEdgeGradient_TexelSize);
                kb += texKB(_DissolveMask_TexelSize);
                kb += texKB(_DissolveNoiseTexture_TexelSize);
                kb += texKB(_DissolveToTexture_TexelSize);
                kb += texKB(_DistortionFlowTexture_TexelSize);
                kb += texKB(_DistortionFlowTexture1_TexelSize);
                kb += texKB(_DistortionMask_TexelSize);
                kb += texKB(_FlipbookMask_TexelSize);
                kb += texKB(_GlitterColorMap_TexelSize);
                kb += texKB(_GlitterMask_TexelSize);
                kb += texKB(_GlitterTexture_TexelSize);
                kb += texKB(_GlobalMaskTexture0_TexelSize);
                kb += texKB(_GlobalMaskTexture1_TexelSize);
                kb += texKB(_GlobalMaskTexture2_TexelSize);
                kb += texKB(_GlobalMaskTexture3_TexelSize);
                kb += texKB(_GreenTexture_TexelSize);
                kb += texKB(_HeightMap_TexelSize);
                kb += texKB(_Heightmask_TexelSize);
                kb += texKB(_HighColorMask_TexelSize);
                kb += texKB(_LightingAOMaps_TexelSize);
                kb += texKB(_LightingDetailShadowMaps_TexelSize);
                kb += texKB(_LightingShadowMasks_TexelSize);
                kb += texKB(_MainColorAdjustTexture_TexelSize);
                kb += texKB(_MainGradationTex_TexelSize);
                kb += texKB(_Matcap_TexelSize);
                kb += texKB(_Matcap2_TexelSize);
                kb += texKB(_Matcap2Mask_TexelSize);
                kb += texKB(_Matcap3_TexelSize);
                kb += texKB(_Matcap3Mask_TexelSize);
                kb += texKB(_Matcap4_TexelSize);
                kb += texKB(_Matcap4Mask_TexelSize);
                kb += texKB(_MatcapMask_TexelSize);
                kb += texKB(_MirrorTexture_TexelSize);
                kb += texKB(_MochieMetallicMaps_TexelSize);
                kb += texKB(_MultilayerMathBlurMap_TexelSize);
                kb += texKB(_OutlineMask_TexelSize);
                kb += texKB(_OutlineTexture_TexelSize);
                kb += texKB(_PPMask_TexelSize);
                kb += texKB(_ParallaxInternalMap_TexelSize);
                kb += texKB(_ParallaxInternalMapMask_TexelSize);
                kb += texKB(_PathingColorMap_TexelSize);
                kb += texKB(_PathingMap_TexelSize);
                kb += texKB(_RGBAMetallicMaps_TexelSize);
                kb += texKB(_RGBASmoothnessMaps_TexelSize);
                kb += texKB(_RGBMask_TexelSize);
                kb += texKB(_RedTexture_TexelSize);
                kb += texKB(_Rim2ColorTex_TexelSize);
                kb += texKB(_Rim2LightMask_TexelSize);
                kb += texKB(_Rim2Mask_TexelSize);
                kb += texKB(_Rim2Tex_TexelSize);
                kb += texKB(_RimColorTex_TexelSize);
                kb += texKB(_RimEnviroMask_TexelSize);
                kb += texKB(_RimLightMask_TexelSize);
                kb += texKB(_RimMask_TexelSize);
                kb += texKB(_RimTex_TexelSize);
                kb += texKB(_SDFShadingTexture_TexelSize);
                kb += texKB(_SSSThicknessMap_TexelSize);
                kb += texKB(_ShadeMap_TexelSize);
                kb += texKB(_Shadow2ndColorTex_TexelSize);
                kb += texKB(_Shadow3rdColorTex_TexelSize);
                kb += texKB(_ShadowBorderMask_TexelSize);
                kb += texKB(_ShadowColorTex_TexelSize);
                kb += texKB(_SkinLUT_TexelSize);
                kb += texKB(_SkinThicknessMap_TexelSize);
                kb += texKB(_Tex_TexelSize);
                kb += texKB(_TextGlyphs_TexelSize);
                kb += texKB(_ToonRamp_TexelSize);
                kb += texKB(_VertexGlitchMap_TexelSize);
                kb += texKB(_VertexManipulationHeightMask_TexelSize);
                kb += texKB(_VideoGameboyRamp_TexelSize);
                kb += texKB(_VideoMaskTexture_TexelSize);
                kb += texKB(_VideoPixelTexture_TexelSize);
                kb += texKB(_VideoTex_TexelSize);
                kb += texKB(_VoronoiMask_TexelSize);
                kb += texKB(_VoronoiNoise_TexelSize);
                return kb;
            }
            float texStdColor()
            {
                float kb = 0;
                kb += texKB(_MainTex_TexelSize);
                kb += texKB(_DetailAlbedoMap_TexelSize);
                return kb;
            }
            float texStdNormal()
            {
                float kb = 0;
                kb += texKB(_BumpMap_TexelSize);
                kb += texKB(_DetailNormalMap_TexelSize);
                return kb;
            }
            float texStdEmission()
            {
                float kb = 0;
                kb += texKB(_EmissionMap_TexelSize);
                return kb;
            }
            float texStdRest()
            {
                float kb = 0;
                kb += texKB(_MetallicGlossMap_TexelSize);
                kb += texKB(_OcclusionMap_TexelSize);
                kb += texKB(_SpecGlossMap_TexelSize);
                kb += texKB(_ParallaxMap_TexelSize);
                kb += texKB(_DetailMask_TexelSize);
                return kb;
            }
            float texOtherColor()
            {
                float kb = 0;
                kb += texKB(_MainTex_TexelSize);
                return kb;
            }
            float texOtherNormal()
            {
                float kb = 0;
                kb += texKB(_BumpMap_TexelSize);
                return kb;
            }
            float texOtherEmission()
            {
                float kb = 0;
                kb += texKB(_EmissionMap_TexelSize);
                return kb;
            }
            float texOtherRest()
            {
                float kb = 0;
                return kb;
            }

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            // origin = translation of the object matrix: SkinnedMesh -> its root bone (usually Hips),
            // MeshRenderer -> its own transform. Assigning a whole renderer by its origin keeps all of
            // its triangles on the owner, even when hair/wings/skirt reach into a neighbour.
            struct v2g { float3 wpos : TEXCOORD0; float skip : TEXCOORD1; float3 origin : TEXCOORD2; };
            struct g2f { float4 pos : SV_POSITION; float value : TEXCOORD0; };

            // Unity draws particle systems (and trail/line renderers) with vertices already in
            // world space and an IDENTITY object matrix. Real meshes never have an exact identity
            // matrix in practice, so identity = particle. Verified in Unity for World/Local
            // simulation space and Billboard/Mesh render modes.
            float isIdentityMatrix()
            {
                float4x4 m = unity_ObjectToWorld;
                float d = abs(m[0][0] - 1) + abs(m[1][1] - 1) + abs(m[2][2] - 1)
                        + abs(m[0][1]) + abs(m[0][2]) + abs(m[1][0]) + abs(m[1][2]) + abs(m[2][0]) + abs(m[2][1])
                        + abs(m[0][3]) + abs(m[1][3]) + abs(m[2][3]);
                return d < 1e-5 ? 1.0 : 0.0;
            }

            v2g vert(appdata v)
            {
                v2g o;
                UNITY_SETUP_INSTANCE_ID(v);
            #if defined(UNITY_PARTICLE_INSTANCING_ENABLED)
                vertInstancingSetup();               // per-particle matrix
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.skip = 1.0;                        // instanced mesh particle
            #else
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.skip = isIdentityMatrix();         // CPU-built particles / trails use identity
            #endif
                o.origin = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                return o;
            }

            // distance from point to the vertical segment feet..feet+height
            float distToBody(float3 p, float3 feet, float height)
            {
                float t = clamp(p.y - feet.y, 0, height);
                return distance(p, feet + float3(0, t, 0));
            }

            void emit(inout PointStream<g2f> stream, float pixel, float value)
            {
                if (value == 0) return;
                g2f o;
                o.pos = float4(((pixel + 0.5) / _UdonPCWidth) * 2.0 - 1.0, 0.0, 0.5, 1.0);
                o.value = value;
                stream.Append(o);
            }

            [maxvertexcount(10)]
            void geomAdd(triangle v2g i[3], uint primitiveId : SV_PrimitiveID, inout PointStream<g2f> stream)
            {
                bool particle = i[0].skip > 0.5;
                // meshes: whole renderer goes to the player nearest its origin
                // particles: no meaningful origin -> use the triangle's own centre
                float3 c = particle ? (i[0].wpos + i[1].wpos + i[2].wpos) / 3.0 : i[0].origin;
                int count = (int)_UdonPCCount;
                int best = -1;
                float bestD = 1e9;
                for (int k = 0; k < MAX_PLAYERS; k++)
                {
                    if (k >= count) break;
                    float3 feet = float3(_UdonPCPlayers[k * 4], _UdonPCPlayers[k * 4 + 1], _UdonPCPlayers[k * 4 + 2]);
                    // negative height = player outside this scan's group: still used to claim its own
                    // triangles (so they are not given to a neighbour), but nothing is counted for it
                    float h = abs(_UdonPCPlayers[k * 4 + 3]);
                    float d = distToBody(c, feet, h);
                    // generous radius: wings, tails, long hair (scaled with avatar size)
                    if (d < max(0.75, h * 0.75) && d < bestD) { bestD = d; best = k; }
                }
                if (best < 0 || _UdonPCPlayers[best * 4 + 3] < 0) return;

                float b = best * STRIDE;
                if (particle)
                {
                    emit(stream, b + 1, 1.0);
                    return;
                }

                int fam = shaderFamily();
                emit(stream, b + 0, 1.0);            // mesh triangle
                emit(stream, b + 8 + fam, 1.0);      // ... by shader family

                // SV_PrimitiveID restarts at 0 for every draw call (= one material slot / submesh):
                // count the draw once and add that material's texture estimates once
                if (primitiveId == 0)
                {
                    float kc, kn, ke, ko;
                    if (fam == 0)      { kc = texLilColor();   kn = texLilNormal();   ke = texLilEmission();   ko = texLilRest(); }
                    else if (fam == 1) { kc = texPoiColor();   kn = texPoiNormal();   ke = texPoiEmission();   ko = texPoiRest(); }
                    else if (fam == 2) { kc = texStdColor();   kn = texStdNormal();   ke = texStdEmission();   ko = texStdRest(); }
                    else               { kc = texOtherColor(); kn = texOtherNormal(); ke = texOtherEmission(); ko = texOtherRest(); }
                    float total = kc + kn + ke + ko;
                    emit(stream, b + 2, 1.0);
                    emit(stream, b + 3, total);
                    emit(stream, b + 4, kc);
                    emit(stream, b + 5, kn);
                    emit(stream, b + 6, ke);
                    emit(stream, b + 7, ko);
                    emit(stream, b + 12 + fam, 1.0);
                    emit(stream, b + 16 + fam, total);
                }
            }

            void emitSlot(inout PointStream<g2f> stream, float slotPixel, float kb)
            {
                emit(stream, slotPixel, kb);
            }

            void slotsLil(inout PointStream<g2f> stream, float base)
            {
                emitSlot(stream, base + 1, texKB(_AlphaMask_TexelSize));
                emitSlot(stream, base + 5, texKB(_AnisotropyScaleMask_TexelSize));
                emitSlot(stream, base + 6, texKB(_AnisotropyShiftNoiseMask_TexelSize));
                emitSlot(stream, base + 7, texKB(_AnisotropyTangentMap_TexelSize));
                emitSlot(stream, base + 8, texKB(_AudioLinkLocalMap_TexelSize));
                emitSlot(stream, base + 9, texKB(_AudioLinkMask_TexelSize));
                emitSlot(stream, base + 12, texKB(_BacklightColorTex_TexelSize));
                emitSlot(stream, base + 14, texKB(_Bump2ndMap_TexelSize));
                emitSlot(stream, base + 15, texKB(_Bump2ndScaleMask_TexelSize));
                emitSlot(stream, base + 16, texKB(_BumpMap_TexelSize));
                emitSlot(stream, base + 35, texKB(_DissolveMask_TexelSize));
                emitSlot(stream, base + 36, texKB(_DissolveNoiseMask_TexelSize));
                emitSlot(stream, base + 42, texKB(_DitherTex_TexelSize));
                emitSlot(stream, base + 43, texKB(_Emission2ndBlendMask_TexelSize));
                emitSlot(stream, base + 44, texKB(_Emission2ndGradTex_TexelSize));
                emitSlot(stream, base + 45, texKB(_Emission2ndMap_TexelSize));
                emitSlot(stream, base + 46, texKB(_EmissionBlendMask_TexelSize));
                emitSlot(stream, base + 47, texKB(_EmissionGradTex_TexelSize));
                emitSlot(stream, base + 48, texKB(_EmissionMap_TexelSize));
                emitSlot(stream, base + 62, texKB(_GlitterColorTex_TexelSize));
                emitSlot(stream, base + 64, texKB(_GlitterShapeTex_TexelSize));
                emitSlot(stream, base + 77, texKB(_Main2ndBlendMask_TexelSize));
                emitSlot(stream, base + 78, texKB(_Main2ndDissolveMask_TexelSize));
                emitSlot(stream, base + 79, texKB(_Main2ndDissolveNoiseMask_TexelSize));
                emitSlot(stream, base + 80, texKB(_Main2ndTex_TexelSize));
                emitSlot(stream, base + 81, texKB(_Main3rdBlendMask_TexelSize));
                emitSlot(stream, base + 82, texKB(_Main3rdDissolveMask_TexelSize));
                emitSlot(stream, base + 83, texKB(_Main3rdDissolveNoiseMask_TexelSize));
                emitSlot(stream, base + 84, texKB(_Main3rdTex_TexelSize));
                emitSlot(stream, base + 85, texKB(_MainColorAdjustMask_TexelSize));
                emitSlot(stream, base + 87, texKB(_MainGradationTex_TexelSize));
                emitSlot(stream, base + 88, texKB(_MainTex_TexelSize));
                emitSlot(stream, base + 89, texKB(_MatCap2ndBlendMask_TexelSize));
                emitSlot(stream, base + 90, texKB(_MatCap2ndBumpMap_TexelSize));
                emitSlot(stream, base + 91, texKB(_MatCap2ndTex_TexelSize));
                emitSlot(stream, base + 92, texKB(_MatCapBlendMask_TexelSize));
                emitSlot(stream, base + 93, texKB(_MatCapBumpMap_TexelSize));
                emitSlot(stream, base + 94, texKB(_MatCapTex_TexelSize));
                emitSlot(stream, base + 107, texKB(_MetallicGlossMap_TexelSize));
                emitSlot(stream, base + 113, texKB(_OutlineTex_TexelSize));
                emitSlot(stream, base + 115, texKB(_OutlineVectorTex_TexelSize));
                emitSlot(stream, base + 116, texKB(_OutlineWidthMask_TexelSize));
                emitSlot(stream, base + 120, texKB(_ParallaxMap_TexelSize));
                emitSlot(stream, base + 126, texKB(_Ramp_TexelSize));
                emitSlot(stream, base + 128, texKB(_ReflectionColorTex_TexelSize));
                emitSlot(stream, base + 137, texKB(_RimColorTex_TexelSize));
                emitSlot(stream, base + 141, texKB(_RimShadeMask_TexelSize));
                emitSlot(stream, base + 146, texKB(_Shadow2ndColorTex_TexelSize));
                emitSlot(stream, base + 147, texKB(_Shadow3rdColorTex_TexelSize));
                emitSlot(stream, base + 148, texKB(_ShadowBlurMask_TexelSize));
                emitSlot(stream, base + 149, texKB(_ShadowBorderMask_TexelSize));
                emitSlot(stream, base + 150, texKB(_ShadowColorTex_TexelSize));
                emitSlot(stream, base + 151, texKB(_ShadowStrengthMask_TexelSize));
                emitSlot(stream, base + 154, texKB(_SmoothnessTex_TexelSize));
            }
            void slotsPoi(inout PointStream<g2f> stream, float base)
            {
                emitSlot(stream, base + 0, texKB(_ALDecalColorMask_TexelSize));
                emitSlot(stream, base + 1, texKB(_AlphaMask_TexelSize));
                emitSlot(stream, base + 2, texKB(_AlphaTexture_TexelSize));
                emitSlot(stream, base + 3, texKB(_AnisoColorMap_TexelSize));
                emitSlot(stream, base + 4, texKB(_AnisoNoiseMap_TexelSize));
                emitSlot(stream, base + 10, texKB(_BackFaceMask_TexelSize));
                emitSlot(stream, base + 11, texKB(_BackFaceTexture_TexelSize));
                emitSlot(stream, base + 12, texKB(_BacklightColorTex_TexelSize));
                emitSlot(stream, base + 13, texKB(_BlueTexture_TexelSize));
                emitSlot(stream, base + 16, texKB(_BumpMap_TexelSize));
                emitSlot(stream, base + 17, texKB(_ClearCoatMaps_TexelSize));
                emitSlot(stream, base + 18, texKB(_ClothDFG_TexelSize));
                emitSlot(stream, base + 19, texKB(_ClothMetallicSmoothnessMap_TexelSize));
                emitSlot(stream, base + 20, texKB(_CubeMapMask_TexelSize));
                emitSlot(stream, base + 21, texKB(_DecalMask_TexelSize));
                emitSlot(stream, base + 22, texKB(_DecalTexture_TexelSize));
                emitSlot(stream, base + 23, texKB(_DecalTexture1_TexelSize));
                emitSlot(stream, base + 24, texKB(_DecalTexture2_TexelSize));
                emitSlot(stream, base + 25, texKB(_DecalTexture3_TexelSize));
                emitSlot(stream, base + 26, texKB(_DepthBulgeMask_TexelSize));
                emitSlot(stream, base + 27, texKB(_DepthMask_TexelSize));
                emitSlot(stream, base + 28, texKB(_DepthTexture_TexelSize));
                emitSlot(stream, base + 30, texKB(_DetailMask_TexelSize));
                emitSlot(stream, base + 31, texKB(_DetailNormalMap_TexelSize));
                emitSlot(stream, base + 32, texKB(_DetailTex_TexelSize));
                emitSlot(stream, base + 33, texKB(_DissolveDetailNoise_TexelSize));
                emitSlot(stream, base + 34, texKB(_DissolveEdgeGradient_TexelSize));
                emitSlot(stream, base + 35, texKB(_DissolveMask_TexelSize));
                emitSlot(stream, base + 37, texKB(_DissolveNoiseTexture_TexelSize));
                emitSlot(stream, base + 38, texKB(_DissolveToTexture_TexelSize));
                emitSlot(stream, base + 39, texKB(_DistortionFlowTexture_TexelSize));
                emitSlot(stream, base + 40, texKB(_DistortionFlowTexture1_TexelSize));
                emitSlot(stream, base + 41, texKB(_DistortionMask_TexelSize));
                emitSlot(stream, base + 48, texKB(_EmissionMap_TexelSize));
                emitSlot(stream, base + 49, texKB(_EmissionMap1_TexelSize));
                emitSlot(stream, base + 50, texKB(_EmissionMap2_TexelSize));
                emitSlot(stream, base + 51, texKB(_EmissionMap3_TexelSize));
                emitSlot(stream, base + 52, texKB(_EmissionMask_TexelSize));
                emitSlot(stream, base + 53, texKB(_EmissionMask1_TexelSize));
                emitSlot(stream, base + 54, texKB(_EmissionMask2_TexelSize));
                emitSlot(stream, base + 55, texKB(_EmissionMask3_TexelSize));
                emitSlot(stream, base + 56, texKB(_EmissionScrollingCurve_TexelSize));
                emitSlot(stream, base + 57, texKB(_EmissionScrollingCurve1_TexelSize));
                emitSlot(stream, base + 58, texKB(_EmissionScrollingCurve2_TexelSize));
                emitSlot(stream, base + 59, texKB(_EmissionScrollingCurve3_TexelSize));
                emitSlot(stream, base + 60, texKB(_FlipbookMask_TexelSize));
                emitSlot(stream, base + 61, texKB(_GlitterColorMap_TexelSize));
                emitSlot(stream, base + 63, texKB(_GlitterMask_TexelSize));
                emitSlot(stream, base + 65, texKB(_GlitterTexture_TexelSize));
                emitSlot(stream, base + 66, texKB(_GlobalMaskTexture0_TexelSize));
                emitSlot(stream, base + 67, texKB(_GlobalMaskTexture1_TexelSize));
                emitSlot(stream, base + 68, texKB(_GlobalMaskTexture2_TexelSize));
                emitSlot(stream, base + 69, texKB(_GlobalMaskTexture3_TexelSize));
                emitSlot(stream, base + 70, texKB(_GreenTexture_TexelSize));
                emitSlot(stream, base + 71, texKB(_HeightMap_TexelSize));
                emitSlot(stream, base + 72, texKB(_Heightmask_TexelSize));
                emitSlot(stream, base + 73, texKB(_HighColorMask_TexelSize));
                emitSlot(stream, base + 74, texKB(_LightingAOMaps_TexelSize));
                emitSlot(stream, base + 75, texKB(_LightingDetailShadowMaps_TexelSize));
                emitSlot(stream, base + 76, texKB(_LightingShadowMasks_TexelSize));
                emitSlot(stream, base + 86, texKB(_MainColorAdjustTexture_TexelSize));
                emitSlot(stream, base + 87, texKB(_MainGradationTex_TexelSize));
                emitSlot(stream, base + 88, texKB(_MainTex_TexelSize));
                emitSlot(stream, base + 95, texKB(_Matcap_TexelSize));
                emitSlot(stream, base + 96, texKB(_Matcap0NormalMap_TexelSize));
                emitSlot(stream, base + 97, texKB(_Matcap1NormalMap_TexelSize));
                emitSlot(stream, base + 98, texKB(_Matcap2_TexelSize));
                emitSlot(stream, base + 99, texKB(_Matcap2Mask_TexelSize));
                emitSlot(stream, base + 100, texKB(_Matcap2NormalMap_TexelSize));
                emitSlot(stream, base + 101, texKB(_Matcap3_TexelSize));
                emitSlot(stream, base + 102, texKB(_Matcap3Mask_TexelSize));
                emitSlot(stream, base + 103, texKB(_Matcap3NormalMap_TexelSize));
                emitSlot(stream, base + 104, texKB(_Matcap4_TexelSize));
                emitSlot(stream, base + 105, texKB(_Matcap4Mask_TexelSize));
                emitSlot(stream, base + 106, texKB(_MatcapMask_TexelSize));
                emitSlot(stream, base + 108, texKB(_MirrorTexture_TexelSize));
                emitSlot(stream, base + 109, texKB(_MochieMetallicMaps_TexelSize));
                emitSlot(stream, base + 110, texKB(_MultilayerMathBlurMap_TexelSize));
                emitSlot(stream, base + 112, texKB(_OutlineMask_TexelSize));
                emitSlot(stream, base + 114, texKB(_OutlineTexture_TexelSize));
                emitSlot(stream, base + 117, texKB(_PPMask_TexelSize));
                emitSlot(stream, base + 118, texKB(_ParallaxInternalMap_TexelSize));
                emitSlot(stream, base + 119, texKB(_ParallaxInternalMapMask_TexelSize));
                emitSlot(stream, base + 121, texKB(_PathingColorMap_TexelSize));
                emitSlot(stream, base + 122, texKB(_PathingMap_TexelSize));
                emitSlot(stream, base + 123, texKB(_RGBAMetallicMaps_TexelSize));
                emitSlot(stream, base + 124, texKB(_RGBASmoothnessMaps_TexelSize));
                emitSlot(stream, base + 125, texKB(_RGBMask_TexelSize));
                emitSlot(stream, base + 127, texKB(_RedTexture_TexelSize));
                emitSlot(stream, base + 129, texKB(_RgbNormalA_TexelSize));
                emitSlot(stream, base + 130, texKB(_RgbNormalB_TexelSize));
                emitSlot(stream, base + 131, texKB(_RgbNormalG_TexelSize));
                emitSlot(stream, base + 132, texKB(_RgbNormalR_TexelSize));
                emitSlot(stream, base + 133, texKB(_Rim2ColorTex_TexelSize));
                emitSlot(stream, base + 134, texKB(_Rim2LightMask_TexelSize));
                emitSlot(stream, base + 135, texKB(_Rim2Mask_TexelSize));
                emitSlot(stream, base + 136, texKB(_Rim2Tex_TexelSize));
                emitSlot(stream, base + 137, texKB(_RimColorTex_TexelSize));
                emitSlot(stream, base + 138, texKB(_RimEnviroMask_TexelSize));
                emitSlot(stream, base + 139, texKB(_RimLightMask_TexelSize));
                emitSlot(stream, base + 140, texKB(_RimMask_TexelSize));
                emitSlot(stream, base + 142, texKB(_RimTex_TexelSize));
                emitSlot(stream, base + 143, texKB(_SDFShadingTexture_TexelSize));
                emitSlot(stream, base + 144, texKB(_SSSThicknessMap_TexelSize));
                emitSlot(stream, base + 145, texKB(_ShadeMap_TexelSize));
                emitSlot(stream, base + 146, texKB(_Shadow2ndColorTex_TexelSize));
                emitSlot(stream, base + 147, texKB(_Shadow3rdColorTex_TexelSize));
                emitSlot(stream, base + 149, texKB(_ShadowBorderMask_TexelSize));
                emitSlot(stream, base + 150, texKB(_ShadowColorTex_TexelSize));
                emitSlot(stream, base + 152, texKB(_SkinLUT_TexelSize));
                emitSlot(stream, base + 153, texKB(_SkinThicknessMap_TexelSize));
                emitSlot(stream, base + 156, texKB(_Tex_TexelSize));
                emitSlot(stream, base + 157, texKB(_TextGlyphs_TexelSize));
                emitSlot(stream, base + 158, texKB(_ToonRamp_TexelSize));
                emitSlot(stream, base + 159, texKB(_VertexGlitchMap_TexelSize));
                emitSlot(stream, base + 160, texKB(_VertexManipulationHeightMask_TexelSize));
                emitSlot(stream, base + 161, texKB(_VideoGameboyRamp_TexelSize));
                emitSlot(stream, base + 162, texKB(_VideoMaskTexture_TexelSize));
                emitSlot(stream, base + 163, texKB(_VideoPixelTexture_TexelSize));
                emitSlot(stream, base + 164, texKB(_VideoTex_TexelSize));
                emitSlot(stream, base + 165, texKB(_VoronoiMask_TexelSize));
                emitSlot(stream, base + 166, texKB(_VoronoiNoise_TexelSize));
            }
            void slotsStd(inout PointStream<g2f> stream, float base)
            {
                emitSlot(stream, base + 88, texKB(_MainTex_TexelSize));
                emitSlot(stream, base + 16, texKB(_BumpMap_TexelSize));
                emitSlot(stream, base + 48, texKB(_EmissionMap_TexelSize));
                emitSlot(stream, base + 107, texKB(_MetallicGlossMap_TexelSize));
                emitSlot(stream, base + 111, texKB(_OcclusionMap_TexelSize));
                emitSlot(stream, base + 155, texKB(_SpecGlossMap_TexelSize));
                emitSlot(stream, base + 120, texKB(_ParallaxMap_TexelSize));
                emitSlot(stream, base + 30, texKB(_DetailMask_TexelSize));
                emitSlot(stream, base + 29, texKB(_DetailAlbedoMap_TexelSize));
                emitSlot(stream, base + 31, texKB(_DetailNormalMap_TexelSize));
            }
            void slotsOther(inout PointStream<g2f> stream, float base)
            {
                emitSlot(stream, base + 88, texKB(_MainTex_TexelSize));
                emitSlot(stream, base + 16, texKB(_BumpMap_TexelSize));
                emitSlot(stream, base + 48, texKB(_EmissionMap_TexelSize));
            }

            // pass 2: per player, per texture slot -> keep the LARGEST texture (BlendOp Max)
            [maxvertexcount(124)]
            void geomMax(triangle v2g i[3], uint primitiveId : SV_PrimitiveID, inout PointStream<g2f> stream)
            {
                if (i[0].skip > 0.5 || primitiveId != 0) return;   // once per mesh draw call
                float3 c = i[0].origin;
                int count = (int)_UdonPCCount;
                int best = -1;
                float bestD = 1e9;
                for (int k = 0; k < MAX_PLAYERS; k++)
                {
                    if (k >= count) break;
                    float3 feet = float3(_UdonPCPlayers[k * 4], _UdonPCPlayers[k * 4 + 1], _UdonPCPlayers[k * 4 + 2]);
                    // negative height = player outside this scan's group: still used to claim its own
                    // triangles (so they are not given to a neighbour), but nothing is counted for it
                    float h = abs(_UdonPCPlayers[k * 4 + 3]);
                    float d = distToBody(c, feet, h);
                    if (d < max(0.75, h * 0.75) && d < bestD) { bestD = d; best = k; }
                }
                if (best < 0 || _UdonPCPlayers[best * 4 + 3] < 0) return;
                float base = UNIQUE_BASE + best * NSLOTS;
                int fam = shaderFamily();
                if (fam == 0) slotsLil(stream, base);
                else if (fam == 1) slotsPoi(stream, base);
                else if (fam == 2) slotsStd(stream, base);
                else slotsOther(stream, base);
            }

            float4 frag(g2f i) : SV_Target
            {
                return float4(i.value, 0, 0, 0);
            }
    ENDCG

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        // pass 2: largest texture per slot (max)
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One One
            BlendOp Max
            CGPROGRAM
            #pragma vertex vert
            #pragma geometry geomMax
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:vertInstancingSetup
            ENDCG
        }
    }
}
