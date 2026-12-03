// =============================================================================
// BodyStatusCF.hlsl — Custom Function для Shader Graph «SH_Body_Status».
//
// Как подключить (подробно — README.md §1.3):
//   Custom Function Node → Type: File → Source: BodyStatusCF
//   Function Name: BodyStatusMasks (суффикс _float добавит сам Shader Graph —
//   в файле функция ОБЯЗАНА называться с суффиксом точности, см. ниже).
// Входы ноды (создать в том же порядке, имена и типы — дословно):
//   ObjPos    Vector3   — Position Node, Space: Object
//   ObjNormal Vector3   — Normal Vector Node, Space: Object
//   HNorm     Float     — saturate(Position.y / _BodyHeight), собирается нодами
//   Frost     Float     — свойство графа _Frost
//   FrostSeed Float     — свойство графа _FrostSeed (дёргает C# через MPB)
//   Poison    Float     — свойство графа _Poison
//   Char      Float     — свойство графа _Char
//   Dissolve  Float     — свойство графа _Dissolve
// Выходы ноды:
//   FrostMask, PoisonMask, CharMask, DissolveClip, DissolveEdge (все Float)
// =============================================================================

#include "BodyStatusCommon.hlsl"

void BodyStatusMasks_float(
    float3 ObjPos, float3 ObjNormal, float HNorm,
    float Frost, float FrostSeed, float Poison, float Char, float Dissolve,
    out float FrostMask, out float PoisonMask, out float CharMask,
    out float DissolveClip, out float DissolveEdge)
{
    BSC_StatusMasks(ObjPos, ObjNormal, HNorm, Frost, FrostSeed, Poison, Char, Dissolve,
                    FrostMask, PoisonMask, CharMask, DissolveClip, DissolveEdge);
}

// Половинная точность — для мобильных тел толпы граф компилируется в half-вариант.
void BodyStatusMasks_half(
    half3 ObjPos, half3 ObjNormal, half HNorm,
    half Frost, half FrostSeed, half Poison, half Char, half Dissolve,
    out half FrostMask, out half PoisonMask, out half CharMask,
    out half DissolveClip, out half DissolveEdge)
{
    float fm, pm, cm, dc, de;
    BSC_StatusMasks((float3)ObjPos, (float3)ObjNormal, (float)HNorm,
                    (float)Frost, (float)FrostSeed, (float)Poison, (float)Char, (float)Dissolve,
                    fm, pm, cm, dc, de);
    FrostMask = (half)fm; PoisonMask = (half)pm; CharMask = (half)cm;
    DissolveClip = (half)dc; DissolveEdge = (half)de;
}
