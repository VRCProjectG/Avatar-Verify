// Prototype only: caller supplies the inverse world-space HUD anchor matrix.
// Unity camera space looks down -Z; the anchor uses Unity transform +Z forward.
float4x4 _Udon_AVAnchorWorldToLocal;
float4 AvatarVerifyAnchorClip(float4 objectVertex) {
    float4 world = mul(unity_ObjectToWorld, objectVertex);
    float4 anchor = mul(_Udon_AVAnchorWorldToLocal, world);
    anchor.z = -anchor.z;
    return mul(UNITY_MATRIX_P, anchor);
}
