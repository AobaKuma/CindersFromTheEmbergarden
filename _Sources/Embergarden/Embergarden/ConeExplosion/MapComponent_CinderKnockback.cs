using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CinderKnockbackAnimation : IExposable
    {
        public Pawn pawn;
        public Vector3 initialOffset;
        public int startTick;
        public int durationTicks = 14;

        public Vector3 OffsetAt(int tick)
        {
            float remaining = 1f - Mathf.Clamp01((float)(tick - startTick) / durationTicks);
            return initialOffset * (remaining * remaining * remaining);
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref initialOffset, "initialOffset");
            Scribe_Values.Look(ref startTick, "startTick");
            Scribe_Values.Look(ref durationTicks, "durationTicks", 14);
        }
    }

    public class MapComponent_CinderKnockback : MapComponent
    {
        private List<CinderKnockbackAnimation> animations = new List<CinderKnockbackAnimation>();

        public MapComponent_CinderKnockback(Map map) : base(map) { }

        public void Start(Pawn pawn, Vector3 visualStart)
        {
            animations.RemoveAll(animation => animation.pawn == pawn);
            animations.Add(new CinderKnockbackAnimation
            {
                pawn = pawn,
                initialOffset = (visualStart - pawn.Position.ToVector3Shifted()).Yto0(),
                startTick = Find.TickManager.TicksGame
            });
        }

        public Vector3 OffsetFor(Pawn pawn)
        {
            for (int i = 0; i < animations.Count; i++)
            {
                CinderKnockbackAnimation animation = animations[i];
                if (animation.pawn == pawn)
                    return animation.OffsetAt(Find.TickManager.TicksGame);
            }
            return Vector3.zero;
        }

        public override void MapComponentTick()
        {
            for (int i = animations.Count - 1; i >= 0; i--)
            {
                CinderKnockbackAnimation animation = animations[i];
                if (animation.pawn == null || !animation.pawn.Spawned || animation.pawn.Map != map
                    || Find.TickManager.TicksGame >= animation.startTick + animation.durationTicks)
                    animations.RemoveAt(i);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref animations, "cinderKnockbackAnimations", LookMode.Deep);
            if (animations == null) animations = new List<CinderKnockbackAnimation>();
        }
    }

    // Only drawing is interpolated. Never despawn a victim into a PawnFlyer: they must remain
    // eligible for the native explosion damage and subsequent salvo stages throughout the slide.
    [HarmonyPatch(typeof(Pawn_DrawTracker), "DrawPos", MethodType.Getter)]
    public static class Patch_CinderKnockbackDrawPos
    {
        public static void Postfix(Pawn ___pawn, ref Vector3 __result)
        {
            if (___pawn.Spawned)
                __result += ___pawn.Map.GetComponent<MapComponent_CinderKnockback>().OffsetFor(___pawn);
        }
    }
}