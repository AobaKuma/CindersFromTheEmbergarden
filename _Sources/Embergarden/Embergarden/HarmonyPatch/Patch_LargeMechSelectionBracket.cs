using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class DefModExtension_SelectionBracket : DefModExtension
    {
        public Vector2 size = Vector2.one;
        public Vector2 sizeEastWest = Vector2.zero;
        public Vector2 sizeNorth = Vector2.zero;
        public Vector2 sizeSouth = Vector2.zero;
        public Vector2 offsetNorth = Vector2.zero;
        public Vector2 offsetSouth = Vector2.zero;
        public Vector2 offsetEast = Vector2.zero;
        public Vector2 offsetWest = Vector2.zero;
        public bool mirrorWestFromEast = true;
        public float bracketScale = 1f;
        public bool expandClickAndDragSelection = true;
        public float visualSize = 0f;
        public float visualOffsetZ = 0f;

        public bool IsValid => IsPositive(size) && IsFinite(size) && IsFinite(bracketScale) && bracketScale > 0f
            && IsFinite(sizeEastWest) && IsFinite(sizeNorth) && IsFinite(sizeSouth)
            && IsFinite(offsetNorth) && IsFinite(offsetSouth) && IsFinite(offsetEast) && IsFinite(offsetWest);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (!IsPositive(size) || !IsFinite(size)) yield return "选择框 size 的两项都必须为有限正数";
            if (!IsFinite(bracketScale) || bracketScale <= 0f) yield return "选择框 bracketScale 必须为有限正数";
            if (!IsFinite(sizeEastWest)) yield return "选择框 sizeEastWest 的两项都必须为有限数";
            if (!IsFinite(sizeNorth)) yield return "选择框 sizeNorth 的两项都必须为有限数";
            if (!IsFinite(sizeSouth)) yield return "选择框 sizeSouth 的两项都必须为有限数";
            if (!IsFinite(offsetNorth)) yield return "选择框 offsetNorth 的两项都必须为有限数";
            if (!IsFinite(offsetSouth)) yield return "选择框 offsetSouth 的两项都必须为有限数";
            if (!IsFinite(offsetEast)) yield return "选择框 offsetEast 的两项都必须为有限数";
            if (!IsFinite(offsetWest)) yield return "选择框 offsetWest 的两项都必须为有限数";
        }

        public Vector2 GetWorldSize(Rot4 rot)
        {
            Vector2 directionalSize = rot.AsInt switch
            {
                Rot4.NorthInt => sizeNorth,
                Rot4.SouthInt => sizeSouth,
                Rot4.EastInt or Rot4.WestInt => sizeEastWest,
                _ => Vector2.zero
            };
            return IsPositive(directionalSize) ? directionalSize : size;
        }

        public Vector3 GetCenterOffset(Rot4 rot)
        {
            Vector2 offset = rot.AsInt switch
            {
                Rot4.NorthInt => offsetNorth,
                Rot4.SouthInt => offsetSouth,
                Rot4.EastInt => offsetEast,
                Rot4.WestInt when mirrorWestFromEast && offsetWest.Equals(Vector2.zero) =>
                    new Vector2(-offsetEast.x, offsetEast.y),
                Rot4.WestInt => offsetWest,
                _ => Vector2.zero
            };
            return new Vector3(offset.x, 0f, offset.y);
        }

        private static bool IsPositive(Vector2 value) => value.x > 0f && value.y > 0f;

        private static bool IsFinite(Vector2 value) => IsFinite(value.x) && IsFinite(value.y);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    [HarmonyPatch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionBracketFor))]
    internal static class Patch_LargeMechSelectionBracket
    {
        private const float ZoomScaleStart = 0.84999996f;
        private const int CornerCount = 4;
        private const int DrawErrorKey = 718451001;
        private const int FieldErrorKey = 718451002;

        private static readonly Dictionary<ThingDef, DefModExtension_SelectionBracket> ExtensionsByDef =
            new Dictionary<ThingDef, DefModExtension_SelectionBracket>();

        private static bool Prefix(object obj, Material overrideMat)
        {
            if (obj is not Pawn pawn) return true;

            try
            {
                if (!TryGetBracket(pawn, out var extension, out Vector3 center)) return true;

                Dictionary<object, float> selectTimes = DrawerFields.SelectTimes?.Invoke();
                Material mat = DrawerFields.BracketMaterial?.Invoke();
                Vector3[] bracketLocs = DrawerFields.BracketLocations?.Invoke();
                if (selectTimes == null || mat == null || bracketLocs == null || bracketLocs.Length < CornerCount)
                    return true;

                Vector2 worldSize = extension.GetWorldSize(pawn.Rotation);
                float side = extension.visualSize > 0f ? extension.visualSize
                    : Mathf.Min(Mathf.Max(1f, (float)Math.Round(worldSize.x, MidpointRounding.AwayFromZero)), 3f);
                center.z = extension.visualOffsetZ == 0f ? center.z - (worldSize.y - side) * 0.5f
                    : pawn.DrawPos.z + extension.visualOffsetZ;
                float scale = GetHumanBracketScale();
                SelectionDrawerUtility.CalculateSelectionBracketPositionsWorld(bracketLocs, pawn, center,
                    new Vector2(side, side), selectTimes, new Vector2(scale, scale), 1f,
                    pawn.def.deselectedSelectionBracketFactor);
                DrawCorners(bracketLocs, overrideMat ?? mat, scale);
                return false;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[Embergarden 选择框] 绘制失败，回退原版。\n{ex}", DrawErrorKey);
                return true;
            }
        }

        internal static bool TryGetHitBounds(Pawn pawn, float sizeFactor, out Rect bounds)
        {
            bounds = default;
            if (!TryGetBracket(pawn, out var extension, out Vector3 center) || !extension.expandClickAndDragSelection)
                return false;

            Vector2 halfSize = extension.GetWorldSize(pawn.Rotation) * (sizeFactor * 0.5f);
            bounds = Rect.MinMaxRect(center.x - halfSize.x, center.z - halfSize.y,
                center.x + halfSize.x, center.z + halfSize.y);
            return true;
        }

        internal static bool BoundsIntersect(Rect a, Rect b) =>
            a.xMin <= b.xMax && a.xMax >= b.xMin && a.yMin <= b.yMax && a.yMax >= b.yMin;

        private static bool TryGetBracket(Pawn pawn, out DefModExtension_SelectionBracket extension, out Vector3 center)
        {
            center = default;
            extension = null;
            ThingDef def = pawn.def;
            if (def == null) return false;

            if (!ExtensionsByDef.TryGetValue(def, out extension))
            {
                extension = def.GetModExtension<DefModExtension_SelectionBracket>();
                ExtensionsByDef.Add(def, extension);
            }

            if (extension == null || !extension.IsValid || pawn.CustomRectForSelector.HasValue
                || pawn.SpawnedParentOrMe != pawn || pawn.DrawPosHeld is not Vector3 drawPos)
                return false;

            center = drawPos + extension.GetCenterOffset(pawn.Rotation);
            return true;
        }

        private static float GetHumanBracketScale()
        {
            CameraDriver cam = Find.CameraDriver;
            float maxZoom = cam.config.sizeRange.max;
            float zoomLerp = Mathf.Clamp01(Mathf.InverseLerp(maxZoom * ZoomScaleStart, maxZoom, cam.ZoomRootSize));
            return Mathf.Min(1f + zoomLerp / 2f, 2f);
        }

        private static void DrawCorners(Vector3[] corners, Material material, float scale)
        {
            var meshScale = new Vector3(scale, 1f, scale);
            for (int i = 0; i < CornerCount; i++)
            {
                Quaternion rotation = Quaternion.AngleAxis(-90f * i, Vector3.up);
                Matrix4x4 transform = Matrix4x4.TRS(corners[i], rotation, meshScale);
                Graphics.DrawMesh(MeshPool.plane10, transform, material, 0);
            }
        }

        private static class DrawerFields
        {
            internal static readonly AccessTools.FieldRef<Dictionary<object, float>> SelectTimes;
            internal static readonly AccessTools.FieldRef<Material> BracketMaterial;
            internal static readonly AccessTools.FieldRef<Vector3[]> BracketLocations;

            static DrawerFields()
            {
                try
                {
                    // 两版选择框静态字段
                    Type drawer = typeof(SelectionDrawer);
                    SelectTimes = AccessTools.StaticFieldRefAccess<Dictionary<object, float>>(
                        AccessTools.DeclaredField(drawer, "selectTimes"));
                    BracketMaterial = AccessTools.StaticFieldRefAccess<Material>(
                        AccessTools.DeclaredField(drawer, "SelectionBracketMat"));
                    BracketLocations = AccessTools.StaticFieldRefAccess<Vector3[]>(
                        AccessTools.DeclaredField(drawer, "bracketLocs"));
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce($"[Embergarden 选择框] 无法读取原版绘制字段。\n{ex}", FieldErrorKey);
                }
            }
        }
    }

    [HarmonyPatch(typeof(DragBox), nameof(DragBox.Contains), new[] { typeof(Thing) })]
    internal static class Patch_LargeMechDragBoxContains
    {
        private const int DragErrorKey = 718451003;

        private static void Postfix(DragBox __instance, Thing t, ref bool __result)
        {
            if (__result || t is not Pawn pawn || !pawn.Spawned) return;

            try
            {
                if (!Patch_LargeMechSelectionBracket.TryGetHitBounds(pawn, 1f, out Rect bounds)) return;

                Rect drag = Rect.MinMaxRect(__instance.LeftX, __instance.BotZ, __instance.RightX, __instance.TopZ);
                __result = Patch_LargeMechSelectionBracket.BoundsIntersect(bounds, drag);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[Embergarden 选择框] 拖框命中判定失败。\n{ex}", DragErrorKey);
            }
        }
    }

    [HarmonyPatch(typeof(ThingSelectionUtility), nameof(ThingSelectionUtility.MultiSelectableThingsInScreenRectDistinct))]
    internal static class Patch_LargeMechScreenRectSelection
    {
        private const int ScreenRectErrorKey = 718451004;

        private static void Postfix(Rect rect, ref IEnumerable<Thing> __result)
        {
            Map map = Find.CurrentMap;
            if (__result == null || map == null) return;

            try
            {
                Vector3 topLeft = UI.UIToMapPosition(new Vector2(rect.xMin, UI.screenHeight - rect.yMin));
                Vector3 bottomRight = UI.UIToMapPosition(new Vector2(rect.xMax, UI.screenHeight - rect.yMax));
                Rect drag = Rect.MinMaxRect(topLeft.x, bottomRight.z, bottomRight.x, topLeft.z);
                List<Pawn> extra = null;
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (pawn.Dead || !Patch_LargeMechSelectionBracket.TryGetHitBounds(pawn, 1f, out Rect bounds)
                        || !Patch_LargeMechSelectionBracket.BoundsIntersect(bounds, drag)
                        || pawn.def.neverMultiSelect || !ThingSelectionUtility.SelectableByMapClick(pawn)) continue;

                    (extra ??= new List<Pawn>()).Add(pawn);
                }
                if (extra != null) __result = AppendMissingPawns(__result, extra);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[Embergarden 选择框] 无法扩展拖框选中结果。\n{ex}", ScreenRectErrorKey);
            }
        }

        private static IEnumerable<Thing> AppendMissingPawns(IEnumerable<Thing> original, List<Pawn> extra)
        {
            var seen = new HashSet<Pawn>();
            foreach (Thing thing in original)
            {
                if (thing is Pawn pawn) seen.Add(pawn);
                yield return thing;
            }
            foreach (Pawn pawn in extra)
            {
                if (seen.Add(pawn)) yield return pawn;
            }
        }
    }

    [HarmonyPatch(typeof(GenUI), nameof(GenUI.ThingsUnderMouse))]
    internal static class Patch_LargeMechThingsUnderMouse
    {
        private const float ClickSizeFactor = 0.9f;
        private const int ClickErrorKey = 718451005;

        private static void Postfix(Vector3 clickPos, TargetingParameters clickParams, ITargetingSource source,
            List<Thing> __result)
        {
            if (__result == null || clickParams == null || !clickParams.canTargetPawns) return;
            Map map = Find.CurrentMap;
            if (map == null) return;

            try
            {
                var click = new Vector2(clickPos.x, clickPos.z);
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (pawn.Dead || !Patch_LargeMechSelectionBracket.TryGetHitBounds(pawn, ClickSizeFactor, out Rect bounds)
                        || !bounds.Contains(click) || __result.Contains(pawn) || pawn.IsHiddenFromPlayer()
                        || !clickParams.CanTarget(pawn, source)) continue;

                    __result.Add(pawn);
                }
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[Embergarden 选择框] 无法扩展点选命中结果。\n{ex}", ClickErrorKey);
            }
        }
    }
}
