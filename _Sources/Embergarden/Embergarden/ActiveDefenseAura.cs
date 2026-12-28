using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public interface IActiveDefenseAuraHost
    {
        bool CanProjectAura { get; }
        float ActiveModeThreshold { get; }
        float ActiveModeAuraRadius { get; }
        HediffDef ActiveModeAuraHediff { get; }
        Color ActiveModeAuraColor { get; }
        bool CanInterceptFor(Pawn target, in DamageInfo dinfo, float threshold, out bool areaDamage,
            float? amountOverride = null);
        bool ExecuteIntercept(Pawn target, in DamageInfo dinfo, bool areaDamage);
        void OnPrunedFromAura(Map map);
        void OnAuraMapReleased(MapComponent_ActiveDefenseAura auraMap);
    }

    public class MapComponent_ActiveDefenseAura : MapComponent, IDisposable
    {
        internal const int SyncIntervalTicks = 15;

        private static int globalActiveHostCount;
        private static int globalApsCarrierCount;
        private static int staticSessionVersion;
        private static Map cachedMap;
        private static MapComponent_ActiveDefenseAura cachedAuraMap;

        private readonly Dictionary<Thing, IActiveDefenseAuraHost> activeHosts =
            new Dictionary<Thing, IActiveDefenseAuraHost>();
        private readonly Dictionary<Pawn, HediffComp_ActiveDefenseSystem> allApsPawns =
            new Dictionary<Pawn, HediffComp_ActiveDefenseSystem>();
        private readonly Dictionary<Pawn, float> coveredAllyThresholds = new Dictionary<Pawn, float>();
        private readonly HashSet<Pawn> trackedBuffedPawns = new HashSet<Pawn>();
        private readonly List<Pawn> pendingRemoval = new List<Pawn>();
        private readonly List<Thing> pendingHostRemoval = new List<Thing>();
        private int registeredSessionVersion = staticSessionVersion;
        private bool stateReleased;
        private bool allyBuffsDirty;
        private bool initialized;
#if RW_1_7
        private readonly Dictionary<Thing, AuraDrawCache> drawCaches = new Dictionary<Thing, AuraDrawCache>();
        private Matrix4x4[] matrixBatch;
#endif

        public MapComponent_ActiveDefenseAura(Map map) : base(map)
        {
        }

        internal static int GlobalActiveHostCount => globalActiveHostCount;
        internal static int GlobalApsCarrierCount => globalApsCarrierCount;
        internal bool HasActiveHosts => activeHosts.Count > 0;
        internal bool HasTrackedBuffs => trackedBuffedPawns.Count > 0;
        internal bool IsLive => !stateReleased && IsMapLive(map);

        private static bool IsMapLive(Map map)
        {
            if (map == null || map.components == null)
            {
                return false;
            }
#if RW_1_7
            return !map.Disposed;
#else
            return true;
#endif
        }

        internal static MapComponent_ActiveDefenseAura GetFor(Map map)
        {
            if (!IsMapLive(map))
            {
                return null;
            }
            if (ReferenceEquals(cachedMap, map))
            {
                return cachedAuraMap;
            }

            var component = map.GetComponent<MapComponent_ActiveDefenseAura>();
            if (component == null || component.stateReleased)
            {
                return null;
            }

            cachedMap = map;
            cachedAuraMap = component;
            return component;
        }

        internal static void ResetStaticCaches()
        {
            staticSessionVersion++;
            globalActiveHostCount = 0;
            globalApsCarrierCount = 0;
            cachedMap = null;
            cachedAuraMap = null;

            var maps = Current.Game?.Maps;
            if (maps == null)
            {
                return;
            }

            foreach (Map map in maps)
            {
                if (IsMapLive(map))
                {
                    map.GetComponent<MapComponent_ActiveDefenseAura>()?.ResyncStaticCounters();
                }
            }
        }

        private void ResyncStaticCounters()
        {
            if (registeredSessionVersion == staticSessionVersion || !IsLive)
            {
                return;
            }

            registeredSessionVersion = staticSessionVersion;
            globalActiveHostCount += activeHosts.Count;
            globalApsCarrierCount += allApsPawns.Count;
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                ActiveDefenseAuraUtility.FindApsComp(pawn)?.UpdateAuraRegistration();
                if (ActiveDefenseAuraUtility.HasAuraBuff(pawn))
                {
                    trackedBuffedPawns.Add(pawn);
                }
            }
            foreach (Thing thing in map.listerThings.AllThings)
            {
                thing.TryGetComp<CompActiveDefenseDevice>()?.UpdateAuraRegistration();
            }
            initialized = true;
            SyncAllyBuffs();
        }

        public override void MapRemoved()
        {
            ReleaseMapState();
            base.MapRemoved();
        }

        public void Dispose() => ReleaseMapState();

        private void ReleaseMapState()
        {
            if (stateReleased)
            {
                return;
            }

            stateReleased = true;
            AdjustGlobalCounts(-activeHosts.Count, -allApsPawns.Count);
            foreach (var comp in allApsPawns.Values)
            {
                comp.OnAuraMapReleased(this);
            }
            foreach (var host in activeHosts.Values)
            {
                host.OnAuraMapReleased(this);
            }
            activeHosts.Clear();
            allApsPawns.Clear();
            coveredAllyThresholds.Clear();
            trackedBuffedPawns.Clear();
            pendingRemoval.Clear();
#if RW_1_7
            drawCaches.Clear();
            matrixBatch = null;
#endif
            if (ReferenceEquals(cachedMap, map))
            {
                cachedMap = null;
                cachedAuraMap = null;
            }
        }

        internal HediffComp_ActiveDefenseSystem TryGetApsComp(Pawn pawn)
        {
            if (activeHosts.TryGetValue(pawn, out var active) &&
                active is HediffComp_ActiveDefenseSystem activeComp)
            {
                return activeComp;
            }
            if (allApsPawns.TryGetValue(pawn, out var comp))
            {
                return comp;
            }
            return null;
        }

        internal bool HasSelfActiveDefenseMode(Pawn pawn) => TryGetApsComp(pawn)?.IsActiveModeOn == true;

        internal void RegisterAps(Pawn pawn, HediffComp_ActiveDefenseSystem comp)
        {
            ResyncStaticCounters();
            if (!allApsPawns.TryGetValue(pawn, out var registered))
            {
                AdjustGlobalCounts(0, 1);
            }
            if (registered != comp)
            {
                allApsPawns[pawn] = comp;
            }
        }

        internal void UnregisterAps(Pawn pawn, HediffComp_ActiveDefenseSystem comp)
        {
            if (allApsPawns.TryGetValue(pawn, out var registered) && registered == comp)
            {
                allApsPawns.Remove(pawn);
                AdjustGlobalCounts(0, -1);
            }
            if (activeHosts.TryGetValue(pawn, out var active) && ReferenceEquals(active, comp))
            {
                RemoveActiveHost(pawn);
                SyncAllyBuffs();
            }
        }

        internal void UpdateHostProjection(Thing host, IActiveDefenseAuraHost comp, bool projecting,
            bool syncImmediately)
        {
            if (projecting)
            {
                AddActiveHost(host, comp);
            }
            else
            {
                RemoveActiveHost(host);
            }

            allyBuffsDirty = true;
            if (syncImmediately)
            {
                SyncAllyBuffs();
            }
        }

        private void AddActiveHost(Thing host, IActiveDefenseAuraHost comp)
        {
            ResyncStaticCounters();
            if (!activeHosts.TryGetValue(host, out var registered))
            {
                AdjustGlobalCounts(1, 0);
            }
            if (!ReferenceEquals(registered, comp))
            {
                activeHosts[host] = comp;
            }
        }

        private void RemoveActiveHost(Thing host)
        {
            if (!activeHosts.Remove(host))
            {
                return;
            }
            AdjustGlobalCounts(-1, 0);
#if RW_1_7
            drawCaches.Remove(host);
#endif
        }

        private void AdjustGlobalCounts(int activeHostDelta, int apsCarrierDelta)
        {
            if (registeredSessionVersion == staticSessionVersion)
            {
                globalActiveHostCount += activeHostDelta;
                globalApsCarrierCount += apsCarrierDelta;
            }
        }

        public override void MapComponentTick()
        {
            if (!IsLive || (!allyBuffsDirty && activeHosts.Count == 0 && trackedBuffedPawns.Count == 0) ||
                (!allyBuffsDirty && Find.TickManager.TicksGame % SyncIntervalTicks != 0))
            {
                return;
            }

            PruneInactiveHosts();
            SyncAllyBuffs();
        }

        private void PruneInactiveHosts()
        {
            pendingHostRemoval.Clear();
            foreach (var entry in activeHosts)
            {
                if (!IsActiveOnMap(entry.Key, entry.Value))
                {
                    pendingHostRemoval.Add(entry.Key);
                }
            }

            foreach (Thing host in pendingHostRemoval)
            {
                if (activeHosts.TryGetValue(host, out var comp))
                {
                    comp.OnPrunedFromAura(map);
                }
                RemoveActiveHost(host);
            }
            pendingHostRemoval.Clear();
        }

        private void SyncAllyBuffs()
        {
            if (!initialized || !IsLive)
            {
                return;
            }

            allyBuffsDirty = false;
            coveredAllyThresholds.Clear();
            foreach (var entry in activeHosts)
            {
                if (IsActiveOnMap(entry.Key, entry.Value) && entry.Value.ActiveModeAuraHediff != null)
                {
                    ApplyAllyBuffs(entry.Key, entry.Value);
                }
            }
            RemoveUncoveredBuffs();
        }

        private void ApplyAllyBuffs(Thing host, IActiveDefenseAuraHost comp)
        {
            if (host.Faction == null)
            {
                return;
            }

            HediffDef buffDef = comp.ActiveModeAuraHediff;
            float threshold = comp.ActiveModeThreshold;
            foreach (Pawn ally in map.mapPawns.SpawnedPawnsInFaction(host.Faction))
            {
                HediffSet hediffSet = ally.health?.hediffSet;
                if (ReferenceEquals(ally, host) || ally.Map != map || !ally.Spawned || ally.Dead || hediffSet == null ||
                    !ally.Position.InHorDistOf(host.Position, comp.ActiveModeAuraRadius) ||
                    HasSelfActiveDefenseMode(ally))
                {
                    continue;
                }

                coveredAllyThresholds[ally] = coveredAllyThresholds.TryGetValue(ally, out float previous)
                    ? Mathf.Min(previous, threshold)
                    : threshold;
                if (trackedBuffedPawns.Contains(ally))
                {
                    continue;
                }
                if (!hediffSet.HasHediff(buffDef))
                {
                    ally.health.AddHediff(buffDef);
                }
                trackedBuffedPawns.Add(ally);
            }
        }

        private void RemoveUncoveredBuffs()
        {
            pendingRemoval.Clear();
            foreach (Pawn pawn in trackedBuffedPawns)
            {
                if (!coveredAllyThresholds.ContainsKey(pawn))
                {
                    pendingRemoval.Add(pawn);
                }
            }

            foreach (Pawn pawn in pendingRemoval)
            {
                trackedBuffedPawns.Remove(pawn);
                ActiveDefenseAuraUtility.RemoveAuraBuffs(pawn);
            }
            pendingRemoval.Clear();
        }

        public override void MapComponentUpdate()
        {
            if (activeHosts.Count == 0 || !WorldRendererUtility.DrawingMap || Find.CurrentMap != map || !IsLive)
            {
                return;
            }

#if RW_1_7
            CellRect viewRect = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
#endif
            foreach (var entry in activeHosts)
            {
                if (!IsActiveOnMap(entry.Key, entry.Value))
                {
                    allyBuffsDirty = true;
                    continue;
                }

                if (entry.Key.Position.Fogged(map) || entry.Value.ActiveModeAuraColor.a <= 0f)
                {
                    continue;
                }
#if RW_1_7
                DrawAura(entry.Key, entry.Value, viewRect);
#else
                GenDraw.DrawRadiusRing(entry.Key.Position, entry.Value.ActiveModeAuraRadius, entry.Value.ActiveModeAuraColor);
#endif
            }
        }

        internal bool TryAbsorbForAlly(Pawn victim, in DamageInfo dinfo, float? amountOverride = null)
        {
            IActiveDefenseAuraHost bestComp = null;
            float bestThreshold = float.PositiveInfinity;
            int bestDistanceSquared = int.MaxValue;
            bool bestAreaDamage = false;
            foreach (var entry in activeHosts)
            {
                var comp = entry.Value;
                float threshold = comp.ActiveModeThreshold;
                float thresholdAmount = amountOverride ??
                    ActiveDefenseProjectileContext.GetThresholdAmount(victim, in dinfo);
                if (thresholdAmount < threshold || !CoversAlly(entry.Key, comp, victim, out int distanceSquared) ||
                    (bestComp != null && (threshold > bestThreshold ||
                        (threshold == bestThreshold && distanceSquared >= bestDistanceSquared))) ||
                    !comp.CanInterceptFor(victim, in dinfo, threshold, out bool areaDamage, amountOverride))
                {
                    continue;
                }

                bestComp = comp;
                bestThreshold = threshold;
                bestDistanceSquared = distanceSquared;
                bestAreaDamage = areaDamage;
            }

            return bestComp != null && bestComp.ExecuteIntercept(victim, in dinfo, bestAreaDamage);
        }

        internal bool IsAllyCoveredByAura(Pawn pawn) =>
            coveredAllyThresholds.ContainsKey(pawn) && !HasSelfActiveDefenseMode(pawn);

        internal bool TryGetCoveringActiveThreshold(Pawn pawn, out float threshold)
        {
            threshold = default;
            return coveredAllyThresholds.TryGetValue(pawn, out threshold) && !HasSelfActiveDefenseMode(pawn);
        }

        internal void NotifyAuraBuffRemoved(Pawn pawn)
        {
            if (trackedBuffedPawns.Remove(pawn))
            {
                allyBuffsDirty = true;
            }
        }

        private bool CoversAlly(Thing host, IActiveDefenseAuraHost comp, Pawn victim, out int distanceSquared)
        {
            distanceSquared = 0;
            if (ReferenceEquals(host, victim) || victim.Map != map || host.Faction != victim.Faction)
            {
                return false;
            }

            distanceSquared = (victim.Position - host.Position).LengthHorizontalSquared;
            float radius = comp.ActiveModeAuraRadius;
            return distanceSquared <= radius * radius && IsActiveOnMap(host, comp);
        }

        private bool IsActiveOnMap(Thing host, IActiveDefenseAuraHost comp)
        {
            return host.Map == map && host.Spawned && !host.Destroyed && comp.CanProjectAura;
        }

#if RW_1_7
        private const int MatrixBatchLimit = 1023;

        private void DrawAura(Thing host, IActiveDefenseAuraHost comp, CellRect viewRect)
        {
            float radius = comp.ActiveModeAuraRadius;
            if (radius > GenRadial.MaxRadialPatternRadius)
            {
                return;
            }

            if (!drawCaches.TryGetValue(host, out var cache))
            {
                cache = new AuraDrawCache();
                drawCaches.Add(host, cache);
            }

            cache.Update(host.Position, radius, comp.ActiveModeAuraColor, map);
            if (cache.Count > 0 && viewRect.Overlaps(cache.Bounds))
            {
                DrawBatches(cache);
            }
        }

        private void DrawBatches(AuraDrawCache cache)
        {
            if (cache.Count <= MatrixBatchLimit)
            {
                Graphics.DrawMeshInstanced(MeshPool.plane10, 0, cache.Material, cache.Matrices, cache.Count);
                return;
            }

            matrixBatch ??= new Matrix4x4[MatrixBatchLimit];
            for (int offset = 0; offset < cache.Count; offset += MatrixBatchLimit)
            {
                int count = Math.Min(MatrixBatchLimit, cache.Count - offset);
                Array.Copy(cache.Matrices, offset, matrixBatch, 0, count);
                Graphics.DrawMeshInstanced(MeshPool.plane10, 0, cache.Material, matrixBatch, count);
            }
        }

        [StaticConstructorOnStartup]
        private sealed class AuraDrawCache
        {
            private const string EdgeMaterialPath = "Misc/FieldEdge";
            private const int RenderQueue = 2900;
            private const float AltitudeStep = 0.03658537f;
            private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
            private static Material baseMaterial;

            private IntVec3 lastPos;
            private float lastRadius;
            private Color lastColor;
            private Vector3 altOffset;

            internal Material Material { get; private set; }
            internal Matrix4x4[] Matrices { get; private set; } = Array.Empty<Matrix4x4>();
            internal int Count { get; private set; }
            internal CellRect Bounds { get; private set; }

            internal void Update(IntVec3 center, float radius, Color color, Map map)
            {
                bool colorChanged = Material == null || !lastColor.Equals(color);
                if (!colorChanged && center == lastPos && radius == lastRadius)
                {
                    return;
                }

                if (colorChanged)
                {
                    Material = GetEdgeMaterial(color);
                    altOffset = new Vector3(0f, Rand.ValueSeeded(color.ToOpaque().GetHashCode()) * AltitudeStep / 10f, 0f);
                }
                var template = RadiusRingTemplate.Get(GenRadial.NumCellsInRadius(radius));
                if (Matrices.Length < template.EdgeCount)
                {
                    Matrices = new Matrix4x4[template.EdgeCount];
                }

                Count = template.BuildRingEdgeMatrices(center, map.Size, (Matrices, altOffset));
                Bounds = CellRect.CenteredOn(center, template.MaxAbs);
                lastPos = center;
                lastRadius = radius;
                lastColor = color;
            }

            private static Material GetEdgeMaterial(Color color)
            {
                baseMaterial ??= MatLoader.LoadMat(EdgeMaterialPath);
                var material = MaterialPool.MatFrom((Texture2D)baseMaterial.mainTexture, ShaderDatabase.Transparent,
                    color, RenderQueue);
                Texture texture = material.GetTexture(MainTexId);
                if (texture != null)
                {
                    texture.wrapMode = TextureWrapMode.Clamp;
                }
                material.enableInstancing = true;
                return material;
            }
        }

        internal sealed class RadiusRingTemplate
        {
            private static readonly Dictionary<int, RadiusRingTemplate> templates = new Dictionary<int, RadiusRingTemplate>();
            private static readonly IntVec3[] adjacent = { IntVec3.North, IntVec3.East, IntVec3.South, IntVec3.West };

            private readonly int cellCount;
            private readonly int stride;
            private readonly (IntVec3 Cell, int Rot)[] edges;

            internal int EdgeCount => edges.Length;
            internal int MaxAbs { get; }

            private RadiusRingTemplate(int cellCount)
            {
                this.cellCount = cellCount;
                for (int i = 0; i < cellCount; i++)
                {
                    IntVec3 cell = GenRadial.RadialPattern[i];
                    MaxAbs = Math.Max(MaxAbs, Math.Max(Math.Abs(cell.x), Math.Abs(cell.z)));
                }
                stride = 2 * MaxAbs + 3;
                edges = BuildEdges();
            }

            internal static RadiusRingTemplate Get(int cellCount)
            {
                if (!templates.TryGetValue(cellCount, out var template))
                {
                    template = new RadiusRingTemplate(cellCount);
                    templates.Add(cellCount, template);
                }
                return template;
            }

            private (IntVec3 Cell, int Rot)[] BuildEdges()
            {
                var grid = new bool[stride * stride];
                for (int i = 0; i < cellCount; i++)
                {
                    grid[GridIndex(GenRadial.RadialPattern[i])] = true;
                }
                var result = new List<(IntVec3 Cell, int Rot)>();
                for (int i = 0; i < cellCount; i++)
                {
                    IntVec3 cell = GenRadial.RadialPattern[i];
                    for (int rot = 0; rot < adjacent.Length; rot++)
                    {
                        if (!grid[GridIndex(cell + adjacent[rot])])
                        {
                            result.Add((cell, rot));
                        }
                    }
                }
                return result.ToArray();
            }

            internal bool NeedsClipping(IntVec3 center, IntVec3 mapSize) =>
                center.x <= MaxAbs || center.x >= mapSize.x - 1 - MaxAbs ||
                center.z <= MaxAbs || center.z >= mapSize.z - 1 - MaxAbs;

            internal int BuildRingEdgeMatrices(IntVec3 center, IntVec3 mapSize,
                (Matrix4x4[] Matrices, Vector3 AltOffset) output)
            {
                if (NeedsClipping(center, mapSize))
                {
                    return BuildClippedMatrices(center, mapSize, output);
                }

                for (int i = 0; i < edges.Length; i++)
                {
                    var edge = edges[i];
                    output.Matrices[i] = EdgeMatrix(center + edge.Cell, edge.Rot, output.AltOffset);
                }
                return edges.Length;
            }

            private int BuildClippedMatrices(IntVec3 center, IntVec3 mapSize,
                (Matrix4x4[] Matrices, Vector3 AltOffset) output)
            {
                int count = 0;
                // 裁切新增的外边都贴地图边
                foreach (var edge in edges)
                {
                    IntVec3 cell = center + edge.Cell;
                    IntVec3 neighbour = cell + adjacent[edge.Rot];
                    if (InBounds(cell, mapSize) && InBounds(neighbour, mapSize))
                    {
                        output.Matrices[count++] = EdgeMatrix(cell, edge.Rot, output.AltOffset);
                    }
                }
                return count;
            }

            private int GridIndex(IntVec3 cell) => (cell.z + MaxAbs + 1) * stride + cell.x + MaxAbs + 1;

            private static bool InBounds(IntVec3 cell, IntVec3 size) =>
                (uint)cell.x < (uint)size.x && (uint)cell.z < (uint)size.z;

            private static Matrix4x4 EdgeMatrix(IntVec3 cell, int rot, Vector3 altOffset) =>
                Matrix4x4.TRS(cell.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays) + altOffset,
                    new Rot4(rot).AsQuat, Vector3.one);
        }
#endif
    }

    public class HediffCompProperties_ActiveDefenseAuraBuff : HediffCompProperties
    {
        public HediffCompProperties_ActiveDefenseAuraBuff()
        {
            compClass = typeof(HediffComp_ActiveDefenseAuraBuff);
        }
    }

    public class HediffComp_ActiveDefenseAuraBuff : HediffComp
    {
        private float cachedTipThreshold;
        private LoadedLanguage cachedTipLanguage;
        private string cachedTipText;

        private MapComponent_ActiveDefenseAura AuraMap => Pawn is Pawn pawn && pawn.Spawned && !pawn.Dead &&
            pawn.Faction != null ? MapComponent_ActiveDefenseAura.GetFor(pawn.Map) : null;

        public override bool CompShouldRemove => AuraMap?.IsAllyCoveredByAura(Pawn) != true;

        public override string CompTipStringExtra => AuraMap?.TryGetCoveringActiveThreshold(Pawn, out float threshold) == true
            ? ActiveDefenseAuraUtility.GetThresholdTip(threshold, ref cachedTipThreshold, ref cachedTipLanguage, ref cachedTipText)
            : null;

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            MapComponent_ActiveDefenseAura.GetFor(Pawn?.Map)?.NotifyAuraBuffRemoved(Pawn);
        }
    }

    internal static class ActiveDefenseAuraUtility
    {
        internal static void NotifyHostActivated(Pawn host)
        {
            var comp = MapComponent_ActiveDefenseAura.GetFor(host?.Map)?.TryGetApsComp(host) ?? FindApsComp(host);
            comp?.UpdateAuraRegistration(syncImmediately: true);
        }

        internal static HediffComp_ActiveDefenseSystem FindApsComp(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return null;
            }

            foreach (Hediff hediff in hediffs)
            {
                var comp = hediff.TryGetComp<HediffComp_ActiveDefenseSystem>();
                if (comp != null)
                {
                    return comp;
                }
            }
            return null;
        }

        internal static string GetThresholdTip(float threshold, ref float cachedThreshold,
            ref LoadedLanguage cachedLanguage, ref string cachedText)
        {
            var language = LanguageDatabase.activeLanguage;
            if (cachedText == null || threshold != cachedThreshold || language != cachedLanguage)
            {
                cachedThreshold = threshold;
                cachedLanguage = language;
                cachedText = "Cinder_ActiveDefenseSystem_ThresholdInfo".Translate(threshold.ToString("0.##")).ToString();
            }
            return cachedText;
        }

        internal static bool HasAuraBuff(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return false;
            }

            foreach (Hediff hediff in hediffs)
            {
                if (hediff.TryGetComp<HediffComp_ActiveDefenseAuraBuff>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        internal static void RemoveAuraBuffs(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return;
            }

            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                Hediff hediff = hediffs[i];
                if (hediff.TryGetComp<HediffComp_ActiveDefenseAuraBuff>() != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
