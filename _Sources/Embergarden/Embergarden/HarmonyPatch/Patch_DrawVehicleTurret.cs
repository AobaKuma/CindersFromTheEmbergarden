using Verse;
using UnityEngine;
using HarmonyLib;

namespace Embergarden
{
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras))]
    internal static class Patch_DrawVehicleTurret
    {
        [HarmonyPriority(600)]
        public static bool Prefix(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
        {
            if (pawn == null) return true;

            CompVehicleWeapon compWeapon;
            if (pawn.Spawned)
            {
                var vehicles = CompVehicleWeapon.cachedVehicldesPawns;
                if (vehicles.Count == 0 || !vehicles.TryGetValue(pawn, out compWeapon) || compWeapon == null)
                    return true;
            }
            else
            {
                compWeapon = pawn.TryGetComp<CompVehicleWeapon>();
                if (compWeapon == null) return true;
            }

            Thing equipment = pawn.equipment?.Primary;
            if (equipment != null)
                DrawTuret(pawn, compWeapon, equipment, drawPos, facing);
            return false;
        }
        public static void DrawTuret(Pawn pawn, CompVehicleWeapon compWeapon, Thing equipment, Vector3 drawPos, Rot4 facing)
        {
            DrawData drawData = compWeapon.GetDrawData(equipment);
            Vector3 drawSize = compWeapon.GetDrawSize(equipment);
            DrawWeapon(equipment, GetDrawLocation(drawPos, facing, drawData), compWeapon.CurrentAngle, new Vector2(drawSize.x, drawSize.y));
        }

        internal static Vector3 GetDrawLocation(Vector3 drawPos, Rot4 facing, DrawData drawData)
        {
            Vector3 drawLoc = drawPos + (drawData?.OffsetForRot(facing) ?? Vector3.zero);
            drawLoc.y += Altitudes.AltInc * (drawData?.LayerForRot(facing, 1) ?? 1);
            return drawLoc;
        }

        internal static void DrawWeapon(Thing equipment, Vector3 drawLoc, float aimAngle, Vector2 drawSize)
        {
            float angle = (aimAngle - 90f + equipment.def.equippedAngleOffset) % 360f;
            Matrix4x4 matrix = Matrix4x4.TRS(drawLoc, Quaternion.AngleAxis(angle, Vector3.up), new Vector3(drawSize.x, 1f, drawSize.y));
            var mat = (!(equipment.Graphic is Graphic_StackCount graphic_StackCount)) ?
                equipment.Graphic.MatSingle :
                graphic_StackCount.SubGraphicForStackCount(1, equipment.def).MatSingle;

            Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0);
        }
    }
}
