namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using XRL;
    using XRL.UI;
    using XRL.World.Conversations.Parts;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;
    using XRL.World.Units;

    [HarmonyPatch(typeof(EvilTwin), nameof(EvilTwin.CreateEvilTwin))]
    internal static class ReplicaPresencePatch
    {
        private static string Message(string source)
        {
            if (source == "{{c|You sense a diminutive presence nearby.}}")
                return CreatureNoticeText.Lookup(source, "EvilTwin.Miniature");
            if (source == "{{c|You sense a shadowy presence nearby.}}")
                return CreatureNoticeText.Lookup(source, "EvilTwin.Shadow");
            return source;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int[] sites = Enumerable.Range(0, code.Count - 8).Where(i => code[i].IsLdarg(3)
                && code[i + 2].LoadsConstant("Sounds/UI/ui_notification") && code[i + 8].Calls(popup)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(ReplicaPresencePatch), nameof(Message)));
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObjectCloneUnit), nameof(GameObjectCloneUnit.GetDescription))]
    internal static class CloneUnitDescriptionPatch
    {
        private static void Postfix(ref string __result)
            => __result = ClassicInterfaceText.Find("QudL10n.QuestJournal.ConstructionUnit", __result) ?? __result;
    }

    [HarmonyPatch(typeof(GameObjectUnitAggregate), nameof(GameObjectUnitAggregate.GetDescription))]
    internal static class GolemAggregateRulePatch
    {
        private static void Postfix(ref string __result)
        {
            if (__result == "+50 to all resists")
                __result = ClassicInterfaceText.Find("QudL10n.QuestJournal.GolemRules", __result) ?? __result;
        }
    }

    [HarmonyPatch(typeof(GameObjectMetachromeUnit), nameof(GameObjectMetachromeUnit.GetDescription))]
    internal static class GolemArmamentDescriptionPatch
    {
        private static void Postfix(ref string __result)
        {
            const string start = "[GameObjectMetachromeUnit Error: Unknown blueprint '";
            if (!__result.StartsWith(start, StringComparison.Ordinal) || !__result.EndsWith("']", StringComparison.Ordinal)
                || ClassicInterfaceText.Find("QudL10n.QuestJournal.GolemArmament", "UnknownBlueprint") is not string frame)
                return;
            __result = frame.StartReplace().SetArgument("blueprint", __result[start.Length..^2], Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.GetFor))]
    internal static class GolemChassisNamePatch
    {
        private static void Prefix(GameObject Object, ref string Base, bool ForSort)
        {
            if (QuestText.IsChinese && !ForSort && Base != null && Base == Object?.Render?.DisplayName
                && Object?.IntProperty?.ContainsKey("GolemChassis") == true
                && ClassicInterfaceText.Find("QudL10n.QuestJournal.GolemChassis", Base) is string name)
                Base = name;
        }
    }

    [HarmonyPatch(typeof(GolemQuestMound), nameof(GolemQuestMound.DisplayOptions))]
    internal static class GolemMoundTextPatch
    {
        private static string Translate(string original) => ClassicInterfaceText.Find("QudL10n.QuestJournal.GolemMound", original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var source = AccessTools.PropertyGetter(typeof(Description), nameof(Description.Short));
            foreach (var op in instructions)
            {
                yield return op;
                if (op.Calls(source))
                    yield return CodeInstruction.Call(typeof(GolemMoundTextPatch), nameof(Translate));
            }
        }
    }

    [HarmonyPatch(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.GetRewardDescription))]
    internal static class BaetylRewardDescriptionPatch
    {
        private static void Postfix(RandomAltarBaetyl __instance, ref string __result)
        {
            if (__instance.RewardType is "AttributePoints" or "MutationPoints"
                && CreatureNoticeText.TryText(__result, "RandomAltarBaetyl." + __instance.RewardType, out string description))
                __result = description;
            else if (__result == "STUFF")
                __result = CreatureNoticeText.Lookup(__result, "RandomAltarBaetyl");
        }
    }

    [HarmonyPatch(typeof(WaterRitualBuySecret), nameof(WaterRitualBuySecret.RevealEntry))]
    internal static class SecretSharingDisplayPatch
    {
        private static string Present(string original, IBaseJournalEntry entry, string lead, HistoricEvent story)
        {
            string speaker = CombatNoticeText.Actor(The.Speaker);
            if (entry is JournalObservation observation)
            {
                string opener = lead == null ? "" : CreatureNoticeText.Lookup(lead, "GossipLeadIn");
                if (lead != null && opener == lead)
                    return original;
                string text = NativeParameterReplacers.StripRoundMarks(observation.GetShortText());
                return CreatureNoticeText.TryText(lead == null ? "NoQuote" : "Quote", "LOC-001699", out string frame)
                    ? frame.StartReplace().SetArgument("speaker", speaker).SetArgument("leadIn", opener)
                        .SetArgument("text", text).ToString() : original;
            }
            var (scope, key, slot, detail) = entry switch
            {
                JournalMapNote place => ("LOC-001700", "Place", "place", Markup.Wrap(PlaceText.MapName(place))),
                JournalSultanNote _ => ("LOC-001701", "Sultan", "gospel", story?.GetEventProperty("gospel")),
                _ => ("LOC-001698", "Recipe", null, null),
            };
            if (!CreatureNoticeText.TryText(key, scope, out string description))
                return original;
            var builder = description.StartReplace().SetArgument("speaker", speaker);
            if (slot != null)
                builder.SetArgument(slot, NativeParameterReplacers.StripRoundMarks(detail), Silent: true);
            return builder.ToString();
        }

        private static string Render(string original, IBaseJournalEntry entry, string lead, HistoricEvent story)
            => QuestText.IsChinese && The.Speaker != null ? Present(original, entry, lead, story) : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
                new[] { typeof(string), typeof(HistoricEntitySnapshot), typeof(History), typeof(Dictionary<string, string>), typeof(Random) });
            int opener = code.FindIndex(op => op.LoadsConstant("<spice.gossip.leadIns.!random>"));
            int[] shows = Enumerable.Range(8, code.Count - 8).Where(i => code[i].Calls(popup)).ToArray();
            if (opener < 0 || shows.Length != 4 || opener + 7 >= code.Count || !code[opener + 6].Calls(expand)
                || code[opener + 7].opcode != OpCodes.Stloc_S || !(shows[1] < opener && opener < shows[2])
                || shows.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i - 7])))
                return code;
            var leadLocal = code[opener + 7].operand;
            for (int i = shows.Length - 1; i >= 0; i--)
                code.InsertRange(shows[i] - 7, new[] {
                    new CodeInstruction(OpCodes.Ldarg_1),
                    i == 2 ? new CodeInstruction(OpCodes.Ldloc_S, leadLocal) : new CodeInstruction(OpCodes.Ldnull),
                    new CodeInstruction(i == 0 ? OpCodes.Ldloc_1 : OpCodes.Ldnull),
                    CodeInstruction.Call(typeof(SecretSharingDisplayPatch), nameof(Render)),
                });
            return code;
        }
    }
}
