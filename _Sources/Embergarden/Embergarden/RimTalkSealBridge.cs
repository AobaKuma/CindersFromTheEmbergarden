using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace Embergarden
{
    public sealed class RimTalkSealedData : IExposable
    {
        public bool hasVocalLink;
        public string vocalLinkPart;
        public bool hasPersona;
        public string personality;
        public float talkInitiationWeight = 1f;
        public Dictionary<string, int> spokenThoughtTicks;
        public List<int> messageRoles;
        public List<string> messageTexts;

        public void ExposeData()
        {
            Scribe_Values.Look(ref hasVocalLink, "hasVocalLink");
            Scribe_Values.Look(ref vocalLinkPart, "vocalLinkPart");
            Scribe_Values.Look(ref hasPersona, "hasPersona");
            Scribe_Values.Look(ref personality, "personality");
            Scribe_Values.Look(ref talkInitiationWeight, "talkInitiationWeight", 1f);
            Scribe_Collections.Look(ref spokenThoughtTicks, "spokenThoughtTicks", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref messageRoles, "messageRoles", LookMode.Value);
            Scribe_Collections.Look(ref messageTexts, "messageTexts", LookMode.Value);
        }
    }

    internal static class RimTalkSealBridge
    {
        internal const string VocalLinkDef = "VocalLinkImplant";
        private const string PackageId = "cj.rimtalk";
        private const string SteamPackageId = "cj.rimtalk_steam";
        private const string PersonaDef = "RimTalk_PersonaData";
        private const string ArtificialBrain = "ArtificialBrain";
        private const string MechanicalHead = "MechanicalHead";

        private static bool IsRimTalkAvailable()
        {
            return ModsConfig.IsActive(PackageId) ||
                ModsConfig.IsActive(SteamPackageId) ||
                AccessTools.TypeByName("RimTalk.Data.Hediff_Persona") != null;
        }

        internal static RimTalkSealedData CaptureFromPawn(Pawn pawn)
        {
            if (!IsRimTalkAvailable()) return null;
            var data = new RimTalkSealedData();
            try
            {
                Hediff implant = FindHediff(pawn, VocalLinkDef);
                data.hasVocalLink = implant != null;
                data.vocalLinkPart = implant?.Part?.def.defName;
                CapturePersona(pawn, data);
                CaptureHistory(pawn, data);
            }
            catch (Exception ex)
            {
                Warn(ex);
            }
            return data.hasVocalLink || data.hasPersona || data.messageRoles != null ? data : null;
        }

        internal static void ClearFromPawn(Pawn pawn)
        {
            if (!IsRimTalkAvailable()) return;
            try
            {
                // 清理当前版本的双索引
                Type cache = AccessTools.TypeByName("RimTalk.Data.Cache");
                (AccessTools.Field(cache, "PawnCache")?.GetValue(null) as IDictionary)?.Remove(pawn);
                if (AccessTools.Field(cache, "NameCache")?.GetValue(null) is IDictionary names)
                {
                    var staleKeys = new List<object>();
                    foreach (DictionaryEntry entry in names)
                    {
                        if (ReferenceEquals(entry.Value, pawn)) staleKeys.Add(entry.Key);
                    }
                    for (int i = 0; i < staleKeys.Count; i++) names.Remove(staleKeys[i]);
                }
                GetMessageHistory()?.Remove(pawn.thingIDNumber);
            }
            catch (Exception ex)
            {
                Warn(ex);
            }
        }

        internal static void RestoreToPawn(Pawn pawn, RimTalkSealedData data)
        {
            if (!IsRimTalkAvailable() || data == null) return;
            try
            {
                if (data.hasVocalLink) RestoreVocalLink(pawn, data.vocalLinkPart);
                if (data.hasPersona) RestorePersona(pawn, data);
                RestoreHistory(pawn, data);

                // 刷新新机兵的对话缓存
                Type cache = AccessTools.TypeByName("RimTalk.Data.Cache");
                AccessTools.Method(cache, "Get", new[] { typeof(Pawn) })?.Invoke(null, new object[] { pawn });
                AccessTools.Method(cache, "Refresh", Type.EmptyTypes)?.Invoke(null, null);
            }
            catch (Exception ex)
            {
                Warn(ex);
            }
        }

        private static Hediff FindHediff(Pawn pawn, string defName)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
            return def == null ? null : pawn.health?.hediffSet?.GetFirstHediffOfDef(def);
        }

        private static void RestoreVocalLink(Pawn pawn, string partName)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(VocalLinkDef);
            if (def == null || pawn.health.hediffSet.HasHediff(def)) return;

            BodyPartRecord part = FindPart(pawn, partName) ?? FindPart(pawn, ArtificialBrain) ??
                FindPart(pawn, MechanicalHead) ?? pawn.RaceProps.body.corePart;
            pawn.health.AddHediff(def, part);
        }

        private static BodyPartRecord FindPart(Pawn pawn, string partName)
        {
            if (partName.NullOrEmpty()) return null;
            foreach (BodyPartRecord part in pawn.health.hediffSet.GetNotMissingParts())
            {
                if (part.def.defName == partName) return part;
            }
            return null;
        }

        private static void CapturePersona(Pawn pawn, RimTalkSealedData data)
        {
            Hediff persona = FindHediff(pawn, PersonaDef);
            if (persona == null) return;

            // 读取人格与发言冷却字段
            Type type = persona.GetType();
            data.personality = AccessTools.Field(type, "Personality")?.GetValue(persona) as string;
            if (AccessTools.Field(type, "TalkInitiationWeight")?.GetValue(persona) is float weight)
                data.talkInitiationWeight = weight;
            if (AccessTools.Field(type, "_spokenThoughtTicks")?.GetValue(persona) is Dictionary<string, int> ticks)
                data.spokenThoughtTicks = new Dictionary<string, int>(ticks);
            data.hasPersona = true;
        }

        private static void RestorePersona(Pawn pawn, RimTalkSealedData data)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(PersonaDef);
            if (def == null) return;

            // 匹配单参数人格创建接口
            Type type = AccessTools.TypeByName("RimTalk.Data.Hediff_Persona") ?? def.hediffClass;
            var getOrAdd = AccessTools.Method(type, "GetOrAddNew", new[] { typeof(Pawn) });
            var persona = getOrAdd?.Invoke(null, new object[] { pawn }) as Hediff ?? FindHediff(pawn, PersonaDef);
            if (persona == null)
            {
                persona = HediffMaker.MakeHediff(def, pawn);
                pawn.health.AddHediff(persona);
            }

            AccessTools.Field(type, "Personality")?.SetValue(persona, data.personality);
            AccessTools.Field(type, "TalkInitiationWeight")?.SetValue(persona, data.talkInitiationWeight);
            if (data.spokenThoughtTicks != null)
                AccessTools.Field(type, "_spokenThoughtTicks")?.SetValue(persona, new Dictionary<string, int>(data.spokenThoughtTicks));
        }

        private static IDictionary GetMessageHistory()
        {
            // 访问静态聊天历史字典
            Type type = AccessTools.TypeByName("RimTalk.Data.TalkHistory");
            return AccessTools.Field(type, "MessageHistory")?.GetValue(null) as IDictionary;
        }

        private static void CaptureHistory(Pawn pawn, RimTalkSealedData data)
        {
            IDictionary history = GetMessageHistory();
            if (history == null || !history.Contains(pawn.thingIDNumber) ||
                history[pawn.thingIDNumber] is not IList messages)
                return;
            var roles = new List<int>();
            var texts = new List<string>();
            lock (messages)
            {
                foreach (object message in messages)
                {
                    Type tuple = message.GetType();
                    roles.Add(Convert.ToInt32(tuple.GetField("Item1").GetValue(message)));
                    texts.Add((string)tuple.GetField("Item2").GetValue(message));
                }
            }
            data.messageRoles = roles;
            data.messageTexts = texts;
        }

        private static void RestoreHistory(Pawn pawn, RimTalkSealedData data)
        {
            if (data.messageRoles == null || data.messageTexts == null) return;
            IDictionary history = GetMessageHistory();
            Type role = AccessTools.TypeByName("RimTalk.Data.Role");
            if (history == null || role == null) return;

            Type tuple = typeof(ValueTuple<,>).MakeGenericType(role, typeof(string));
            IList messages = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tuple));
            int count = Math.Min(data.messageRoles.Count, data.messageTexts.Count);
            for (int i = 0; i < count; i++)
            {
                messages.Add(Activator.CreateInstance(tuple, Enum.ToObject(role, data.messageRoles[i]), data.messageTexts[i]));
            }
            history[pawn.thingIDNumber] = messages;
        }

        private static void Warn(Exception ex) => Log.Warning($"[Embergarden] RimTalk 封存迁移异常：{ex}");
    }
}
