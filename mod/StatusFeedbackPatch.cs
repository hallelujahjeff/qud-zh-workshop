namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.Messages;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class StatusFeedbackPatch
    {
        private const string Scope = "QudL10n.Character.StatusFeedback";
        private const int Cripple = 0x0600877F;
        private const int ParalyzedPopup = 0x06008B77;
        private static readonly (int Method, string Caller, int Offset, string Raw)[] DisplaySites = {
            (Cripple, "XRL.World.Effects.Cripple::Apply", 0x005A, "*crippled*"),
            (Cripple, "XRL.World.Effects.Cripple::Apply", 0x009C, "*crippled*"),
            (0x06008B1E, "XRL.World.Effects.MobilityImpaired::Apply", 0x0049, "*mobility impaired*"),
            (0x06008B5F, "XRL.World.Effects.Overburdened::Apply", 0x002D, "*overburdened*"),
            (0x06008B6C, "XRL.World.Effects.Paralyzed::Apply", 0x007C, "*paralyzed*"),
            (ParalyzedPopup, "XRL.World.Effects.Paralyzed::FireEvent", 0x007C, "You are {{C|paralyzed}}!"),
            (0x06008BD8, "XRL.World.Effects.Prone::Apply", 0x010D, "*knocked prone*"),
            (0x06008CA5, "XRL.World.Effects.Scintillating::Apply", 0x0055, "*scintillating*"),
            (0x06008E08, "XRL.World.Effects.Stun::Apply", 0x00B8, "*stunned*"),
            (0x06008E0D, "XRL.World.Effects.Stun::HandleEvent", 0x006C, "*made save vs. stun*"),
            (0x06008E0D, "XRL.World.Effects.Stun::HandleEvent", 0x00EA, "*remains stunned*"),
            (0x06008E1E, "XRL.World.Effects.StunGasStun::FireEvent", 0x009E, "*stunned*"),
            (0x06008E3B, "XRL.World.Effects.Suppressed::Apply", 0x0081, "*suppressed*"),
            (0x06008E5B, "XRL.World.Effects.SynapseSnap::Apply", 0x0013, "*synapse snap*"),
            (0x06008E5C, "XRL.World.Effects.SynapseSnap::Remove", 0x0013, "*synapse snap wore off*"),
        };

        private static IEnumerable<MethodBase> TargetMethods() => DisplaySites.GroupBy(site => site.Method)
            .Select(sites => FixedNoticePatch.FindCaller(sites.Key, sites.First().Caller)).Where(method => method != null);

        private static string Translate(string original)
            => QuestText.IsChinese && Strings.TryGetString(Scope, original, out string text) && !string.IsNullOrEmpty(text)
                ? text : original;

        private static string CrippleDuration(string original, int duration)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.RightPanelLog.LOC-001883", "Crippled", out string frame)
                && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("rounds", duration).ToString() : original;

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var particle = AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) });
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail));
            var translate = AccessTools.Method(typeof(StatusFeedbackPatch), nameof(Translate));
            var inserts = new List<(int Index, CodeInstruction[] Code)>();
            foreach (var rule in DisplaySites.Where(site => site.Method == original.MetadataToken))
            {
                int call = Array.IndexOf(offsets, rule.Offset);
                var destination = rule.Method == ParalyzedPopup ? popup : particle;
                if (call < 1 || !code[call].Calls(destination))
                    return code;
                int start = Math.Max(0, call - 10);
                int[] anchors = Enumerable.Range(start, call - start).Where(i => code[i].LoadsConstant(rule.Raw)).ToArray();
                if (anchors.Length != 1 || !PlaceNameGenerationPatch.Unlabelled(code[anchors[0] + 1]))
                    return code;
                inserts.Add((anchors[0] + 1, new[] { new CodeInstruction(OpCodes.Call, translate) }));
            }
            if (original.MetadataToken == Cripple)
            {
                var log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                    new[] { typeof(string), typeof(char), typeof(bool) });
                int call = Array.IndexOf(offsets, 0x0082);
                if (call < 2 || !code[call].Calls(log) || !code[call - 2].LoadsConstant('R')
                    || !code[call - 1].LoadsConstant(1L) || !PlaceNameGenerationPatch.Unlabelled(code[call - 2]))
                    return code;
                inserts.Add((call - 2, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(Effect), nameof(Effect.Duration))),
                    CodeInstruction.Call(typeof(StatusFeedbackPatch), nameof(CrippleDuration)),
                }));
            }
            foreach (var insert in inserts.OrderByDescending(item => item.Index))
                code.InsertRange(insert.Index, insert.Code);
            return code;
        }
    }
}
