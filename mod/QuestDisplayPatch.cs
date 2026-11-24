using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Text;
using XRL.World.Text.Delegates;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    internal static class QuestText
    {
        internal const string Scope = "HallelujahJeff.QudZh.Quests";
        internal const string QuestAlias = "hallelujahjeffQudZhQuest";
        private const string RetryPrefix = "Reclamation, attempt #";
        private const string DefeatPrefix = "Defeat ";

        internal static bool IsChinese => LanguageLoader.ActiveLanguage == "zh";

        private static string Part(string value) => value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value;

        private static bool TryText(string key, out string value)
        {
            value = null;
            return Strings.TryGetString(Scope, Scope + ":" + key, out value) && !string.IsNullOrEmpty(value);
        }

        internal static string Title(Quest quest, string source)
        {
            if (!IsChinese || quest.ID == null || source == null)
                return source;
            if (TryText("title:" + Part(quest.ID) + source, out string title))
                return title;
            if (quest.ID == "Reclamation" && source.StartsWith(RetryPrefix, StringComparison.Ordinal)
                && int.TryParse(source.Substring(RetryPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int attempt)
                && attempt > 0 && TryText("title:" + Part(quest.ID) + quest.ID, out title)
                && TryText("RetryTitle", out string template))
                return template.StartReplace().SetArgument("title", title, Silent: true)
                    .SetArgument("attempt", attempt, Silent: true).ToString();
            return source;
        }

        internal static string StepName(Quest quest, QuestStep step, string source)
        {
            if (!IsChinese || quest.ID == null || step.ID == null || source == null)
                return source;
            if (TryText("step:" + Part(quest.ID) + Part(step.ID) + source, out string name))
                return name;
            if (quest.ID == "Reclamation" && (step.ID == "Warleader1" || step.ID == "Warleader2"
                || step.ID == "Warleader3" || step.ID == "Warleader4")
                && source.StartsWith(DefeatPrefix, StringComparison.Ordinal) && source.Length > DefeatPrefix.Length
                && source != "Defeat =name=" && TryText("Warleader", out string template))
                return template.StartReplace().SetArgument("name", source.Substring(DefeatPrefix.Length), Silent: true).ToString();
            return source;
        }

        internal static string StepBody(string source, Quest quest, QuestStep step)
        {
            return IsChinese && source != null && quest.ID != null && step.ID != null
                && TryText("body:" + Part(quest.ID) + Part(step.ID) + source, out string body) ? body : source;
        }

        internal static string Notice(string original, Quest quest, QuestStep step, string key)
        {
            if (!IsChinese || !TryText("notice:" + key, out string template))
                return original;
            var builder = template.StartReplace().SetArgument("quest", quest.DisplayName, Silent: true);
            if (step != null)
                builder.SetArgument("step", StepName(quest, step, step.Name), Silent: true);
            return builder.ToString();
        }

        internal static ReplaceBuilder CarryQuest(ReplaceBuilder builder, Quest quest)
            => IsChinese ? builder.SetArgument(QuestAlias, quest, Silent: true) : builder;
    }

    [HarmonyPatch(typeof(Quest), nameof(Quest.DisplayName), MethodType.Getter)]
    internal static class QuestTitlePatch
    {
        private static void Postfix(Quest __instance, ref string __result)
        {
            if (!QuestText.IsChinese || __instance.Name == null || __result != "{{W|" + __instance.Name + "}}")
                return;
            string name = QuestText.Title(__instance, __instance.Name);
            if (name != __instance.Name)
                __result = "{{W|" + name + "}}";
        }
    }

    [HarmonyPatch(typeof(QuestReplacers), nameof(QuestReplacers.StepName),
        new Type[] { typeof(VariableContext), typeof(QuestStep) })]
    internal static class QuestStepNamePatch
    {
        private static void Postfix(VariableContext Context, QuestStep Step, ref string __result)
        {
            if (QuestText.IsChinese && Context.Invocation.Aliases?.TryGetValue(QuestText.QuestAlias, out int index) == true
                && Context.Invocation.Arguments[index] is Quest quest)
                __result = QuestText.StepName(quest, Step, __result);
        }
    }

    [HarmonyPatch]
    internal static class QuestNoticePatch
    {
        private static readonly Dictionary<string, (string Anchor, string Key, bool HasStep)> Rules =
            new Dictionary<string, (string, string, bool)>
            {
                [nameof(Quest.ShowStartPopup)] = ("You have received a new quest, ", "Start", false),
                [nameof(Quest.ShowFailPopup)] = ("You have failed the quest ", "Fail", false),
                [nameof(Quest.ShowFailStepPopup)] = ("You have failed the step, {{R|", "FailStep", true),
                [nameof(Quest.ShowFinishPopup)] = ("You have completed the quest ", "Finish", false),
            };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var rule in Rules)
                yield return AccessTools.Method(typeof(Quest), rule.Key,
                    rule.Value.HasStep ? new[] { typeof(QuestStep) } : Type.EmptyTypes);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var rule = Rules[original.Name];
            var code = new List<CodeInstruction>(instructions);
            int first = -1;
            int text = -1;
            int popup = -1;
            for (int i = 0; i < code.Count; i++)
            {
                var instruction = code[i];
                if (instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, rule.Anchor))
                {
                    Require(first == -1, original);
                    first = i;
                }
                if (instruction.opcode != OpCodes.Call || !(instruction.operand is MethodInfo call))
                    continue;
                if (first >= 0 && call.DeclaringType == typeof(string) && call.Name == nameof(string.Concat))
                {
                    Require(text == -1 && popup == -1, original);
                    text = i;
                }
                if (call.DeclaringType == typeof(Popup) && call.Name == nameof(Popup.Show))
                {
                    Require(popup == -1 && i > text && text >= 0, original);
                    popup = i;
                }
            }
            Require(first >= 0 && text > first && popup > text, original);
            code.InsertRange(text + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(rule.HasStep ? OpCodes.Ldarg_1 : OpCodes.Ldnull),
                new CodeInstruction(OpCodes.Ldstr, rule.Key),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.Notice)))
            });
            return code;
        }

        private static void Require(bool matched, MethodBase method)
        {
            if (!matched)
                throw new InvalidOperationException("QudZh: unrecognized quest popup display path: " + method.Name);
        }
    }

    [HarmonyPatch(typeof(QuestLog), nameof(QuestLog.GetLinesForQuest))]
    internal static class QuestLogPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new Type[] { typeof(string), typeof(object), typeof(bool) });
            var text = AccessTools.Field(typeof(QuestStep), nameof(QuestStep.Text));
            int argument = -1;
            int body = -1;
            for (int i = 1; i < code.Count; i++)
            {
                if (i >= 3 && code[i].Calls(set) && code[i - 3].opcode == OpCodes.Ldstr
                    && Equals(code[i - 3].operand, "step") && code[i - 2].IsLdloc()
                    && code[i - 1].opcode == OpCodes.Ldc_I4_0)
                {
                    if (argument != -1)
                        throw new InvalidOperationException("QudZh: ambiguous QuestLog step argument.");
                    argument = i;
                }
                if (code[i].LoadsField(text) && code[i - 1].IsLdloc())
                {
                    if (body != -1)
                        throw new InvalidOperationException("QudZh: ambiguous QuestLog step body.");
                    body = i;
                }
            }
            if (argument == -1 || body <= argument)
                throw new InvalidOperationException("QudZh: QuestLog display sites do not match the supported game version.");

            // Insert after established calls/loads, preserving the original instructions and their labels.
            code.InsertRange(body + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(code[body - 1].opcode, code[body - 1].operand),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.StepBody)))
            });
            code.InsertRange(argument + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.CarryQuest)))
            });
            return code;
        }
    }
}
