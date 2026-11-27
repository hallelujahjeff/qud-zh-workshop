namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Conversations.Parts;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Tinkering;
    using XRL.World.ZoneBuilders;
    using XRL.World.ZoneParts;

    [HarmonyPatch(typeof(IKithAndKinPart), "ThiefName", MethodType.Getter)]
    internal static class KithAndKinSuspectNamePatch
    {
        private static void Postfix(ref string __result)
            => __result = ClassicInterfaceText.Find("Kith and Kin Suspect Display Name", __result) ?? __result;
    }

    [HarmonyPatch(typeof(KithAndKinCircumstance), nameof(KithAndKinCircumstance.Awake))]
    internal static class KithAndKinCircumstanceDisplayPatch
    {
        internal const string Scope = "QudL10n.DialogueFaction.InvestigationEvidence";

        internal static string PresentText(string source)
            => QuestText.IsChinese && !string.IsNullOrEmpty(source) && ScopedStringLoadPatch.TryGet(Scope, source, out string text)
                ? text : source;

        private static string Present(JournalObservation observation)
            => QuestText.IsChinese ? PresentText(observation.GetShortText()) : observation.Text;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.DeclaredField(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text));
            var replace = AccessTools.DeclaredMethod(typeof(ConversationXMLBlueprint), nameof(ConversationXMLBlueprint.ReplaceText));
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(text) && code[i + 1].Calls(replace)).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(KithAndKinCircumstanceDisplayPatch), nameof(Present));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(KithAndKinRumor), nameof(KithAndKinRumor.Awake))]
    internal static class KithAndKinRumorArchivePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var source = AccessTools.DeclaredField(typeof(HindrenClueRumor), nameof(HindrenClueRumor.text));
            var target = AccessTools.DeclaredField(typeof(ConversationXMLBlueprint), nameof(ConversationXMLBlueprint.Text));
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(source)
                && code[i + 1].StoresField(target) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(KithAndKinCircumstanceDisplayPatch),
                    nameof(KithAndKinCircumstanceDisplayPatch.PresentText)));
            return code;
        }
    }

    [HarmonyPatch(typeof(KithAndKinFinale), nameof(KithAndKinFinale.HandleEvent), typeof(PrepareTextEvent))]
    internal static class KithAndKinFinaleInfluenceArchivePatch
    {
        private static string Pair(string first, string conjunction, string second)
            => QuestText.IsChinese ? InvestigationInfluenceText.Pair(first, second) : string.Concat(first, conjunction, second);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var argument = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int[] pair = Enumerable.Range(0, code.Count - 6).Where(i => code[i].LoadsConstant(" and ")
                && code[i + 1].opcode == OpCodes.Ldloc_1 && code[i + 2].Calls(concat) && code[i + 4].opcode == OpCodes.Ldloc_0
                && code[i + 5].opcode == OpCodes.Stloc_2).ToArray();
            int[] motive = Enumerable.Range(0, code.Count - 3).Where(i => code[i].LoadsConstant("motive.influence")
                && code[i + 1].opcode == OpCodes.Ldloc_1 && code[i + 3].Calls(argument)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 2])).ToArray();
            if (pair.Length == 1 && motive.Length == 1 && pair[0] < motive[0])
            {
                var display = AccessTools.DeclaredMethod(typeof(InvestigationInfluenceText), nameof(InvestigationInfluenceText.Display));
                code.Insert(motive[0] + 2, new CodeInstruction(OpCodes.Call, display));
                code.Insert(pair[0] + 5, new CodeInstruction(OpCodes.Call, display));
                code[pair[0] + 2].operand = AccessTools.DeclaredMethod(typeof(KithAndKinFinaleInfluenceArchivePatch), nameof(Pair));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(KithAndKinMotive), nameof(KithAndKinMotive.HandleEvent), typeof(PrepareTextEvent))]
    internal static class InvestigationMotiveInfluenceDisplayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var influence = AccessTools.DeclaredPropertyGetter(typeof(IKithAndKinPart), "CircumstanceInfluence");
            var asSpan = AccessTools.DeclaredMethod(typeof(string), "op_Implicit", new[] { typeof(string) });
            var replace = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Replace),
                new[] { typeof(ReadOnlySpan<char>), typeof(ReadOnlySpan<char>) });
            int[] sites = Enumerable.Range(0, Math.Max(0, code.Count - 5))
                .Where(i => code[i].LoadsConstant("=circumstance.influence=") && code[i + 1].Calls(asSpan)
                    && code[i + 2].IsLdarg(0) && code[i + 3].Calls(influence) && code[i + 4].Calls(asSpan)
                    && code[i + 5].Calls(replace) && PlaceNameGenerationPatch.Unlabelled(code[i + 4])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 4, CodeInstruction.Call(typeof(InvestigationInfluenceText), nameof(InvestigationInfluenceText.Display)));
            return code;
        }
    }

    [HarmonyPatch(typeof(RequireReputation), nameof(RequireReputation.HandleEvent), typeof(GetChoiceTagEvent))]
    internal static class ConversationReputationTagPatch
    {
        private static string Tag(string[] parts)
        {
            string key = "{{=color=|[" + parts[3] + "=faction.factionName=]}}";
            string template = ClassicInterfaceText.Find("QudL10n.LOC-010908", key);
            return template == null ? string.Concat(parts)
                : template.Replace("=faction.factionName=", "=faction=", StringComparison.Ordinal).StartReplace()
                    .SetArgument("color", parts[1]).SetArgument("faction", parts[4]).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var tag = AccessTools.DeclaredField(typeof(GetChoiceTagEvent), nameof(GetChoiceTagEvent.Tag));
            int[] sites = Enumerable.Range(2, code.Count - 3).Where(i => code[i].Calls(concat) && code[i + 1].StoresField(tag)
                && code[i - 2].LoadsConstant("]}}") && code.Take(i).Any(op => op.LoadsConstant("Indifferent to "))).ToArray();
            if (sites.Length == 1)
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(ConversationReputationTagPatch), nameof(Tag));
            return code;
        }
    }

    [HarmonyPatch(typeof(WaterRitualSellSecret), nameof(WaterRitualSellSecret.Share))]
    internal static class WaterRitualSharePromptPatch
    {
        private static string Prompt(string source) => ClassicInterfaceText.Find("WaterRitual Sell Secret Prompt", source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var pick = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOption));
            if (code.Count(op => op.Calls(pick)) != 1 || code.Count(op => op.LoadsConstant("Choose a secret to share:")
                || op.LoadsConstant("Choose some gossip to share:")) != 2)
                return code;
            for (int i = code.Count - 1; i >= 0; i--)
                if (code[i].LoadsConstant("Choose a secret to share:") || code[i].LoadsConstant("Choose some gossip to share:"))
                    code.Insert(i + 1, CodeInstruction.Call(typeof(WaterRitualSharePromptPatch), nameof(Prompt)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ArchivedWaterRitualTagPatch
    {
        private const string Cost = "}} reputation]}}";
        private const string CostKey = "{{=lowlight=|[{{=numeric=|=cost=}} reputation]}}";
        private const string GainKey = "{{=lowlight=|[gain {{M|=mutationName=}}: {{=numeric=|=cost=}} reputation]}}";
        private const string SkillPoints = "}} {{W|skill points}}: {{";
        private static readonly (Type Owner, string Anchor, int Count)[] Parts = {
            (typeof(WaterRitualBegin), "|1}} dram of ", 7),
            (typeof(WaterRitualBuyItem), Cost, 7),
            (typeof(WaterRitualFungusColonize), "|[become infected with ", 9),
            (typeof(WaterRitualGainMutation), "|[gain {{M|", 9),
            (typeof(WaterRitualRandomMutation), "|[gain {{M|", 9),
            (typeof(WaterRitualHermitOath), "|+", 7),
            (typeof(WaterRitualSkillPoint), SkillPoints, 11),
        };
        private static readonly Regex Lesson = new(@"\A\{\{(?<lowlight>[^{}|]*)\|\[(?:learn \{\{W\|.*\}\}: )?\{\{(?<numeric>[^{}|]*)\|(?<cost>[^{}]+)\}\} reputation(?:, \{\{C\|-(?<points>[^{}]+)\}\} SP)?\]\}\}\z",
            RegexOptions.Singleline | RegexOptions.CultureInvariant);
        private static readonly Regex Reward = new(@"\A\{\{(?<lowlight>[^{}|]*)\|\[\{\{(?<numeric>[^{}|]*)\|\+(?<award>[+-]?\d+)(?<bonus>(?:\{\{c\|[+-]+\d+\}\}|[+-]+\d+)?)\}\} reputation\]\}\}\z",
            RegexOptions.CultureInvariant);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type owner in Parts.Select(site => site.Owner).Concat(new[] { typeof(WaterRitualLearnSkill), typeof(WaterRitualSellSecret) }))
                yield return AccessTools.DeclaredMethod(owner, nameof(IConversationPart.HandleEvent), new[] { typeof(GetChoiceTagEvent) });
        }

        private static string Frame(string loc, string key, params (string Name, string Value)[] arguments)
            => CharacterSheetText.Frame("QudL10n.LOC-" + loc, key, arguments);

        private static string RenderParts(string[] parts, IWaterRitualPart owner, int count)
        {
            if (!QuestText.IsChinese || parts.Length != count)
                return string.Concat(parts);
            string lowlight = parts[1];
            string rendered = owner switch
            {
                WaterRitualBegin => Frame("010929", "{{=lowlight=|[begin water ritual; {{=numeric=|1}} dram of =liquidName=]}}",
                    ("lowlight", lowlight), ("numeric", parts[3]), ("liquidName", parts[5])),
                WaterRitualBuyItem => Frame("010930", CostKey, ("lowlight", lowlight), ("numeric", parts[3]), ("cost", parts[5])),
                WaterRitualFungusColonize => Frame("010934", "{{=lowlight=|[become infected with =fungusName=: {{=numeric=|=cost=}} reputation]}}",
                    ("lowlight", lowlight), ("fungusName", ClassicInterfaceText.Find("QudL10n Water Ritual Fungus Default Name", parts[3]) ?? parts[3]),
                    ("numeric", parts[5]), ("cost", parts[7])),
                WaterRitualGainMutation => Frame("010935", GainKey,
                    ("lowlight", lowlight), ("mutationName", parts[3]), ("numeric", parts[5]), ("cost", parts[7])),
                WaterRitualRandomMutation random => Frame("010945", GainKey,
                    ("lowlight", lowlight), ("mutationName", random.Entry?.GetDisplayName(false) ?? parts[3]), ("numeric", parts[5]), ("cost", parts[7])),
                WaterRitualHermitOath => Frame("010938", "{{=lowlight=|[{{=numeric=|+=award=}} reputation]}}",
                    ("lowlight", lowlight), ("numeric", parts[3]), ("award", parts[5])),
                WaterRitualSkillPoint => Frame("010948", "{{=lowlight=|[gain {{=pointsColor=|=points=}} {{W|skill points}}: {{=costColor=|=cost=}} reputation]}}",
                    ("lowlight", lowlight), ("pointsColor", parts[3]), ("points", parts[5]), ("costColor", parts[7]), ("cost", parts[9])),
                _ => null,
            };
            return rendered ?? string.Concat(parts);
        }

        private static string RenderLesson(string original, WaterRitualLearnSkill lesson)
        {
            if (!QuestText.IsChinese)
                return original;
            var match = Lesson.Match(original);
            if (!match.Success)
                return original;
            var groups = match.Groups;
            const string cost = "{{=numeric=|=cost=}} reputation";
            string name = !lesson.TagName ? "" : lesson.Disambiguate ? "learn {{W|=skillName==separator=(=parentName=)}}: " : "learn {{W|=skillName=}}: ";
            string points = groups["points"].Success ? ", {{C|-=points=}} SP" : "";
            string skillName = lesson.DisplayName;
            if (lesson.Entry is { } entry && skillName == entry.Name)
                skillName = entry.GetDisplayName();
            return Frame("010943", "{{=lowlight=|[" + name + cost + points + "]}}",
                ("lowlight", groups["lowlight"].Value), ("numeric", groups["numeric"].Value), ("cost", groups["cost"].Value),
                ("skillName", skillName ?? ""), ("separator", TextBuilder.CompoundWithDefault),
                ("parentName", lesson.ParentSkill?.GetDisplayName() ?? ""), ("points", groups["points"].Value)) ?? original;
        }

        private static string RenderReward(string original)
        {
            if (!QuestText.IsChinese)
                return original;
            var match = Reward.Match(original);
            if (!match.Success)
                return original;
            var groups = match.Groups;
            return Frame("010947", "{{=lowlight=|[{{=numeric=|+=award==bonus=}} reputation]}}", ("lowlight", groups["lowlight"].Value),
                ("numeric", groups["numeric"].Value), ("award", groups["award"].Value), ("bonus", groups["bonus"].Value)) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var tag = AccessTools.DeclaredField(typeof(GetChoiceTagEvent), nameof(GetChoiceTagEvent.Tag));
            int[] sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i].StoresField(tag)).ToArray();
            if (sites.Length != 1)
                return code;
            int write = sites[0];
            var host = typeof(ArchivedWaterRitualTagPatch);
            var site = Parts.FirstOrDefault(row => row.Owner == original.DeclaringType);
            if (site.Owner != null)
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
                if (!code[write - 1].Calls(concat) || code.Count(op => op.LoadsConstant(site.Anchor)) != 1)
                    return code;
                code[write - 1].operand = AccessTools.DeclaredMethod(host, nameof(RenderParts));
                code.InsertRange(write - 1, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[write - 1]),
                    new CodeInstruction(OpCodes.Ldc_I4, site.Count) });
            }
            else if (code[write - 1].Calls(AccessTools.Method(typeof(object), nameof(ToString)))
                && code.Any(op => op.LoadsConstant(original.DeclaringType == typeof(WaterRitualLearnSkill) ? "}} reputation" : Cost)))
            {
                if (original.DeclaringType == typeof(WaterRitualLearnSkill))
                    code.InsertRange(write, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[write]),
                        CodeInstruction.Call(host, nameof(RenderLesson)) });
                else
                    code.Insert(write, CodeInstruction.Call(host, nameof(RenderReward)).MoveLabelsFrom(code[write]));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(TombCultistTemplate), nameof(TombCultistTemplate.Apply))]
    internal static class TombPilgrimRecordPatch
    {
        internal const string Source = "QudL10nTombPilgrimBase";
        internal const string Cult = "QudL10nTombPilgrimCult";
        internal const string HistoryId = "QudL10nTombPilgrimHistoryID";
        internal const string Join = " and death pilgrim of the {{Y|";

        private static void Prefix(GameObject GO, out string __state) => __state = GO.Render?.DisplayName;

        private static void Postfix(GameObject GO, HistoricEntitySnapshot SultanSnapshot, string __state)
        {
            if (__state == null)
                return;
            string cult = SultanSnapshot.GetProperty("cultName");
            if (GO.Render?.DisplayName != __state + Join + cult + "}}")
                return;
            GO.SetStringProperty(Source, __state);
            GO.SetStringProperty(Cult, cult);
            GO.SetStringProperty(HistoryId, SultanSnapshot.entity?.id ?? "");
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.GetFor))]
    internal static class TombPilgrimNamePatch
    {
        private static void Prefix(GameObject Object, ref string Base, bool ForSort)
        {
            if (!QuestText.IsChinese || ForSort || Base == null || Base != Object?.Render?.DisplayName
                || !Base.Contains(TombPilgrimRecordPatch.Join, StringComparison.Ordinal)
                || Object.GetStringProperty(TombPilgrimRecordPatch.Source) is not string name
                || Object.GetStringProperty(TombPilgrimRecordPatch.Cult) is not string cult
                || Base != name + TombPilgrimRecordPatch.Join + cult + "}}")
                return;
            string id = Object.GetStringProperty(TombPilgrimRecordPatch.HistoryId);
            string cultDisplay = string.IsNullOrEmpty(id) ? cult
                : GeneratedFactionNamePatch.SultanCult(cult, HistoryAPI.GetEntityCurrentSnapshot(id)) ?? cult;
            Base = CharacterSheetText.Frame("QudL10n.LOC-011632", "=baseName= and death pilgrim of the {{Y|=cultName=}}",
                ("baseName", GeneratedBlueprintText.Name(Object.Blueprint, PlaceText.PresentDecorated(name))),
                ("cultName", cultDisplay)) ?? Base;
        }
    }

    [HarmonyPatch(typeof(ConversationScript), nameof(ConversationScript.HandleEvent), new[] { typeof(BeginConversationEvent) })]
    internal static class TombPilgrimGreetingPatch
    {
        private const string PrefixText = "\n\nTread in peace at the tomb of ";

        private static string Present(string raw)
        {
            if (!QuestText.IsChinese || raw == null || raw.Length <= PrefixText.Length + 1
                || !raw.StartsWith(PrefixText, StringComparison.Ordinal) || !raw.EndsWith(".", StringComparison.Ordinal))
                return raw;
            string cognomen = PlaceText.PresentDecorated(raw[PrefixText.Length..^1]);
            return CharacterSheetText.Frame("QudL10n.DialogueFaction.Generated", "TombCultistGreeting", ("cognomen", cognomen)) ?? raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var append = AccessTools.DeclaredField(typeof(ConversationScript), nameof(ConversationScript.Append));
            var text = AccessTools.DeclaredField(typeof(TextInsert), nameof(TextInsert.Text));
            var code = instructions.ToList();
            int target = code.FindIndex(op => op.StoresField(text));
            if (target > 0 && code[target - 1].LoadsField(append))
                code.Insert(target, CodeInstruction.Call(typeof(TombPilgrimGreetingPatch), nameof(Present)));
            return code;
        }
    }

    [HarmonyPatch(typeof(DanceRitualOpponent), nameof(DanceRitualOpponent.FireEvent))]
    internal static class DanceConversationFailurePatch
    {
        private const string TickPrefix = "&KDebug: Dance party opponent turn tick ";

        private static string Present(string raw, DanceRitualOpponent dancer)
            => QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.DialogueFaction.DanceRitual", "BusyDancing",
                ("actor", CreatureNoticeText.VisibleActor(dancer.ParentObject))) ?? raw : raw;

        private static string Tick(string prefix, string count)
            => (QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-004647",
                TickPrefix + "=number1=", ("number1", count)) : null)
                ?? string.Concat(prefix, count);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail));
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var pair = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int tick = code.FindIndex(op => op.LoadsConstant(TickPrefix));
            if (tick >= 0 && tick + 7 < code.Count && code[tick + 4].Calls(pair)
                && code[tick + 7].operand is MethodInfo { Name: "AddPlayerMessage", DeclaringType: var owner }
                && owner == typeof(XRL.Messages.MessageQueue))
                code[tick + 4].operand = AccessTools.DeclaredMethod(typeof(DanceConversationFailurePatch), nameof(Tick));
            int call = code.FindIndex(op => op.Calls(popup));
            if (call >= 5 && code[call - 4].Calls(concat) && code[call - 5].LoadsConstant(" busy dancing!"))
                code.InsertRange(call - 3, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(typeof(DanceConversationFailurePatch), nameof(Present)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(GivesRep), nameof(GivesRep.HandleEvent), new[] { typeof(BeforeDeathRemovalEvent) })]
    internal static class WaterRitualCursePopupPatch
    {
        private const string Scope = "LOC-003107";
        private const string StockHeader = "GivesRep Death Curse (fragment, appends PlayerReputation Modify Fragments)";

        private static string Header(string original)
            => CreatureNoticeText.TryText("Header", Scope, out string translated)
                ? NativeParameterReplacers.StripRoundMarks(translated) + "\n\n" : original;

        private static string Body(string original)
            => CreatureNoticeText.TryText("Body", Scope, out string frame)
                ? frame.StartReplace().SetArgument("body", NativeParameterReplacers.StripRoundMarks(original).TrimEnd(), Silent: true).ToString()
                : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.Method(typeof(IComponent<GameObject>), "_S", new[] { typeof(string), typeof(string) });
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            int header = code.FindIndex(op => op.LoadsConstant(StockHeader));
            int popup = code.FindIndex(op => op.operand is MethodInfo method && method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.Show));
            if (header >= 0 && popup >= header + 12 && code[header + 2].Calls(lookup) && code[header + 3].Calls(append)
                && code[popup - 8].Calls(AccessTools.Method(typeof(object), nameof(object.ToString)))
                && PlaceNameGenerationPatch.Unlabelled(code[header + 3]) && PlaceNameGenerationPatch.Unlabelled(code[popup - 7]))
            {
                code.Insert(popup - 7, CodeInstruction.Call(typeof(WaterRitualCursePopupPatch), nameof(Body)));
                code.Insert(header + 3, CodeInstruction.Call(typeof(WaterRitualCursePopupPatch), nameof(Header)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.BaetylWantsSacrifice))]
    internal static class BaetylOfferPopupPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int prompt = code.FindIndex(op => op.operand is MethodInfo method && method.DeclaringType == typeof(Popup)
                && method.Name == nameof(Popup.ShowYesNo));
            int text = prompt < 0 ? -1 : code.FindLastIndex(prompt - 1,
                op => op.Calls(AccessTools.Method(typeof(object), nameof(object.ToString))));
            if (text >= 0 && PlaceNameGenerationPatch.Unlabelled(code[text + 1]))
                code.Insert(text + 1, CodeInstruction.Call(typeof(NativeParameterReplacers), nameof(NativeParameterReplacers.MarkCombinedNotice)));
            return code;
        }
    }

    [HarmonyPatch(typeof(GenerateFriendOrFoe), nameof(GenerateFriendOrFoe.getHateReason))]
    internal static class ReputationReasonNoticePatch
    {
        private static void Postfix(ref string __result)
        {
            if (CreatureNoticeText.TryText(__result, "ReputationReason", out string reason))
                __result = NativeParameterReplacers.StripRoundMarks(reason);
        }
    }

    [HarmonyPatch(typeof(GivesRep), nameof(GivesRep.AppendReputationDescription), new[] { typeof(TextBuilder) })]
    internal static class ReputationDescriptionPatch
    {
        private static ReplaceBuilder Argument(ReplaceBuilder builder, string key, object value, bool silent)
        {
            if (key == "reason" && value is string raw)
                value = NativeParameterReplacers.StripRoundMarks(
                    ClassicInterfaceText.Find("QudL10n.DialogueFaction.ReputationReason", raw)
                    ?? ClassicInterfaceText.Find("QudL10n.RightPanelLog.ReputationReason", raw) ?? raw);
            return builder.SetArgument(key, value, silent);
        }

        private static TextBuilder EndLine(TextBuilder builder, string raw)
            => builder.Append(QuestText.IsChinese && builder.EndsWith("。〔第2轮〕".AsSpan()) ? "\n" : raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var argument = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument));
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            int ending = code.FindIndex(op => op.LoadsConstant(".\n"));
            if (ending < 0 || ending + 1 >= code.Count || !code[ending + 1].Calls(append))
                return code;
            code[ending + 1].opcode = OpCodes.Call;
            code[ending + 1].operand = AccessTools.DeclaredMethod(typeof(ReputationDescriptionPatch), nameof(EndLine));
            return code.MethodReplacer(argument, AccessTools.DeclaredMethod(typeof(ReputationDescriptionPatch), nameof(Argument)));
        }
    }

    [HarmonyPatch]
    internal static class CultRoleIdentityPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(GirshLairMakerBase), "MemberOfDisplayString"),
            AccessTools.DeclaredMethod(typeof(SultanDungeon), "MemberOfDisplayString"),
            AccessTools.DeclaredMethod(typeof(SultanDungeon), "LeaderOfDisplayString"),
        };

        private static ReplaceBuilder Role(string scope, string raw)
            => QuestText.IsChinese ? raw.StartReplace() : Strings._T(scope, raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T),
                new[] { typeof(string), typeof(string) }), AccessTools.DeclaredMethod(typeof(CultRoleIdentityPatch), nameof(Role)));
    }

    [HarmonyPatch(typeof(IBondedCompanion), nameof(IBondedCompanion.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
    internal static class BondedCompanionRolePatch
    {
        private static void AddHonorific(GetDisplayNameEvent display, string raw, int order)
            => display.AddHonorific(display.ForSort ? raw : SocialRoleDisplayPatch.Title(raw), order);

        private static void AddTitle(GetDisplayNameEvent display, string raw, int order)
        {
            ArchiveNameProjection.RememberTitle(display, raw, display.ForSort ? raw : SocialRoleDisplayPatch.Title(raw));
            display.AddTitle(raw, order);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddHonorific)),
                AccessTools.DeclaredMethod(typeof(BondedCompanionRolePatch), nameof(AddHonorific)))
                .MethodReplacer(AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTitle)),
                    AccessTools.DeclaredMethod(typeof(BondedCompanionRolePatch), nameof(AddTitle)));
    }

    [HarmonyPatch(typeof(DisplayNameFactionAdjective), nameof(DisplayNameFactionAdjective.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
    internal static class FactionAdjectiveDisplayPatch
    {
        internal const string Scope = SocialRoleDisplayPatch.TitleScope + ".FactionAdjective";

        private static void AddAdjective(GetDisplayNameEvent display, string raw, int order)
            => display.AddAdjective(display.ForSort ? raw : ClassicInterfaceText.Find(Scope, raw) ?? raw, order);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddAdjective)),
                AccessTools.DeclaredMethod(typeof(FactionAdjectiveDisplayPatch), nameof(AddAdjective)));
    }

    [HarmonyPatch(typeof(SpindleNegotiation), nameof(SpindleNegotiation.FireEvent), new[] { typeof(Event) })]
    internal static class SpindleCouncilDisplayPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.SpindleCouncil";
        private const string Menu = "QudL10n.DialogueFaction.FirstCouncil";
        private static readonly int[] MenuOffsets = { 0xB2, 0xBA, 0xC2, 0xCA, 0xD2, 0x12F, 0x211, 0x26C, 0x347, 0x3A2 };
        private static readonly (int Output, string Key, bool Pieces)[] Notices = {
            (0x449, "DelegateAddress", true),
            (0x4DE, "Heirloom", true),
            (0x504, "DelegateBetrayed", false),
            (0x676, "Accuse", true),
            (0x6BD, "React", true),
        };

        internal static string Choice(string original) => ClassicInterfaceText.Find(Menu, original) ?? original;

        internal static string Join(string[] parts, string key)
        {
            string reason = key == "Accuse" ? NativeParameterReplacers.StripRoundMarks(parts[5]).TrimEnd('.', '。') : null;
            string frame = ClassicInterfaceText.Find(Scope, reason is "缘由已无人记得" or "做了件如今已无人记得的事" ? "AccuseUnknown" : key);
            if (frame == null)
                return string.Concat(parts);
            var message = frame.StartReplace();
            if (key is "DelegateAddress" or "Heirloom")
            {
                message.SetArgument("faction", CombatNoticeText.Reference(parts[1]));
                if (key == "DelegateAddress")
                    message.SetArgument("address", NativeParameterReplacers.StripRoundMarks(parts[3]));
                else
                    message.SetArgument("heirloom", CombatNoticeText.Reference(parts[3]));
            }
            else
            {
                message.SetArgument("speaker", CombatNoticeText.Reference(parts[1]))
                    .SetArgument("other", CombatNoticeText.Reference(parts[3]));
                if (key == "Accuse")
                    message.SetArgument("reason", reason);
            }
            return message.ToString();
        }

        internal static string Betrayal(string prefix, string faction, string suffix)
            => CharacterSheetText.Frame(Scope, "DelegateBetrayed", ("faction", CombatNoticeText.Reference(faction)))
                ?? string.Concat(prefix, faction, suffix);

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            var offsets = FixedNoticePatch.StockOffsets(stock);
            var show = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            var stockPopups = Enumerable.Range(0, stock.Count).Where(i => stock[i].Calls(show)).ToArray();
            var popups = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(show)).ToArray();
            if (stockPopups.Length != popups.Length)
                return code;
            var concatArray = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var concatThree = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var edits = new Dictionary<int, CodeInstruction>();
            var replacements = new List<(int Index, MethodInfo Method)>();
            foreach (var (output, key, pieces) in Notices)
            {
                int ordinal = Array.FindIndex(stockPopups, i => offsets[i] == output);
                if (ordinal < 0)
                    return code;
                int at = popups[ordinal] - show.GetParameters().Length;
                if (at < 0 || !code[at].Calls(pieces ? concatArray : concatThree) || !PlaceNameGenerationPatch.Unlabelled(code[at]))
                    return code;
                if (pieces)
                    edits.Add(at, new CodeInstruction(OpCodes.Ldstr, key));
                replacements.Add((at, AccessTools.Method(typeof(SpindleCouncilDisplayPatch), pieces ? nameof(Join) : nameof(Betrayal))));
            }
            var menu = MenuOffsets.Select(offset => Array.IndexOf(offsets, offset))
                .Where(i => i >= 0 && stock[i].opcode == OpCodes.Ldstr).Select(i => (string)stock[i].operand).ToArray();
            if (menu.Length != MenuOffsets.Length)
                return code;
            var choices = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].opcode == OpCodes.Ldstr && menu.Contains(code[i].operand as string)).ToArray();
            if (!choices.Select(i => code[i].operand as string).SequenceEqual(menu)
                || choices.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i + 1])))
                return code;
            foreach (int i in choices)
                edits.Add(i + 1, CodeInstruction.Call(typeof(SpindleCouncilDisplayPatch), nameof(Choice)));
            foreach (var (at, method) in replacements)
                code[at].operand = method;
            foreach (var edit in edits.OrderByDescending(pair => pair.Key))
                code.Insert(edit.Key, edit.Value);
            return code;
        }
    }

    [HarmonyPatch(typeof(WaterRitualBegin), nameof(WaterRitualBegin.HandleEvent), new[] { typeof(EnterElementEvent) })]
    internal static class WaterRitualFailurePatch
    {
        private const string Scope = "QudL10n.DialogueFaction.WaterRitual.Begin";
        private const string Distance = " to perform the water ritual.";
        private const string Liquid = " to begin the ritual.";

        private static string Render(string prefix, string value, string suffix)
        {
            bool distance = suffix == Distance;
            return CharacterSheetText.Frame(Scope, distance ? "TooFar" : "NeedLiquid",
                (distance ? "speaker" : "liquid", CombatNoticeText.Reference(value))) ?? string.Concat(prefix, value, suffix);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(concat)
                && (code[i - 1].LoadsConstant(Distance) || code[i - 1].LoadsConstant(Liquid))).ToArray();
            if (sites.Length == 2)
                foreach (int i in sites)
                    code[i].operand = AccessTools.Method(typeof(WaterRitualFailurePatch), nameof(Render));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class WaterRitualDisplayPatch
    {
        private const string Scope = "QudL10n.DialogueFaction.WaterRitual";
        private const string Journal = "QudL10n.QuestJournal.WaterRitual";
        private const string Narration = "QudL10n.RightPanelLog.WaterRitual";
        private const string Cooking = Scope + ".CookingOffer";
        private const string MentalMessage = Narration + ".MentalMutationMessage";

        private static readonly Type[] CostTags = {
            typeof(WaterRitualBuySecret), typeof(WaterRitualJoinParty), typeof(WaterRitualNephilimPacify), typeof(WaterRitualTinkeringRecipe),
        };

        private static readonly (Type Owner, Type Event, int Offset, string Hook)[] Sites = {
            (typeof(WaterRitualBuyItem), typeof(EnteredElementEvent), 0x91, nameof(Gift)),
            (typeof(WaterRitualBuySecret), typeof(EnteredElementEvent), 0x3B, nameof(NoSecrets)),
            (typeof(WaterRitualSellSecret), typeof(EnteredElementEvent), 0x3B, nameof(NoReputation)),
            (typeof(WaterRitualJoinParty), typeof(EnteredElementEvent), 0x6C, nameof(Joined)),
            (typeof(WaterRitualGainMutation), typeof(EnteredElementEvent), 0x6A, nameof(MutationLesson)),
            (typeof(WaterRitualRandomMutation), typeof(EnteredElementEvent), 0x37, nameof(Incompatible)),
            (typeof(WaterRitualSkillPoint), typeof(EnteredElementEvent), 0x43, nameof(SkillStory)),
            (typeof(WaterRitualTinkeringRecipe), typeof(EnteredElementEvent), 0xA6, nameof(CraftMod)),
            (typeof(WaterRitualTinkeringRecipe), typeof(PrepareTextEvent), 0x3C, nameof(ModOffer)),
            (typeof(WaterRitualRecord), typeof(BeginConversationEvent), 0x5E, nameof(Hermit)),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.HandleEvent), new[] { typeof(DisplayTextEvent) });
            yield return AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.PerformRitual));
            yield return AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.AddAccomplishment));
            yield return AccessTools.DeclaredMethod(typeof(WaterRitualNephilimPacify), nameof(WaterRitualNephilimPacify.TryGiveCircle));
            yield return AccessTools.DeclaredMethod(typeof(WaterRitualCookingRecipe), nameof(WaterRitualCookingRecipe.HandleEvent), new[] { typeof(PrepareTextEvent) });
            foreach (var owner in CostTags)
                yield return AccessTools.DeclaredMethod(owner, nameof(IConversationPart.HandleEvent), new[] { typeof(GetChoiceTagEvent) });
            foreach (var pair in Sites.Select(site => (site.Owner, site.Event)).Distinct())
                yield return AccessTools.DeclaredMethod(pair.Owner, nameof(IConversationPart.HandleEvent), new[] { pair.Event });
        }

        private static bool Summary(DisplayTextEvent e)
        {
            if (ClassicInterfaceText.Find(Scope, "Summary") is not string frame)
                return false;
            var faction = WaterRitual.RecordFaction;
            string target = faction.Visible ? "{{C|" + CombatNoticeText.Reference(faction.GetFormattedName()) + "}}"
                : CombatNoticeText.Reference(The.Speaker.GetReferenceDisplayName(Stripped: true, WithIndefiniteArticle: true));
            int reputation = faction.CurrentReputation;
            string source = faction.Visible
                ? The.Speaker.T(Stripped: true, WithoutTitles: true, Short: true, BaseOnly: true) : "对方";
            e.Text.Append(frame.StartReplace().SetArgument("target", target)
                .SetArgument("reputation", reputation).SetArgument("source", CombatNoticeText.Reference(source))
                .SetArgument("available", WaterRitual.Record.totalFactionAvailable).ToString());
            return true;
        }

        private static string Opening(string[] parts)
            => CharacterSheetText.Frame(Narration, "Ritual", ("liquid", parts[1]), ("speaker", parts[3])) ?? string.Concat(parts);

        private static string Shared(string[] parts)
            => CharacterSheetText.Frame(Journal, "Shared", ("liquid", parts[1]), ("speaker", parts[3])) ?? string.Concat(parts);

        private static string Mural(string[] parts)
            => CharacterSheetText.Frame(Journal, "Mural", ("historyName", "=name="), ("liquid", parts[3]), ("speakerName", parts[5]))
                ?? string.Concat(parts);

        private static string Gospel(string[] parts)
            => CharacterSheetText.Frame(Journal, string.IsNullOrEmpty(parts[5]) ? "GospelNoFaction" : "Gospel",
                ("domain", parts[1]), ("historyName", "=name="), ("factionName", CombatNoticeText.Reference(parts[5])), ("speakerName", parts[7]))
                ?? string.Concat(parts);

        private static string Cost(string[] parts)
            => CharacterSheetText.Frame(Scope, "Cost", ("lowlight", parts[1]), ("numeric", parts[3]), ("cost", parts[5]))
                ?? string.Concat(parts);

        private static string SpeakerNotice(string scope, string key, params (string Name, string Value)[] arguments)
        {
            if (!QuestText.IsChinese)
                return null;
            var speaker = ("speaker", CombatNoticeText.Name(The.Speaker));
            return CharacterSheetText.Frame(scope, key, arguments.Prepend(speaker).ToArray());
        }

        private static string Gift(string actor, string infix, string item, string suffix, WaterRitualBuyItem ritual)
            => QuestText.IsChinese && ritual.Item != null
                ? SpeakerNotice(Narration + ".Gift", "Gift", ("item", ritual.Item.GetDisplayName())) ?? string.Concat(actor, infix, item, suffix)
                : string.Concat(actor, infix, item, suffix);

        private static string NoSecrets(string actor, string suffix)
            => SpeakerNotice(Scope, "NoSecrets") ?? string.Concat(actor, suffix);

        private static string NoReputation(string actor, string suffix)
            => SpeakerNotice(Scope, "NoReputation") ?? string.Concat(actor, suffix);

        private static string Joined(string actor, string suffix)
            => SpeakerNotice(Narration + ".Joined", "Joined") ?? string.Concat(actor, suffix);

        private static string Circle(string prefix, string item, string suffix, GameObject circle)
            => QuestText.IsChinese && circle != null
                ? CharacterSheetText.Frame(Narration + ".Circle", "Received", ("item", circle.GetDisplayName())) ?? string.Concat(prefix, item, suffix)
                : string.Concat(prefix, item, suffix);

        private static string Hermit(string prefix, string hermit, string suffix, WaterRitualRecord record)
            => QuestText.IsChinese
                ? CharacterSheetText.Frame(Narration + ".Hermit", "Bothered", ("objectName1", CreatureNoticeText.VisibleName(record.ParentObject)))
                    ?? string.Concat(prefix, hermit, suffix)
                : string.Concat(prefix, hermit, suffix);

        private static string MutationLesson(string[] parts)
            => SpeakerNotice(Narration + ".MutationLesson", "Mutation", ("mutation", parts[3])) ?? string.Concat(parts);

        private static string Incompatible(string prefix, string category, string suffix)
            => ClassicInterfaceText.Find(Scope + ".MutationCategory", category) is string translated
                ? CharacterSheetText.Frame(Scope, "Incompatible", ("category", translated)) ?? string.Concat(prefix, category, suffix)
                : string.Concat(prefix, category, suffix);

        private static string CannotMutate(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;
        private static string MentalNarration(string raw) => ClassicInterfaceText.Find(MentalMessage, raw) ?? raw;
        private static string MutationName(MutationEntry entry, WaterRitualRandomMutation ritual)
            => ClassicInterfaceText.Find(MentalMessage, ritual.Message) != null
                ? NativeParameterReplacers.StripRoundMarks(entry.GetDisplayName(false)) : entry.Name;
        private static string CookingOffer(string raw)
        {
            if (ClassicInterfaceText.Find(Cooking, raw) is string translated)
                return translated;
            const string prefix = "What a savory smell! Teach me to cook the favorite dish of ";
            const string suffix = ".\n";
            if (!QuestText.IsChinese || raw == null || !raw.StartsWith(prefix, StringComparison.Ordinal)
                || !raw.EndsWith(suffix, StringComparison.Ordinal))
                return raw;
            string village = raw.Substring(prefix.Length, raw.Length - prefix.Length - suffix.Length);
            return CharacterSheetText.Frame(Cooking, "Village", ("villageName", PlaceText.Present(village))) ?? raw;
        }

        private static string SkillStory(string prefix, string speaker, string suffix)
            => SpeakerNotice(Narration + ".SkillStory", "Story") ?? string.Concat(prefix, speaker, suffix);

        private static string ModOffer(string prefix, string infix, string suffix, WaterRitualTinkeringRecipe ritual)
            => CharacterSheetText.Frame(Scope, "ModOffer", ("mod", TinkeringSchematicDisplayPatch.SchematicName(ritual.Data)))
                ?? string.Concat(prefix, infix, suffix);

        private static string CraftMod(string actor, string infix, string mod, string suffix, WaterRitualTinkeringRecipe ritual)
            => SpeakerNotice(Narration + ".Craft", "Mod", ("mod", TinkeringSchematicDisplayPatch.SchematicName(ritual.Data)))
                ?? string.Concat(actor, infix, mod, suffix);

        private static string CraftItem(string actor, string infix, string item, string suffix, GameObject sample)
        {
            if (QuestText.IsChinese && sample != null)
            {
                string name = sample.GetDisplayName(Visible: true, IncludeImplantPrefix: true);
                name = QuestText.BlueprintName(sample.Blueprint, name);
                string localized = SpeakerNotice(Narration + ".Craft", "Item", ("item", name));
                if (localized != null)
                    return localized;
            }
            return string.Concat(actor, infix, item, suffix);
        }

        private static string PluralItem(string item)
            => QuestText.IsChinese && !string.IsNullOrEmpty(item) && item.Any(c => c >= '\u3400' && c <= '\u9fff')
                ? item : Grammar.Pluralize(item);

        private static string BuildOffer(GameObject sample)
        {
            bool plural = sample.IsPluralIfKnown;
            string original = sample.DisplayNameOnlyDirect;
            string display = QuestText.BlueprintName(sample.Blueprint, original);
            return plural || display != original ? display : PluralItem(original);
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var host = typeof(WaterRitualDisplayPatch);
            var owner = original.DeclaringType;
            var ev = original.GetParameters().FirstOrDefault()?.ParameterType;
            var edits = new List<(int Index, CodeInstruction Instruction)>();

            int At(int offset) => Array.IndexOf(offsets, offset);
            void Bind(int offset, string hook, CodeInstruction argument = null)
            {
                int at = At(offset);
                var method = AccessTools.DeclaredMethod(host, hook);
                if (at < 0 || code[at].operand is not MethodInfo prior || prior.DeclaringType != typeof(string)
                    || prior.Name != nameof(string.Concat) || !prior.GetParameters().Select(p => p.ParameterType)
                        .SequenceEqual(method.GetParameters().Take(method.GetParameters().Length - (argument != null ? 1 : 0)).Select(p => p.ParameterType)))
                    return;
                if (argument != null)
                    edits.Add((at, argument.MoveLabelsFrom(code[at])));
                code[at].operand = method;
            }

            if (ev == typeof(DisplayTextEvent) && owner == typeof(WaterRitual))
            {
                int tail = At(0x103);
                if (code.Any(op => op.LoadsConstant("\n\n{{C|-----}}\n{{y|Your reputation with ")) && tail >= 0 && code[tail].IsLdarg(0))
                {
                    var complete = generator.DefineLabel();
                    code[tail].labels.Add(complete);
                    code.InsertRange(0, new[] {
                        CodeInstruction.LoadArgument(1), CodeInstruction.Call(host, nameof(Summary)),
                        new CodeInstruction(OpCodes.Brtrue, complete),
                    });
                }
                return code;
            }
            if (owner == typeof(WaterRitual))
            {
                if (original.Name == nameof(WaterRitual.PerformRitual))
                    Bind(0x56, nameof(Opening));
                else
                {
                    Bind(0x77, nameof(Shared));
                    Bind(0xB7, nameof(Mural));
                    Bind(0x14E, nameof(Gospel));
                }
            }
            if (owner == typeof(WaterRitualNephilimPacify) && ev == null)
            {
                int[] creators = Enumerable.Range(0, code.Count - 1).Where(i => code[i].operand is MethodInfo call
                    && call.DeclaringType == typeof(GameObject) && call.Name == nameof(GameObject.Create)
                    && call.ReturnType == typeof(GameObject) && code[i + 1].IsStloc()).ToArray();
                if (creators.Length == 1 && creators[0] + 1 < At(0x65))
                    Bind(0x65, nameof(Circle), CodeInstruction.LoadLocal(code[creators[0] + 1].LocalIndex()));
            }
            if (ev == typeof(GetChoiceTagEvent))
                Bind(0x4F, nameof(Cost));
            foreach (var site in Sites)
                if (site.Owner == owner && site.Event == ev)
                    Bind(site.Offset, site.Hook,
                        site.Hook is nameof(CraftMod) or nameof(ModOffer) or nameof(Gift) or nameof(Hermit)
                            ? CodeInstruction.LoadArgument(0) : null);
            if (owner == typeof(WaterRitualTinkeringRecipe) && ev == typeof(PrepareTextEvent))
            {
                int start = At(0x70), end = At(0x8A);
                var plural = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.IsPluralIfKnown));
                var name = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayNameOnlyDirect));
                if (start > 0 && end == start + 8 && code[start - 1].IsLdloc() && code[start].Calls(plural)
                    && code[start + 3].Calls(name) && code[end - 1].Calls(name)
                    && code.Skip(start).Take(end - start).All(op => op.blocks.Count == 0))
                {
                    code[start] = CodeInstruction.Call(host, nameof(BuildOffer)).MoveLabelsFrom(code[start]);
                    code.RemoveRange(start + 1, end - start - 1);
                }
            }
            else if (owner == typeof(WaterRitualTinkeringRecipe) && ev == typeof(EnteredElementEvent))
            {
                var sampleFactory = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) });
                int created = At(0xCB);
                if (created >= 0 && created + 1 < code.Count && code[created].Calls(sampleFactory) && code[created + 1].IsStloc())
                {
                    int sample = code[created + 1].LocalIndex();
                    if (original.GetMethodBody().LocalVariables[sample].LocalType == typeof(GameObject))
                        Bind(0x133, nameof(CraftItem), CodeInstruction.LoadLocal(sample));
                }
                var pluralize = AccessTools.Method(typeof(Grammar), nameof(Grammar.Pluralize), new[] { typeof(string) });
                foreach (var op in code.Where(op => op.Calls(pluralize)))
                    op.operand = AccessTools.DeclaredMethod(host, nameof(PluralItem));
            }
            if (owner == typeof(WaterRitualRandomMutation))
            {
                int message = At(0x6C);
                if (message > 0 && code[message].Calls(AccessTools.Method(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) })))
                    edits.Add((message, CodeInstruction.Call(host, nameof(MentalNarration)).MoveLabelsFrom(code[message])));
                int name = At(0x8C);
                if (name >= 0 && code[name].LoadsField(AccessTools.Field(typeof(IPartEntry), nameof(IPartEntry.Name))))
                {
                    edits.Add((name, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[name])));
                    code[name].opcode = OpCodes.Call;
                    code[name].operand = AccessTools.DeclaredMethod(host, nameof(MutationName));
                }
                int refusal = code.FindIndex(op => op.LoadsConstant("You can't be mutated."));
                if (refusal >= 0)
                    edits.Add((refusal + 1, CodeInstruction.Call(host, nameof(CannotMutate))));
            }
            if (owner == typeof(WaterRitualCookingRecipe))
            {
                var field = AccessTools.Field(owner, nameof(WaterRitualCookingRecipe.Text));
                var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
                int at = Enumerable.Range(1, code.Count - 1).SingleOrDefault(i => code[i - 1].LoadsField(field) && code[i].Calls(append));
                if (at > 0)
                    edits.Add((at, CodeInstruction.Call(host, nameof(CookingOffer)).MoveLabelsFrom(code[at])));
            }
            foreach (var edit in edits.OrderByDescending(edit => edit.Index))
                code.Insert(edit.Index, edit.Instruction);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LibraryDonationDisplayPatch
    {
        private const string Scope = "QudL10n.DialogueFaction.LibraryDonation";
        private const string Sheba = "Sheba Hagadias";
        private const string LibrarianTitle = "librarian of the Stilt";
        private static readonly HashSet<string> Fixed = new(StringComparer.Ordinal) {
            "Choose books to give.", "You have no books to give.",
            "You only have books you've marked important. Unmark any you wish to donate.", "{{g|[Give Books]}}",
        };

        private static readonly (int Offset, string Method, int Arity)[] Combinations = {
            (0xE9, nameof(BookChoice), 4), (0x29A, nameof(Journal), 4),
            (0x2F1, nameof(Mural), 1), (0x32D, nameof(Gospel), 1),
            (0x3C6, nameof(Commentary), 4), (0x3EC, nameof(Experience), 3),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(LibrarianGiveBook), nameof(LibrarianGiveBook.HandleEvent), new[] { typeof(GetChoiceTagEvent) });
            yield return AccessTools.DeclaredMethod(typeof(LibrarianGiveBook), nameof(LibrarianGiveBook.HandleEvent), new[] { typeof(EnterElementEvent) });
            yield return AccessTools.DeclaredMethod(typeof(MechanimistLibrarian), nameof(MechanimistLibrarian.Initialize));
        }

        private static string FixedText(string source) => ClassicInterfaceText.Find(Scope, source) ?? source;

        private static string LibrarianName(string name) => CombatNoticeText.Reference(name).Replace(Sheba, FixedText(Sheba));

        private static string BookChoice(string book, string prefix, string xp, string suffix)
            => CharacterSheetText.Frame(Scope, "BookChoice", ("book", NativeParameterReplacers.StripRoundMarks(book)), ("xp", xp))
                ?? string.Concat(book, prefix, xp, suffix);

        private static string Experience(string prefix, string xp, string suffix)
            => CharacterSheetText.Frame(Scope, "DonationXP", ("xp", xp)) ?? string.Concat(prefix, xp, suffix);

        private static string Journal(string librarian, string prefix, string title, string suffix)
            => CharacterSheetText.Frame(Scope, "Journal", ("librarianName", LibrarianName(librarian)),
                ("bookName", NativeParameterReplacers.StripRoundMarks(title))) ?? string.Concat(librarian, prefix, title, suffix);

        private static string Mural(string[] parts)
            => ClassicInterfaceText.Find(Scope, "Mural") is string frame
                ? frame.StartReplace().SetArgument("historyName", "=name=", Silent: true)
                    .SetArgument("librarianName", LibrarianName(parts[5]))
                    .SetArgument("bookName", NativeParameterReplacers.StripRoundMarks(parts[1])).ToString()
                : string.Concat(parts);

        private static string Gospel(string[] parts)
        {
            if (ClassicInterfaceText.Find(Scope, "Gospel") is not string frame)
                return string.Concat(parts);
            string species = CombatNoticeText.Reference(parts[1]);
            return frame.StartReplace().SetArgument("historyName", "=name=", Silent: true)
                .SetArgument("librarianName", FixedText(Sheba))
                .SetArgument("bookName", NativeParameterReplacers.StripRoundMarks(parts[3]))
                .SetArgument("species", string.IsNullOrEmpty(species) ? "" : "（" + species + "）").ToString();
        }

        private static string Commentary(string speaker, string prefix, string books, string suffix, List<GameObject> received)
        {
            string frame = ClassicInterfaceText.Find(Scope, received.Count == 0 ? "CommentaryNoBooks" : "Commentary");
            if (frame == null)
                return string.Concat(speaker, prefix, books, suffix);
            string list = NativeParameterReplacers.List(null, received.Select(book =>
                "「" + NativeParameterReplacers.StripRoundMarks(book.ShortDisplayNameSingle) + "」").ToArray());
            return frame.StartReplace().SetArgument("speaker", LibrarianName(CombatNoticeText.Name(The.Speaker)))
                .SetArgument("books", list).ToString();
        }

        internal static bool IsShebaDonation(string text)
        {
            string frame = ClassicInterfaceText.Find(Scope, "Journal");
            if (text == null || frame == null)
                return false;
            int title = frame.IndexOf("=bookName|reviewZhBookTitle=", StringComparison.Ordinal);
            if (title < 0)
                return false;
            string prefix = frame[..title].Replace("=librarianName=", FixedText(Sheba));
            string suffix = frame[(title + "=bookName|reviewZhBookTitle=".Length)..];
            return text.StartsWith(prefix, StringComparison.Ordinal) && text.EndsWith(suffix, StringComparison.Ordinal);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType == typeof(MechanimistLibrarian))
            {
                int[] description = Enumerable.Range(0, code.Count - 1).Where(i => code[i].opcode == OpCodes.Ldstr
                    && code[i].operand is string source && (source == LibrarianTitle || source.StartsWith("In the narthex of the Stilt,", StringComparison.Ordinal)))
                    .ToArray();
                if (description.Length == 2 && description.All(i => PlaceNameGenerationPatch.Unlabelled(code[i + 1])))
                    foreach (int index in description.Reverse())
                        code.Insert(index + 1, CodeInstruction.Call(typeof(LibraryDonationDisplayPatch), nameof(FixedText)));
                return code;
            }
            var offsets = FixedNoticePatch.StockOffsets(code);
            bool tag = original.GetParameters()[0].ParameterType == typeof(GetChoiceTagEvent);
            var choices = Enumerable.Range(0, code.Count - 1).Where(i => code[i].opcode == OpCodes.Ldstr
                && code[i].operand is string source && Fixed.Contains(source)).ToArray();
            if (choices.Length != (tag ? 1 : 3) || choices.Any(i => code[i + 1].blocks.Count != 0))
                return code;
            var updates = new List<(int Index, string Method)>();
            if (!tag)
                foreach (var (offset, method, arity) in Combinations)
                {
                    int i = Array.IndexOf(offsets, offset);
                    var types = arity == 1 ? new[] { typeof(string[]) } : Enumerable.Repeat(typeof(string), arity).ToArray();
                    if (i < 0 || !code[i].Calls(AccessTools.Method(typeof(string), nameof(string.Concat), types))
                        || !PlaceNameGenerationPatch.Unlabelled(code[i]))
                        return code;
                    updates.Add((i, method));
                }
            foreach (var (index, method) in updates)
                code[index].operand = AccessTools.Method(typeof(LibraryDonationDisplayPatch), method);
            foreach (var (index, method) in updates.AsEnumerable().Reverse())
                if (method == nameof(Commentary))
                    code.Insert(index, CodeInstruction.LoadLocal(8)); // Successfully transferred books in their original order.
            foreach (int index in choices.Reverse())
                code.Insert(index + 1, CodeInstruction.Call(typeof(LibraryDonationDisplayPatch), nameof(FixedText)));
            return code;
        }
    }

    [HarmonyPatch(typeof(PetEitherOr), nameof(PetEitherOr.ContainsAccomplishmentExclusion))]
    internal static class LibraryAccomplishmentExclusionPatch
    {
        private static void Postfix(string accomplishment, ref bool __result)
        {
            if (!__result && LibraryDonationDisplayPatch.IsShebaDonation(accomplishment))
                __result = true;
        }
    }

    [HarmonyPatch(typeof(KithAndKinFinale), nameof(KithAndKinFinale.Reward))]
    internal static class KithAndKinRewardPatch
    {
        private const string Scope = "QudL10n.LOC-001658";
        private const string Heading = "In return for your service, you receive:\n";
        private const string Mark = "〔第2轮〕";
        private static readonly string[] Scrap = { "failed energy relay x", "fried processing core x", "cracked robotics housing x" };

        private static string TranslateHeading(string heading)
            => QuestText.IsChinese && Strings.TryGetString(Scope, heading, out string text) && !string.IsNullOrEmpty(text)
                ? text : heading;

        private static string RenderScrap(string prefix, string count)
            => QuestText.IsChinese && Strings.TryGetString(Scope, prefix + "=count=", out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("count", count).ToString() : string.Concat(prefix, count);

        private static string Finish(string reward)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, Heading, out string heading)
                || string.IsNullOrEmpty(heading) || !reward.StartsWith(heading, StringComparison.Ordinal))
                return reward;
            int end = reward.TrimEnd('\r', '\n').Length;
            return end >= Mark.Length && string.CompareOrdinal(reward, end - Mark.Length, Mark, 0, Mark.Length) == 0
                ? reward : reward.Insert(end, Mark);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.AppendLine), new[] { typeof(string) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var integerText = AccessTools.Method(typeof(int), nameof(int.ToString), Type.EmptyTypes);
            var toString = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int[] headings = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].LoadsConstant(Heading) && code[i + 1].Calls(append)).ToArray();
            int[] displays = Enumerable.Range(0, code.Count - 8)
                .Where(i => code[i].Calls(toString) && code[i + 2].LoadsConstant("Sounds/UI/ui_notification")
                    && code[i + 8].Calls(popup)).ToArray();
            var scrapCalls = new List<int>();
            foreach (string prefix in Scrap)
            {
                int[] sites = Enumerable.Range(0, code.Count - 1)
                    .Where(i => code[i].LoadsConstant(prefix)).ToArray();
                if (sites.Length != 1)
                    return code;
                int call = sites[0] + (prefix == Scrap[2] ? 7 : 3);
                if (call + 1 >= code.Count || !code[call - 1].Calls(integerText)
                    || !code[call].Calls(concat) || !code[call + 1].Calls(append))
                    return code;
                scrapCalls.Add(call);
            }
            if (headings.Length != 1 || displays.Length != 1
                || !PlaceNameGenerationPatch.Unlabelled(code[headings[0] + 1])
                || !PlaceNameGenerationPatch.Unlabelled(code[displays[0] + 1]))
                return code;

            foreach (int call in scrapCalls)
                code[call].operand = AccessTools.Method(typeof(KithAndKinRewardPatch), nameof(RenderScrap));
            code.Insert(displays[0] + 1, CodeInstruction.Call(typeof(KithAndKinRewardPatch), nameof(Finish)));
            code.Insert(headings[0] + 1, CodeInstruction.Call(typeof(KithAndKinRewardPatch), nameof(TranslateHeading)));
            return code;
        }
    }

    [HarmonyPatch(typeof(ConversationsAPI), nameof(ConversationsAPI.chooseOneItem))]
    internal static class ConversationRewardTitlePatch
    {
        private const string Title = "Choose a reward";

        internal static string Translate(string original)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.LOC-013656", original, out string title)
                && !string.IsNullOrEmpty(title) ? title : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var picker = AccessTools.Method(typeof(Popup), nameof(Popup.PickOption));
            int[] titleSites = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].LoadsConstant(Title) && code[i + 1].opcode == OpCodes.Ldnull).ToArray();
            if (titleSites.Length == 1 && code.Skip(titleSites[0] + 1).Any(op => op.Calls(picker))
                && PlaceNameGenerationPatch.Unlabelled(code[titleSites[0] + 1]))
                code.Insert(titleSites[0] + 1, CodeInstruction.Call(typeof(ConversationRewardTitlePatch), nameof(Translate)));
            return code;
        }
    }

    [HarmonyPatch(typeof(ReceiveItem), nameof(ReceiveItem.HandleEvent), new[] { typeof(XRL.World.Conversations.EnteredElementEvent) })]
    internal static class ConversationItemReceiptPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.LOC-001683";
        private const string Receipt = "You receive =items.andList=!";

        private static bool TryFrame(out string frame)
        {
            frame = null;
            return QuestText.IsChinese && Strings.TryGetString(Scope, Receipt, out frame) && !string.IsNullOrEmpty(frame);
        }

        private static string ItemLabel(GameObject item)
            => TryFrame(out _) ? ChineseItemLabel(item) : item.an();

        internal static string ChineseItemLabel(GameObject item)
        {
            string name = NativeParameterReplacers.StripRoundMarks(item.GetDisplayName(Single: true, Short: true, SecondPerson: true));
            int count = item.Count;
            return count > 1 && Strings.TryGetString(Scope, "Item stack", out string frame)
                ? frame.StartReplace().SetArgument("name", name).SetArgument("count", count).ToString()
                : name;
        }

        private static string Render(string prefix, IReadOnlyList<string> items, bool serial, string suffix)
            => TryFrame(out string frame) ? frame.StartReplace().SetArgument("items", items).ToString()
                : string.Concat(prefix, Grammar.MakeAndList(items, serial), suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var picker = AccessTools.Method(typeof(Popup), nameof(Popup.PickGameObject));
            var articleName = AccessTools.Method(typeof(GameObject), nameof(GameObject.an));
            var readItem = AccessTools.PropertyGetter(typeof(List<GameObject>), "Item");
            var addLabel = AccessTools.Method(typeof(List<string>), nameof(List<string>.Add));
            var andList = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeAndList), new[] { typeof(IReadOnlyList<string>), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] titles = Enumerable.Range(0, code.Count - 8)
                .Where(i => code[i].LoadsConstant("Choose a reward") && code[i + 8].Calls(picker)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            int[] nameCalls = Enumerable.Range(21, code.Count - 22)
                .Where(i => code[i].Calls(articleName) && code[i + 1].Calls(addLabel)
                    && code[i - 21].Calls(readItem) && code[i - 20].LoadsConstant(int.MaxValue)
                    && code.Skip(i - 20).Take(21).All(PlaceNameGenerationPatch.Unlabelled)).ToArray();
            int[] receipts = Enumerable.Range(0, code.Count - 5)
                .Where(i => code[i].LoadsConstant("You receive ") && code[i + 3].Calls(andList)
                    && code[i + 4].LoadsConstant("!") && code[i + 5].Calls(concat)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 3])).ToArray();
            if (titles.Length != 1 || nameCalls.Length != 1 || receipts.Length != 1
                || titles[0] >= nameCalls[0] - 20 || nameCalls[0] >= receipts[0])
                return code;

            code[receipts[0] + 5].operand = AccessTools.Method(typeof(ConversationItemReceiptPatch), nameof(Render));
            code.RemoveAt(receipts[0] + 3);
            code.RemoveRange(nameCalls[0] - 20, 21);
            code.Insert(nameCalls[0] - 20, CodeInstruction.Call(typeof(ConversationItemReceiptPatch), nameof(ItemLabel)));
            code.Insert(titles[0] + 1, CodeInstruction.Call(typeof(ConversationRewardTitlePatch), nameof(ConversationRewardTitlePatch.Translate)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ConversationItemTransferPatch
    {
        private const string Actions = "QudL10n.DialogueFaction.Actions";
        private const string Transfers = "QudL10n.RightPanelLog.LOC-001687";
        private const string Missing = "=subject.T= =verb:do= not have =object.an=.";
        private const string CannotGive = "You cannot give ";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(TakeItem), nameof(TakeItem.Execute));
            yield return AccessTools.DeclaredMethod(typeof(TakeItem), nameof(TakeItem.HandleEvent), new[] { typeof(EnterElementEvent) });
        }

        private static string RenderMissing(string original, GameObject holder, GameObject item, bool stripColors)
        {
            string frame = original == Missing && item != null ? ClassicInterfaceText.Find(Actions, Missing) : null;
            return frame == null ? GameText.VariableReplace(original, holder, item, stripColors)
                : frame.StartReplace().SetArgument("holder", CombatNoticeText.Actor(holder))
                    .SetArgument("item", ConversationItemReceiptPatch.ChineseItemLabel(item)).ToString();
        }

        private static string RenderRefusal(string prefix, string name, string punctuation, GameObject item)
        {
            string frame = ClassicInterfaceText.Find(Actions, "CannotGive");
            return frame == null ? string.Concat(prefix, name, punctuation)
                : frame.StartReplace().SetArgument("item", ConversationItemReceiptPatch.ChineseItemLabel(item)).ToString();
        }

        private static string RenderTaken(string subject, string space, string name, string punctuation,
            GameObject recipient, GameObject item)
        {
            string frame = ClassicInterfaceText.Find(Transfers, "Taken");
            return frame == null ? string.Concat(subject, space, name, punctuation)
                : frame.StartReplace().SetArgument("recipient", CombatNoticeText.Actor(recipient))
                    .SetArgument("item", ConversationItemReceiptPatch.ChineseItemLabel(item)).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == nameof(TakeItem.HandleEvent))
            {
                var replace = AccessTools.Method(typeof(GameText), nameof(GameText.VariableReplace),
                    new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
                int[] sites = Enumerable.Range(0, code.Count - 4)
                    .Where(i => code[i].Calls(replace) && code[i + 4].Calls(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail))))
                    .ToArray();
                if (sites.Length == 1 && code.Any(op => op.LoadsConstant(Missing)))
                    code[sites[0]].operand = AccessTools.Method(typeof(ConversationItemTransferPatch), nameof(RenderMissing));
                return code;
            }

            var itemName = AccessTools.Method(typeof(GameObject), nameof(GameObject.t));
            var does = AccessTools.Method(typeof(GameObject), nameof(GameObject.Does));
            var concatThree = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var concatFour = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            int[] refusals = Enumerable.Range(0, code.Count - 25)
                .Where(i => code[i].LoadsConstant(CannotGive) && code[i + 1].IsLdloc()
                    && code[i + 23].Calls(itemName) && code[i + 24].LoadsConstant("!") && code[i + 25].Calls(concatThree))
                .ToArray();
            const int takenConcat = 50;
            int[] transfers = Enumerable.Range(1, code.Count - takenConcat - 1)
                .Where(i => code[i].LoadsConstant("take") && code[i - 1].IsLdloc() && code[i + 24].Calls(does)
                    && code[i + 25].LoadsConstant(" ") && code[i + 26].IsLdloc() && code[i + 48].Calls(itemName)
                    && code[i + 49].LoadsConstant(".") && code[i + takenConcat].Calls(concatFour))
                .ToArray();
            if (refusals.Length != 2 || transfers.Length != 1
                || refusals[1] >= transfers[0]
                || !PlaceNameGenerationPatch.Unlabelled(code[transfers[0] + takenConcat])
                || refusals.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i + 25])))
                return code;

            int take = transfers[0];
            code[take + takenConcat].operand = AccessTools.Method(typeof(ConversationItemTransferPatch), nameof(RenderTaken));
            code.InsertRange(take + takenConcat, new[] { new CodeInstruction(code[take - 1].opcode, code[take - 1].operand),
                new CodeInstruction(code[take + 26].opcode, code[take + 26].operand) });
            foreach (int i in refusals.Reverse())
            {
                code[i + 25].operand = AccessTools.Method(typeof(ConversationItemTransferPatch), nameof(RenderRefusal));
                code.Insert(i + 25, new CodeInstruction(code[i + 1].opcode, code[i + 1].operand));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(QuestHandler), nameof(QuestHandler.HandleEvent), new[] { typeof(GetChoiceTagEvent) })]
    internal static class ConversationQuestTagPatch
    {
        private static readonly HashSet<string> Tags = new HashSet<string>(StringComparer.Ordinal)
        {
            "{{W|[Accept Quest - level-based reward]}}",
            "{{W|[Accept Quest]}}",
            "{{W|[Complete Quest Step]}}",
            "{{W|[Complete Quest - level-based reward]}}",
            "{{W|[Complete Quest]}}",
        };

        private static void Postfix(QuestHandler __instance, GetChoiceTagEvent E, bool __result)
        {
            if (!__result && string.IsNullOrEmpty(__instance.Text) && E.Tag != null && Tags.Contains(E.Tag))
                E.Tag = ClassicInterfaceText.Find("QudL10n.DialogueFaction.Actions", E.Tag) ?? E.Tag;
        }
    }

    [HarmonyPatch(typeof(JoppaZealot), nameof(JoppaZealot.ZealotDeclaim), new[] { typeof(GameObject), typeof(bool) })]
    internal static class JoppaDeclaimDisplayPatch
    {
        private static string Particle(string prefix, string line, string suffix)
            => CharacterSheetText.Frame("QudL10n.DialogueFaction.JoppaDeclaim", "Particle", ("line", line))
                ?? string.Concat(prefix, line, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            for (int i = 3; i < code.Count; i++)
                if (code[i].Calls(concat) && code[i - 3].LoadsConstant("{{W|") && code[i - 1].LoadsConstant("}}"))
                    code[i].operand = AccessTools.DeclaredMethod(typeof(JoppaDeclaimDisplayPatch), nameof(Particle));
            return code;
        }
    }

    [HarmonyPatch(typeof(ScriptCallToArms), nameof(ScriptCallToArms.ShowWarning))]
    internal static class CallToArmsWarningPatch
    {
        private const string Context = "ScriptCallToArms Warnings3";
        internal const string Scope = "QudL10n.RightPanelLog.CallToArms.WarningName";
        internal const string Source = "Otho yells, '{{W|=name=! Come back here!}}'";

        private static string Warning(ReplaceBuilder builder, string original, string location, bool spammy)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet(Scope, Source, out string frame)
                ? frame.StartReplace().SetArgument("name", The.Game.PlayerName ?? "", Silent: true).ToString()
                : Strings.InlineLocalizationMatch(builder, original, location, spammy);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings.InlineLocalizationMatch),
                new[] { typeof(ReplaceBuilder), typeof(string), typeof(string), typeof(bool) });
            for (int i = 2; i < code.Count; i++)
                if (code[i].Calls(original) && code[i - 2].LoadsConstant(Context))
                    code[i].operand = AccessTools.DeclaredMethod(typeof(CallToArmsWarningPatch), nameof(Warning));
            return code;
        }
    }

    [HarmonyPatch(typeof(ScriptCallToArms), nameof(ScriptCallToArms.GenerateResultConversation))]
    internal static class CallToArmsReportPatch
    {
        private const string Scope = "ScriptCallToArms Result Conversation ";

        private static ReplaceBuilder Template(string context, string raw)
        {
            if (ClassicInterfaceText.Find(context, raw) is not string translated)
                return Strings._T(context, raw);
            if (context == Scope + "Damage Report")
                return translated.StartReplace();
            var builder = NativeParameterReplacers.StripRoundMarks(translated).StartReplace();
            return context == Scope + "Start" ? builder.SetArgument("player", The.Game.PlayerName) : builder;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(IComponent<Zone>), "_T", new[] { typeof(string), typeof(string) });
            for (int i = 2; i < code.Count; i++)
                if (code[i].Calls(lookup) && code[i - 2].operand is string context && context.StartsWith(Scope, StringComparison.Ordinal))
                    code[i].operand = AccessTools.DeclaredMethod(typeof(CallToArmsReportPatch), nameof(Template));
            return code;
        }
    }

    [HarmonyPatch(typeof(SixDayZealot), nameof(SixDayZealot.ZealotDeclaim), new[] { typeof(GameObject), typeof(bool) })]
    internal static class ZealotSpeechPatch
    {
        private const string Lines = "SixDayZealot Declamation";
        private const string Wrapper = "SixDayZealot Declamation Wrapper";
        private const string Frame = "The zealot yells {{W|'=speech='}}";
        private const string Mark = "〔第2轮〕";

        private static string Announcement(string prefix, string speech, string suffix)
            => QuestText.IsChinese && !string.IsNullOrEmpty(speech) && Strings.TryGetString(Lines, speech, out string line)
                && !string.IsNullOrEmpty(line) && Strings.TryGetString(Wrapper, Frame, out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("speech", line).ToString() : string.Concat(prefix, speech, suffix);

        private static string Particle(string prefix, string speech, string suffix)
            => QuestText.IsChinese && !string.IsNullOrEmpty(speech) && Strings.TryGetString(Lines, speech, out string line)
                && !string.IsNullOrEmpty(line)
                ? string.Concat(prefix, NativeParameterReplacers.StripRoundMarks(line), suffix, Mark)
                : string.Concat(prefix, speech, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] Sites(string prefix, string suffix) => Enumerable.Range(0, code.Count - 3)
                .Where(i => code[i].LoadsConstant(prefix) && code[i + 1].opcode == OpCodes.Ldloc_0
                    && code[i + 2].LoadsConstant(suffix) && code[i + 3].Calls(concat)).ToArray();
            int[] spoken = Sites("The zealot yells {{W|'", "'}}");
            int[] particles = Sites("{{W|", "}}");
            if (spoken.Length == 1 && particles.Length == 1)
            {
                code[spoken[0] + 3].operand = AccessTools.Method(typeof(ZealotSpeechPatch), nameof(Announcement));
                code[particles[0] + 3].operand = AccessTools.Method(typeof(ZealotSpeechPatch), nameof(Particle));
            }
            return code;
        }
    }
}
