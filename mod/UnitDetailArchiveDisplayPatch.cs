namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using HarmonyLib;
    using XRL;
    using XRL.Blueprints;
    using XRL.Language;
    using XRL.World.Capabilities;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;
    using XRL.World.Units;

    [HarmonyPatch(typeof(GameObjectAttributeUnit), nameof(GameObjectAttributeUnit.GetDescription))]
    internal static class AttributeUnitDetailArchivePatch
    {
        private static void Postfix(GameObjectAttributeUnit __instance, ref string __result)
        {
            if (!QuestText.IsChinese)
                return;
            int amount = __instance.Value;
            string name = null;
            if (StatisticBlueprint.TryGet(__instance.Attribute, out var stat))
            {
                amount = stat.Inverse ? -amount : amount;
                name = stat.DisplayName;
            }
            bool all = __instance.Attribute == "*" || __instance.Attribute.EqualsNoCase("All");
            string key = (__instance.Percent ? "=amount.signed=% " : "=amount.signed= ")
                + (all ? "to all stats" : string.IsNullOrEmpty(name) ? "" : "=statName=");
            var text = Strings._T("GameObjectAttributeUnit Description", key).SetArgument("amount", amount, Silent: true);
            if (!all && !string.IsNullOrEmpty(name))
                text.SetArgument("statName", name, Silent: true);
            __result = text.ToString();
        }
    }

    [HarmonyPatch(typeof(GameObjectMutationUnit), nameof(GameObjectMutationUnit.GetDescription))]
    internal static class MutationUnitDetailArchivePatch
    {
        private static bool Prefix(GameObjectMutationUnit __instance, ref string __result)
        {
            if (!QuestText.IsChinese)
                return true;

            // Keep a translated display name out of the unit's stored identity.
            string name = __instance.Name;
            if (name is null)
                name = __instance.Entry?.GetDisplayName();
            else if (!name.IsNullOrEmpty() && __instance.Entry is MutationEntry entry && name == entry.Name)
                name = entry.GetDisplayName();
            if (name.IsNullOrEmpty() && !__instance.Class.IsNullOrEmpty())
            {
                try
                {
                    var mutation = __instance.Entry?.Mutation ?? Mutations.GetGenericMutation(__instance.Class);
                    name = mutation.GetDisplayName();
                    __instance.ShouldShowLevel = mutation.ShouldShowLevel();
                }
                catch
                {
                    name = "ERR:" + __instance.Class;
                }
            }

            if (!__instance.ShouldShowLevel)
                __result = name;
            else
                __result = Strings._T("GameObjectMutationUnit Description", "=mutationName= at level =level=")
                    .SetArgument("mutationName", name ?? "", Silent: true).SetArgument("level", __instance.Level, Silent: true).ToString();
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObjectReputationUnit), nameof(GameObjectReputationUnit.GetDescription))]
    internal static class ReputationUnitDetailArchivePatch
    {
        private static void Postfix(GameObjectReputationUnit __instance, ref string __result)
        {
            if (QuestText.IsChinese && __instance.Entry is { } faction
                && Strings.TryGetString("GameObjectReputationUnit Description", "=value.signed= reputation with =faction.formattedName=", out string template))
                __result = template.StartReplace().SetArgument("value", __instance.Value, Silent: true).SetArgument("faction", faction, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(GameObjectTieredArmorUnit), nameof(GameObjectTieredArmorUnit.GetDescription))]
    internal static class ArmorUnitDetailArchivePatch
    {
        private static void Postfix(GameObjectTieredArmorUnit __instance, ref string __result)
        {
            const string start = "Spawns with ";
            if (!QuestText.IsChinese || !__result.StartsWith(start, StringComparison.Ordinal))
                return;
            int tier = __result.IndexOf(" random pieces of ", start.Length, StringComparison.Ordinal);
            if (tier < 0)
                return;
            string key = start + "=amount=" + __result.Substring(tier);
            if (Strings.TryGetString("GameObjectTieredArmorUnit Description", key, out string template))
                __result = template.StartReplace().SetArgument("amount", __instance.Amount, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(SavingThrows), "SingleDesc")]
    internal static class SaveThrowDescriptionArchivePatch
    {
        private const string Scope = "Saving Throw Vs (_default_)";
        private const string Key = "=vs.saveThrowVersusDefault=";

        private static ReplaceBuilder NativeDefault(string context, string key) => key.StartReplace();

        private static string LocalizedFallback(string raw, string item)
            => QuestText.IsChinese ? Strings._T(Scope, Key).SetArgument("vs", item).ToString() : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            var cache = AccessTools.DeclaredMethod(typeof(SavingThrows), "SetVariantDescription");
            int start = code.FindIndex(op => op.LoadsConstant(Scope));
            int fallback = code.FindLastIndex(op => op.Calls(cache));
            if (start < 0 || fallback < start + 6 || !code[start + 1].LoadsConstant(Key) || !code[start + 2].Calls(lookup)
                || !code[fallback - 3].IsLdarg(0) || !code[fallback - 2].IsLdloc() || !code[fallback - 1].LoadsConstant(1)
                || !PlaceNameGenerationPatch.Unlabelled(code[fallback - 1]))
                return code;
            code[start + 2].operand = AccessTools.DeclaredMethod(typeof(SaveThrowDescriptionArchivePatch), nameof(NativeDefault));
            code.InsertRange(fallback - 1, new[] {
                CodeInstruction.LoadArgument(0),
                CodeInstruction.Call(typeof(SaveThrowDescriptionArchivePatch), nameof(LocalizedFallback)),
            });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class SaveThrowListDescriptionArchivePatch
    {
        private const string Scope = "Saving Throw Vs (List)";
        private const string Key = "=list.andList=";

        private static MethodBase TargetMethod()
            => AccessTools.DeclaredMethod(AccessTools.Inner(typeof(SavingThrows), "SaveBonusTypeDescription"), "Generate",
                new[] { typeof(string) });

        private static string Render(string context, string key, List<string> terms)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet(context, "List", out string frame)
                ? frame.StartReplace().SetArgument("list", terms, Silent: true).ToString()
                : Strings._T(context, key).SetArgument("list", terms).ToString();

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            var bind = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var render = AccessTools.DeclaredMethod(typeof(object), nameof(ToString), Type.EmptyTypes);
            int site = code.FindIndex(op => op.LoadsConstant(Scope));
            if (site < 0 || site + 7 >= code.Count || !code[site + 1].LoadsConstant(Key) || !code[site + 2].Calls(lookup)
                || !code[site + 3].LoadsConstant("list") || !code[site + 4].IsLdloc() || !code[site + 5].LoadsConstant(0)
                || !code[site + 6].Calls(bind) || !code[site + 7].Calls(render)
                || !code.Skip(site + 2).Take(6).All(PlaceNameGenerationPatch.Unlabelled))
                return code;

            var terms = code[site + 4];
            code.RemoveRange(site + 2, 6);
            code.InsertRange(site + 2, new[] {
                terms, CodeInstruction.Call(typeof(SaveThrowListDescriptionArchivePatch), nameof(Render)),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(StringReplacers), nameof(StringReplacers.SaveThrowVersusDefault))]
    internal static class SaveThrowReviewedWordPatch
    {
        private static bool Prefix(VariableContext Context, string String, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh"))
                return true;
            string display = String switch {
                "Poison" => "中毒",
                "Disease" => "疾病",
                "Stun" => "震慑",
                _ => null,
            };
            if (display == null)
                return true;
            __result = display;
            return false;
        }
    }
}
