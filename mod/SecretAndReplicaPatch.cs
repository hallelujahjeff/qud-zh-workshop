namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.Liquids;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations.Parts;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Quests.GolemQuest;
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
        private const string Cloning = "Two golems, each with one-third HP";

        private static void Postfix(GameObjectUnitAggregate __instance, ref string __result)
        {
            if (__result == "+50 to all resists")
                __result = ClassicInterfaceText.Find("QudL10n.QuestJournal.GolemRules", __result) ?? __result;
            else if (QuestText.IsChinese && __result == Cloning && __instance.Units?.Count == 2
                && __instance.Units[0] is GameObjectAttributeUnit { Attribute: "Hitpoints", Value: -66, Percent: true } hp
                && hp.GetType() == typeof(GameObjectAttributeUnit) && __instance.Units[1]?.GetType() == typeof(GameObjectCloneUnit))
                __result = ClassicInterfaceText.Find("QudL10n.TMP-G300-007-CLONING-AGGREGATE", Cloning) ?? __result;
        }
    }

    [HarmonyPatch(typeof(GameObjectMetachromeUnit), nameof(GameObjectMetachromeUnit.GetDescription))]
    internal static class GolemArmamentDescriptionPatch
    {
        internal const string EquippedScope = "QudL10n.LOC-006749";
        internal const string EquippedFrame = "Equipped with =equipment.exactPluralDisplayName=";

        private static string Equipped(string prefix, GameObjectBlueprint equipment)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet(EquippedScope, EquippedFrame, out string frame)
                ? frame.StartReplace().SetArgument("equipment", equipment).ToString()
                : prefix + Grammar.Pluralize(equipment.DisplayName());

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var display = AccessTools.DeclaredMethod(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.DisplayName), Type.EmptyTypes);
            var plural = AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.Pluralize), new[] { typeof(string) });
            var join = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var sites = Enumerable.Range(0, code.Count - 4).Where(i => code[i].LoadsConstant("Equipped with ")
                && code[i + 1].IsLdloc() && code[i + 2].Calls(display) && code[i + 3].Calls(plural)
                && code[i + 4].Calls(join) && PlaceNameGenerationPatch.Unlabelled(code[i + 2])
                && PlaceNameGenerationPatch.Unlabelled(code[i + 3]) && PlaceNameGenerationPatch.Unlabelled(code[i + 4])).ToArray();
            if (sites.Length == 1)
            {
                int call = sites[0] + 2;
                code[call] = CodeInstruction.Call(typeof(GolemArmamentDescriptionPatch), nameof(Equipped));
                code.RemoveRange(call + 1, 2);
            }
            return code;
        }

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
            if (!QuestText.IsChinese || ForSort || Base == null || Base != Object?.Render?.DisplayName)
                return;
            if (Object.Blueprint == "Eskhind" && Base == "Hindriarch Esk")
                Base = ClassicInterfaceText.Find("QudL10n.QuestJournal.BeyLah", Base) ?? Base;
            else if (Object.IntProperty?.ContainsKey("GolemChassis") == true)
                Base = ClassicInterfaceText.Find("QudL10n.QuestJournal.GolemChassis", Base) ?? Base;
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

    internal static class GeneratedBlueprintText
    {
        internal static string Name(string blueprint, string raw)
            => blueprint == null ? raw
                : ClassicInterfaceText.Compact("QudL10n.ItemEquipment.GeneratedName.Blueprint." + blueprint, raw);
    }

    [HarmonyPatch(typeof(GolemQuestSelection), nameof(GolemQuestSelection.ProcessDescription))]
    internal static class GolemFinishedDescriptionPatch
    {
        private const string Scope = "QudL10n.QuestJournal.GolemDescription";

        private static string Template(string original) => ClassicInterfaceText.Find(Scope, original) ?? original;

        private static string SkillName(IPartEntry skill)
            => QuestText.IsChinese ? ClassicInterfaceText.Find(Scope + ".Skill." + skill.Class, skill.Name)
                ?? skill.BaseDisplayName ?? skill.Name : Grammar.Pluralize(skill.Name.ToLowerInvariant());

        private static string SkillSnippet(IPartEntry skill)
            => ClassicInterfaceText.Compact(Scope + ".Skill." + skill.Class, skill.Snippet);

        private static string SavedName(GameObject source, string key, string fallback)
        {
            string name = source.GetStringProperty(key, fallback);
            if (!QuestText.IsChinese || string.IsNullOrEmpty(name))
                return name;
            return key switch {
                "AtzmusSourceDisplayName" => GeneratedBlueprintText.Name(source.GetStringProperty("AtzmusSourceBlueprint"), name),
                "HamsaDisplayName" => GeneratedBlueprintText.Name(source.GetStringProperty("HamsaBlueprint"), name),
                _ => name,
            };
        }

        private static string RandomName(GameObjectBlueprint blueprint)
            => GeneratedBlueprintText.Name(blueprint.Name, blueprint.DisplayName());

        private static string WithArticle(string article, string name) => QuestText.IsChinese ? name : article + name;

        private static string Features(IReadOnlyList<string> features, bool capitalize)
        {
            if (!QuestText.IsChinese)
                return Grammar.MakeTheList(features, capitalize);
            string localized = ClassicInterfaceText.Find(Scope + ".Features", string.Join(",", features));
            return NativeParameterReplacers.List(null, localized == null ? features : localized.Split(','));
        }

        private static string Liquid(BaseLiquid liquid)
            => ClassicInterfaceText.Compact(Scope + ".Liquid." + liquid.Blueprint.Name, liquid.Name);

        private static string DefaultLiquid(string original)
            => ClassicInterfaceText.Compact(Scope + ".Liquid.Water", original);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var skill = AccessTools.Field(typeof(IPartEntry), nameof(IPartEntry.Name));
            var snippet = AccessTools.Field(typeof(IPartEntry), nameof(IPartEntry.Snippet));
            var lower = AccessTools.Method(typeof(string), nameof(string.ToLowerInvariant));
            var plural = AccessTools.Method(typeof(Grammar), nameof(Grammar.Pluralize), new[] { typeof(string) });
            var shortText = AccessTools.Field(typeof(Description), nameof(Description._Short));
            var substitutions = new Dictionary<MethodInfo, string> {
                [AccessTools.Method(typeof(GameObject), nameof(GameObject.GetStringProperty))] = nameof(SavedName),
                [AccessTools.Method(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.DisplayName))] = nameof(RandomName),
                [AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) })] = nameof(WithArticle),
                [AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeTheList))] = nameof(Features),
                [AccessTools.PropertyGetter(typeof(BaseLiquid), nameof(BaseLiquid.Name))] = nameof(Liquid),
            };
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i + 2 < code.Count && op.LoadsField(skill) && code[i + 1].Calls(lower) && code[i + 2].Calls(plural)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1]) && PlaceNameGenerationPatch.Unlabelled(code[i + 2]))
                {
                    yield return CodeInstruction.Call(typeof(GolemFinishedDescriptionPatch), nameof(SkillName)).MoveLabelsFrom(op);
                    i += 2;
                    continue;
                }
                string helper = op.LoadsField(snippet) ? nameof(SkillSnippet) : null;
                if ((op.opcode == OpCodes.Call || op.opcode == OpCodes.Callvirt) && op.operand is MethodInfo method)
                    substitutions.TryGetValue(method, out helper);
                if (helper != null)
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(GolemFinishedDescriptionPatch), helper);
                }
                yield return op;
                if (op.LoadsField(shortText))
                    yield return CodeInstruction.Call(typeof(GolemFinishedDescriptionPatch), nameof(Template));
                if (op.LoadsConstant("water"))
                    yield return CodeInstruction.Call(typeof(GolemFinishedDescriptionPatch), nameof(DefaultLiquid));
            }
        }
    }

    [HarmonyPatch]
    internal static class DisguiseDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.GeneratedName.Disguise";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ModDisguise), nameof(ModDisguise.GetModificationDisplayName));
            yield return AccessTools.Method(typeof(ModDisguise), nameof(ModDisguise.GetInstanceDescription));
            yield return AccessTools.Method(typeof(ModDisguise), nameof(ModDisguise.HandleEvent), new[] { typeof(GetDisplayNameEvent) });
            yield return AccessTools.Method(typeof(ModDisguise), nameof(ModDisguise.BeingAppliedBy));
        }

        private static string Choice(string raw, string blueprint)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            if (raw == "creature")
                return ScopedStringLoadPatch.TryGet(Scope, raw, out string fallback)
                    ? NativeParameterReplacers.StripRoundMarks(fallback) : raw;
            if (string.IsNullOrEmpty(blueprint))
                return raw;
            if (ScopedStringLoadPatch.TryGet("QudL10n.ItemEquipment.GeneratedName.Blueprint." + blueprint, raw, out string reviewed))
                return NativeParameterReplacers.StripRoundMarks(reviewed);
            return ScopedStringLoadPatch.TryGet("QudNativeReview Item Name " + blueprint, raw, out string native)
                ? native : raw;
        }

        private static string Appearance(ModDisguise disguise)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(disguise.DisguiseBlueprint)
                && GameObjectFactory.Factory.Blueprints.TryGetValue(disguise.DisguiseBlueprint, out var blueprint))
                return GeneratedBlueprintText.Name(blueprint.Name, blueprint.GetPartParameter("Render", "DisplayName", Disguised.DefaultDisguiseName));
            return disguise.GetDisguiseAppearanceDescription();
        }

        private static string Clause(string original, string native, string context, bool spammy, ModDisguise disguise, GetDisplayNameEvent e)
        {
            if (QuestText.IsChinese && e.ForSort)
                return original;
            if (QuestText.IsChinese && GameObjectFactory.Factory.Blueprints.TryGetValue(disguise.DisguiseBlueprint, out var blueprint))
            {
                string raw = blueprint.GetPartParameter("Render", "DisplayName", "creature");
                string name = Choice(raw, blueprint.Name);
                return CharacterSheetText.Frame(Scope, "TargetClause", ("appearance", NativeParameterReplacers.StripRoundMarks(name))) ?? native;
            }
            return Strings.AssertLocalizationMatch(original, native, context, spammy);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var appearance = AccessTools.Method(typeof(ModDisguise), nameof(ModDisguise.GetDisguiseAppearanceDescription));
            var compare = AccessTools.Method(typeof(Strings), nameof(Strings.AssertLocalizationMatch),
                new[] { typeof(string), typeof(string), typeof(string), typeof(bool) });
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (op.Calls(appearance))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(DisguiseDisplayPatch), nameof(Appearance));
                }
                if (original.Name == nameof(ModDisguise.HandleEvent) && op.Calls(compare))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    op.operand = AccessTools.Method(typeof(DisguiseDisplayPatch), nameof(Clause));
                }
                yield return op;
                if (original.Name == nameof(ModDisguise.BeingAppliedBy) && i >= 2
                    && op.opcode == OpCodes.Ldelem_Ref && code[i - 1].LoadsConstant(1) && code[i - 2].IsLdloc())
                {
                    yield return code[i - 2].Clone();
                    yield return new CodeInstruction(OpCodes.Ldc_I4_0);
                    yield return new CodeInstruction(OpCodes.Ldelem_Ref);
                    yield return CodeInstruction.Call(typeof(DisguiseDisplayPatch), nameof(Choice));
                }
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
                JournalSultanNote _ => ("LOC-001701", "Sultan", "gospel",
                    SultanHistoryText.Present(story?.GetEventProperty("gospel"), story)),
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
