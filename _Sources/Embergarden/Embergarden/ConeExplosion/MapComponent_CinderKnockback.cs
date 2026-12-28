using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;
using Verse.Profile;

namespace Embergarden
{
    public class CinderKnockbackAnimation : IExposable
    {
        internal const int DefaultDurationTicks = 14;
        public Pawn pawn;
        public Vector3 initialOffset;
        public int startTick;
        public int durationTicks = DefaultDurationTicks;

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
            Scribe_Values.Look(ref durationTicks, "durationTicks", DefaultDurationTicks);
        }
    }

    public class MapComponent_CinderKnockback : MapComponent, IDisposable
    {
        private static int activeAnimationCount;
        private static int staticSessionVersion;
        private static Map cachedMap;
        private static MapComponent_CinderKnockback cachedComponent;

        private List<CinderKnockbackAnimation> animations = new List<CinderKnockbackAnimation>();
        private int registeredSessionVersion = staticSessionVersion;
        private int countedAnimations;
        private bool stateReleased;

        public MapComponent_CinderKnockback(Map map) : base(map) { }

        internal static int ActiveAnimationCount => activeAnimationCount;
        internal bool HasActiveAnimations => animations.Count > 0;

        private static bool IsMapLive(Map map)
        {
            if (map == null || map.components == null) return false;
#if RW_1_7
            return !map.Disposed;
#else
            return true;
#endif
        }

        internal static MapComponent_CinderKnockback GetFor(Map map)
        {
            if (!IsMapLive(map)) return null;
            if (ReferenceEquals(cachedMap, map)) return cachedComponent;

            var component = map.GetComponent<MapComponent_CinderKnockback>();
            if (component == null || component.stateReleased) return null;

            cachedMap = map;
            cachedComponent = component;
            return component;
        }

        internal static void ResetStaticCaches()
        {
            staticSessionVersion++;
            activeAnimationCount = 0;
            cachedMap = null;
            cachedComponent = null;

            var maps = Current.Game?.Maps;
            if (maps == null) return;

            foreach (Map map in maps)
            {
                if (IsMapLive(map))
                    map.GetComponent<MapComponent_CinderKnockback>()?.SyncInstanceCount();
            }
        }

        private void SyncInstanceCount()
        {
            if (stateReleased) return;
            if (registeredSessionVersion != staticSessionVersion)
            {
                registeredSessionVersion = staticSessionVersion;
                countedAnimations = 0;
            }

            int delta = animations.Count - countedAnimations;
            if (delta == 0) return;

            activeAnimationCount += delta;
            countedAnimations = animations.Count;
        }

        public void Start(Pawn pawn, Vector3 visualStart)
        {
            if (stateReleased || pawn == null) return;

            Vector3 initialOffset = (visualStart - pawn.Position.ToVector3Shifted()).Yto0();
            int startTick = Find.TickManager.TicksGame;
            for (int i = 0; i < animations.Count; i++)
            {
                CinderKnockbackAnimation animation = animations[i];
                if (animation.pawn != pawn) continue;

                animation.initialOffset = initialOffset;
                animation.startTick = startTick;
                animation.durationTicks = CinderKnockbackAnimation.DefaultDurationTicks;
                SyncInstanceCount();
                return;
            }

            animations.Add(new CinderKnockbackAnimation
            {
                pawn = pawn,
                initialOffset = initialOffset,
                startTick = startTick
            });
            SyncInstanceCount();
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
            if (animations.Count == 0) return;

            int previousCount = animations.Count;
            int tick = Find.TickManager.TicksGame;
            for (int i = previousCount - 1; i >= 0; i--)
            {
                CinderKnockbackAnimation animation = animations[i];
                Pawn pawn = animation.pawn;
                if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map != map
                    || tick >= animation.startTick + animation.durationTicks)
                    animations.RemoveAt(i);
            }
            if (animations.Count != previousCount) SyncInstanceCount();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref animations, "cinderKnockbackAnimations", LookMode.Deep);
            if (animations == null) animations = new List<CinderKnockbackAnimation>();
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;

            animations.RemoveAll(animation => animation == null);
            SyncInstanceCount();
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            SyncInstanceCount();
        }

        public override void MapRemoved()
        {
            ReleaseMapState();
            base.MapRemoved();
        }

        public void Dispose() => ReleaseMapState();

        private void ReleaseMapState()
        {
            if (stateReleased) return;
            stateReleased = true;

            if (registeredSessionVersion == staticSessionVersion && countedAnimations != 0)
                activeAnimationCount -= countedAnimations;
            countedAnimations = 0;
            animations.Clear();

            if (!ReferenceEquals(cachedMap, map)) return;
            cachedMap = null;
            cachedComponent = null;
        }
    }

    // Only drawing is interpolated. Never despawn a victim into a PawnFlyer: they must remain
    // eligible for the native explosion damage and subsequent salvo stages throughout the slide.
    [HarmonyPatch(typeof(Pawn_DrawTracker), "DrawPos", MethodType.Getter)]
    public static class Patch_CinderKnockbackDrawPos
    {
        public static void Postfix(Pawn ___pawn, ref Vector3 __result)
        {
            if (MapComponent_CinderKnockback.ActiveAnimationCount <= 0 || ___pawn == null || !___pawn.Spawned) return;

            var component = MapComponent_CinderKnockback.GetFor(___pawn.Map);
            if (component != null && component.HasActiveAnimations)
                __result += component.OffsetFor(___pawn);
        }
    }

    [HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
    internal static class Patch_CinderKnockbackClearWorld
    {
        private static void Postfix() => MapComponent_CinderKnockback.ResetStaticCaches();
    }

    [HarmonyPatch(typeof(Game), nameof(Game.ClearCaches))]
    internal static class Patch_CinderKnockbackClearCaches
    {
        private static void Postfix() => MapComponent_CinderKnockback.ResetStaticCaches();
    }
}
