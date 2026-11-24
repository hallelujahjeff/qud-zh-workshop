namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.CharacterBuilds.Qud;
    using XRL.CharacterBuilds.Qud.UI;
    using XRL.Language;
    using XRL.World;

    internal static class ChargenDisplayText
    {
        private const string Scope = "HallelujahJeff.QudZh.Chargen";

        internal static string Show(string key, string source)
            => QuestText.IsChinese && Strings.TryGetString(Scope, Scope + ":" + key + source, out string value)
                && !string.IsNullOrEmpty(value) ? value : source;

        internal static string Choice(BasePronounProvider row, string source)
            => row == null || row.Generated || string.IsNullOrEmpty(source)
                ? source : Show(row is Gender ? "Gender:" : "Pronoun:", source);
    }

    [HarmonyPatch]
    internal static class ChargenSelectionDisplayPatch
    {
        private static readonly MethodInfo Genders = AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(QudCustomizeCharacterModuleWindow), nameof(QudCustomizeCharacterModuleWindow.OnChooseGenderAsync)));
        private static readonly MethodInfo Pronouns = AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(QudCustomizeCharacterModuleWindow), nameof(QudCustomizeCharacterModuleWindow.OnChoosePronounSetAsync)));

        private static IEnumerable<MethodBase> TargetMethods()
            => new[] { Genders, Pronouns }.Where(method => method != null);

        private static IEnumerable<string> Display<T>(IEnumerable<T> rows, Func<T, string> original)
            where T : BasePronounProvider
            => QuestText.IsChinese
                ? rows.Select(row => ChargenDisplayText.Choice(row, original(row)))
                : rows.Select(original);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var rowType = original == Genders ? typeof(Gender) : typeof(PronounSet);
            var sites = code.Where(instruction => instruction.operand is MethodInfo target
                && target.DeclaringType == typeof(Enumerable) && target.Name == nameof(Enumerable.Select)
                && target.IsGenericMethod && target.GetGenericArguments().SequenceEqual(new[] { rowType, typeof(string) })
                && target.GetParameters()[1].ParameterType == typeof(Func<,>).MakeGenericType(rowType, typeof(string))).ToArray();
            if (sites.Length == 2)
            {
                var display = AccessTools.Method(typeof(ChargenSelectionDisplayPatch), nameof(Display)).MakeGenericMethod(rowType);
                foreach (var site in sites)
                    site.operand = display;
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ChargenSelectedLabelPatch
    {
        private static readonly MethodInfo GenderLabel = AccessTools.PropertyGetter(
            typeof(QudCustomizeCharacterModule), nameof(QudCustomizeCharacterModule.genderName));

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            GenderLabel,
            AccessTools.PropertyGetter(typeof(QudCustomizeCharacterModule), nameof(QudCustomizeCharacterModule.pronounSetName)),
        };

        private static void Postfix(QudCustomizeCharacterModule __instance, MethodBase __originalMethod, ref string __result)
        {
            var data = __instance.data;
            BasePronounProvider row = __originalMethod == GenderLabel ? (BasePronounProvider)data?.gender : data?.pronounSet;
            __result = ChargenDisplayText.Choice(row, __result);
        }
    }

    [HarmonyPatch(typeof(QudBuildSummaryModule), nameof(QudBuildSummaryModule.GetSummaryBlock))]
    internal static class ChargenBodySummaryPatch
    {
        private static string Body(string source) => source == "Humanoid" ? ChargenDisplayText.Show("Body:", source) : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getTag = AccessTools.Method(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.GetTag),
                new[] { typeof(string), typeof(string) });
            int[] sites = Enumerable.Range(2, code.Count - 2).Where(index => code[index].Calls(getTag)
                && code[index - 2].opcode == OpCodes.Ldstr && code[index - 2].operand as string == "BodyDisplayName").ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(ChargenBodySummaryPatch), nameof(Body)));
            return code;
        }
    }
}
