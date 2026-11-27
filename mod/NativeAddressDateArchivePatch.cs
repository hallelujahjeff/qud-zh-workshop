namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL.Language;
    using XRL.Rules;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(CalendarReplacers), nameof(CalendarReplacers.FullDate),
        new[] { typeof(VariableContext), typeof(DateTime) })]
    internal static class ReviewedFullDateArchivePatch
    {
        private static bool Prefix(VariableContext Context, DateTime Time)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh"))
                return true;
            Context.Value.Append(Time.ToString("f", CultureInfo.GetCultureInfo("zh-CN")));
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.FormalAddressTerm))]
    internal static class FormalAddressArchivePatch
    {
        private static void Postfix(ref string __result)
        {
            if (QuestText.IsChinese)
                __result = __result?.ToLowerInvariant() switch
                {
                    "friend" => "朋友",
                    "friends" => "朋友们",
                    "buck" => "雄鹿",
                    "my doe" => "鹿姑娘",
                    "hartind" => "哈廷德",
                    _ => __result,
                };
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.ADamageSource))]
    internal static class ReviewedDamageSourceArchivePatch
    {
        private static bool Prefix(VariableContext Context, GameObject Object, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh")
                || Object.GetStringProperty("PlayerCopy") == "true" && Object.HasProperty("PlayerCopyDescription"))
                return true;
            __result = NativeChineseReplacers.Name(Context, Object);
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.SiblingTerm))]
    internal static class SiblingAddressArchivePatch
    {
        private static void Postfix(ref string __result)
        {
            if (QuestText.IsChinese)
                __result = __result?.ToLowerInvariant() switch
                {
                    "sib" or "sibling" => "同胞",
                    "sibs" or "siblings" => "同胞们",
                    "brother" => "兄弟",
                    "brothers" => "兄弟们",
                    "sister" => "姐妹",
                    "sisters" => "姐妹们",
                    _ => __result,
                };
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.OffspringTerm))]
    internal static class OffspringAddressArchivePatch
    {
        private static void Postfix(ref string __result)
        {
            if (QuestText.IsChinese)
                __result = __result?.ToLowerInvariant() switch
                {
                    "child" => "孩子",
                    "children" => "孩子们",
                    "son" => "儿子",
                    "sons" => "儿子们",
                    "daughter" => "女儿",
                    "daughters" => "女儿们",
                    _ => __result,
                };
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.ShortMarkov))]
    internal static class ReviewedShortMarkovArchivePatch
    {
        private static void Postfix(VariableContext Context)
        {
            if (QuestText.IsChinese && Context.HasParameter("reviewZh") && !UrnGenerationArchivePatch.UseRawBinding)
            {
                int maxWords = Context.Parameters.Count > 0 && int.TryParse(Context.Parameters[0], out int count) ? count : 12;
                Context.SetState(MarkovConversationText.ReviewedSeedLimit, maxWords);
            }
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.GlotrotWord))]
    internal static class GlotrotVoiceArchivePatch
    {
        private static bool Prefix(VariableContext Context)
        {
            if (!QuestText.IsChinese)
                return true;
            Context.Value.Append(Stat.RandomCosmetic(1, 100) <= 70 ? '嗯' : '咯');
            Context.Value.Append('嗯', Stat.RandomCosmetic(3, 11));
            return false;
        }
    }

    [HarmonyPatch(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateEskhindRoadDirection))]
    internal static class EskhindRoadDirectionArchivePatch
    {
        private static void Postfix(ref string __result)
        {
            if (QuestText.IsChinese)
                __result = __result switch
                {
                    "north" => Directions.GetExpandedDirection("N"),
                    "east" => Directions.GetExpandedDirection("E"),
                    "south" => Directions.GetExpandedDirection("S"),
                    "west" => Directions.GetExpandedDirection("W"),
                    _ => __result,
                };
        }
    }

    [HarmonyPatch]
    internal static class ApparentSpeciesArchivePatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameObjectReplacers), nameof(GameObjectReplacers.ApparentSpecies));
            yield return AccessTools.DeclaredMethod(typeof(GameObjectReplacers), nameof(GameObjectReplacers.Species));
        }

        private static string Display(string raw, VariableContext context)
            => context.HasParameter("reviewZh") ? ClassicInterfaceText.Find("QudNativeReview Apparent Species", raw) ?? raw : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var sites = Enumerable.Range(0, code.Count).Where(index => code[index].Calls(append)).ToArray();
            if (sites.Length == 1)
            {
                int site = sites[0];
                code.Insert(site, CodeInstruction.Call(typeof(ApparentSpeciesArchivePatch), nameof(Display)));
                code.Insert(site, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[site + 1]));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.DefinitePossessiveItem),
        new[] { typeof(VariableContext), typeof(GameObject), typeof(GameObject) })]
    internal static class ReviewedPossessiveItemArchivePatch
    {
        private static bool Prefix(VariableContext Context, GameObject Possessor, GameObject Item, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh"))
                return true;
            if (Possessor == Item)
            {
                __result = NativeChineseReplacers.Name(Context, Item);
                return false;
            }

            bool withoutTitles = !Context.HasParameter("withTitles");
            string owner = Item.HasProperName ? "" : Possessor.IsPlayer() && Grammar.AllowSecondPerson
                ? Possessor.GetPronounProvider().Plural ? "你们的" : "你的"
                : Possessor.GetDisplayName(WithoutTitles: withoutTitles, Short: true) + "的";
            __result = owner + Item.GetDisplayName(IncludeAdjunctNoun: Context.HasParameter("includeAdjunctNoun") ? true : (bool?)null,
                AsIfKnown: Context.HasParameter("asIfKnown"), WithoutTitles: withoutTitles, Short: true);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ReviewedBlueprintNameArchivePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameObjectBlueprintReplacers), nameof(GameObjectBlueprintReplacers.DisplayName));
            yield return AccessTools.DeclaredMethod(typeof(GameObjectBlueprintReplacers), nameof(GameObjectBlueprintReplacers.DisplayNamePossessive));
        }

        private static string Display(string raw, GameObjectBlueprint blueprint)
            => ClassicInterfaceText.Find("QudNativeReview Item Name " + blueprint.Name, raw) ?? raw;

        private static string Possessive(string word)
        {
            if (!QuestText.IsChinese || !word.Any(c => c >= '\u3400' && c <= '\u9fff'))
                return word;
            int end = word.Length;
            while (end >= 2 && word[end - 2] == '}' && word[end - 1] == '}')
                end -= 2;
            if (end > 0 && word[end - 1] == '\'')
                return word[..(end - 1)] + "的" + word[end..];
            if (end >= 2 && word[end - 2] == '\'' && word[end - 1] == 's')
                return word[..(end - 2)] + "的" + word[end..];
            return word;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var name = AccessTools.DeclaredMethod(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.DisplayName), Type.EmptyTypes);
            var sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i - 1].IsLdarg(1) && code[i].Calls(name)).ToArray();
            if (sites.Length != 2)
                return code;
            if (original.Name == nameof(GameObjectBlueprintReplacers.DisplayNamePossessive))
            {
                var possessive = AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.MakePossessive), new[] { typeof(string) });
                int sink = code.FindIndex(op => op.Calls(possessive));
                if (sink <= sites[1])
                    return code;
                code.Insert(sink + 1, CodeInstruction.Call(typeof(ReviewedBlueprintNameArchivePatch), nameof(Possessive)));
            }
            foreach (int site in sites.Reverse())
            {
                code.Insert(site + 1, CodeInstruction.Call(typeof(ReviewedBlueprintNameArchivePatch), nameof(Display)));
                code.Insert(site + 1, CodeInstruction.LoadArgument(1));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class CureLiquidArchivePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateGlotrotCure1));
            yield return AccessTools.DeclaredMethod(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateGlotrotCure2));
            yield return AccessTools.DeclaredMethod(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateGlotrotCure3));
            yield return AccessTools.DeclaredMethod(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateIronshankCure));
            yield return AccessTools.DeclaredMethod(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateMonochromeCure));
        }

        private static void Postfix(ref string __result)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(__result) && LiquidVolume.GetLiquid(__result.AsSpan()) is { } liquid)
                __result = NativeParameterReplacers.StripRoundMarks(ColorUtility.StripFormatting(liquid.GetName()));
        }
    }

    [HarmonyPatch(typeof(GameStateReplacers), nameof(GameStateReplacers.GameStateVillageZeroName))]
    internal static class VillageZeroNameArchivePatch
    {
        private static string Display(string raw)
            => PlaceText.Present(raw) is string place && place != raw ? place
                : ClassicInterfaceText.Find("QudL10n.SystemUI.SavedLocation", raw) ?? raw;

        private static void Postfix(ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__result))
                return;
            string text = Display(__result);
            int prefix = __result.IndexOf('|') + 1;
            if (text == __result && prefix > 3 && __result.StartsWith("{{", StringComparison.Ordinal)
                && __result.EndsWith("}}", StringComparison.Ordinal))
            {
                string body = __result[prefix..^2];
                string display = Display(body);
                if (display != body)
                    text = __result[..prefix] + display + "}}";
            }
            if (text != __result)
                __result = NativeParameterReplacers.StripRoundMarks(text);
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.CommandKeyShort))]
    internal static class ShortCommandKeyArchivePatch
    {
        internal static bool TryAvailabilityLabel(string binding, out string display)
        {
            string key = binding switch
            {
                null or "" or "{{K|<nothing bound to this command>}}" => "Unbound",
                "NEEDUICONTEXT" => "NeedUIContext",
                _ => null,
            };
            string label = ClassicInterfaceText.Find("QudL10n.Keybind.Availability", key);
            display = label == null ? null : Markup.Color("K", label);
            return display != null;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var binding = AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(ControlManager.InputDeviceType), typeof(bool) });
            var sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(binding) && code[i + 1].IsStloc()).ToArray();
            if (sites.Length != 1 || code[sites[0] + 1].blocks.Count != 0)
                return code;

            int store = sites[0] + 1;
            var original = generator.DefineLabel();
            var localized = generator.DeclareLocal(typeof(string));
            code[store].labels.Add(original);
            code.InsertRange(store, new[] {
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldloca, localized),
                CodeInstruction.Call(typeof(ShortCommandKeyArchivePatch), nameof(TryAvailabilityLabel)),
                new CodeInstruction(OpCodes.Brfalse, original),
                new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldloc, localized),
                new CodeInstruction(OpCodes.Ret),
            });
            return code;
        }
    }
}
