namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HasVariableReplacer(Lang = "zh")]
    public static class FoodDisplayReplacers
    {
        [VariableReplacer(new[] { "foodStatus" })]
        public static string FoodStatus(VariableContext context, Stomach stomach) => stomach.FoodStatus();

        [VariableReplacer(new[] { "waterStatus" })]
        public static string WaterStatus(VariableContext context, Stomach stomach) => stomach.WaterStatus();

        [VariablePostProcessor(new[] { "reviewZhFoodMessage" })]
        public static string FoodMessage(VariableContext context) => FlavorLine(context.Value.ToString());

        [VariablePostProcessor(new[] { "reviewZhStatusClause" })]
        public static string StatusClause(VariableContext context) => Status(context.Value.ToString());

        private static bool Punctuation(char value) => value is '!' or '?' or '.' or '！' or '？' or '。';

        private static int ContentEnd(string text)
        {
            int end = text.Length;
            while (end >= 2 && text[end - 2] == '}' && text[end - 1] == '}')
                end -= 2;
            return end;
        }

        internal static string Status(string source)
        {
            string text = NativeParameterReplacers.StripRoundMarks(source).TrimEnd();
            int end = ContentEnd(text);
            return end > 0 && Punctuation(text[end - 1]) ? text.Remove(end - 1, 1) : text;
        }

        internal static string FlavorLine(string source)
        {
            string text = NativeParameterReplacers.StripRoundMarks(source).TrimEnd();
            if (text.EndsWith(".", StringComparison.Ordinal))
            {
                int end = ContentEnd(text[..^1]);
                if (end > 0 && Punctuation(text[end - 1]))
                    text = text[..^1];
            }
            return text.Length == 0 ? "" : text + "\n";
        }
    }

    [HarmonyPatch]
    internal static class FoodAndMenuDisplayPatch
    {
        private const string Flavor = "QudL10n.RightPanelLog.FoodFlavor";
        private const string BlueprintFlavor = "HallelujahJeff.QudZh.FoodFlavor.";
        private const string DefaultFlavor = "That hits the spot!";
        private const string Unable = "You are unable to consume food.";
        private const string Reluctant = "You're not hungry enough to bring ";
        private const string ReluctantKey = "You're not hungry enough to bring =actor.itself= to eat that.";
        private const string VersionScope = "MainMenu Version Label";
        private const string VersionKey = "=marketing==postfix=\n{{K|build =core=}}";
        private const string BuildPrefix = "\n{{K|build ";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Food), nameof(Food.HandleEvent), new[] { typeof(InventoryActionEvent) }),
            AccessTools.DeclaredMethod(typeof(Qud.UI.MainMenu), nameof(Qud.UI.MainMenu.Show)),
        };

        private static string Translate(string scope, string key, string original)
            => QuestText.IsChinese && Strings.TryGetString(scope, key, out string display) ? display : original;

        private static string RawFlavor(string source, Food food)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            int split = source.IndexOf('~');
            string first = split < 0 ? source : source[..split];
            string blueprint = food.ParentObject.Blueprint;
            string scope = first == DefaultFlavor ? "QudL10n Food Default Message"
                : blueprint == "Enigma Snail Corpse" ? Flavor : BlueprintFlavor + blueprint;
            if (!Strings.TryGetString(scope, first, out string text))
                return source;
            return split < 0 ? text : text + source[split..];
        }

        private static string Meal(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 9 || parts[0] != "You eat " || parts[2] != ".\n"
                || parts[4] != "You are now {{|" || parts[6] != "}} and {{|" || parts[8] != "}}."
                || !Strings.TryGetString("QudL10n.RightPanelLog.FoodResult", "Body", out string frame))
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("foodName", parts[1], Silent: true)
                .SetArgument("flavor", FoodDisplayReplacers.FlavorLine(parts[3]), Silent: true)
                .SetArgument("hunger", FoodDisplayReplacers.Status(parts[5]), Silent: true)
                .SetArgument("hydration", FoodDisplayReplacers.Status(parts[7]), Silent: true).ToString();
        }

        private static string NoStomach(string original) => Translate("QudL10n.ItemEquipment.Interaction.Food", Unable, original);
        private static string NotHungry(string original) => Translate("QudL10n.LOC-014689", ReluctantKey, original);

        private static string VersionLabel(string original)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(VersionScope, VersionKey, out string template))
                return original;
            string marketing = XRLGame.MarketingVersion.ToString();
            int build = original.IndexOf(BuildPrefix, StringComparison.Ordinal);
            if (build < marketing.Length || !original.StartsWith(marketing, StringComparison.Ordinal)
                || !original.EndsWith("}}", StringComparison.Ordinal))
                return original;
            return template.StartReplace().SetArgument("marketing", marketing, Silent: true)
                .SetArgument("postfix", original[marketing.Length..build], Silent: true)
                .SetArgument("core", original[(build + BuildPrefix.Length)..^2], Silent: true).ToString();
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(FoodAndMenuDisplayPatch);
            if (original.DeclaringType == typeof(Qud.UI.MainMenu))
            {
                var version = AccessTools.Field(typeof(Qud.UI.MainMenu), "versionText");
                int text = code.FindIndex(op => op.LoadsField(version));
                int set = text < 0 ? -1 : code.FindIndex(text + 1, op => op.operand is MethodInfo method && method.Name == "SetText"
                    && method.GetParameters().LastOrDefault()?.ParameterType == typeof(string));
                if (set > text && PlaceNameGenerationPatch.Unlabelled(code[set]))
                    code.Insert(set, CodeInstruction.Call(host, nameof(VersionLabel)));
                return code;
            }

            int meal = code.FindIndex(op => op.LoadsConstant("You eat "));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int join = meal < 0 ? -1 : code.FindIndex(meal + 1, op => op.Calls(concat));
            int flavor = code.FindIndex(op => op.LoadsField(AccessTools.Field(typeof(Food), nameof(Food.Message)))) + 1;
            int unable = code.FindIndex(op => op.LoadsConstant(Unable)) + 1;
            int reluctance = code.FindIndex(op => op.LoadsConstant(Reluctant));
            var concat3 = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int refusal = reluctance < 0 ? -1 : code.FindIndex(reluctance + 1, op => op.Calls(concat3)) + 1;
            if (join < 0 || new[] { join, flavor, unable, refusal }.Any(i => i <= 0 || !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            code[join] = CodeInstruction.Call(host, nameof(Meal));
            var edits = new[] {
                (flavor, new[] { new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(host, nameof(RawFlavor)) }),
                (unable, new[] { CodeInstruction.Call(host, nameof(NoStomach)) }),
                (refusal, new[] { CodeInstruction.Call(host, nameof(NotHungry)) }),
            };
            foreach (var (index, codeToInsert) in edits.OrderByDescending(edit => edit.Item1))
                code.InsertRange(index, codeToInsert);
            return code;
        }
    }
}
