namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Text;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World.Parts;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.CommandKey))]
    internal static class LongCommandKeyArchivePatch
    {
        internal static bool TryDisplay(string binding, bool allBindings, out string display)
        {
            if (ShortCommandKeyArchivePatch.TryAvailabilityLabel(binding, out display))
                return true;
            if (QuestText.IsChinese && allBindings && binding != null && binding.Contains("{{y|or}}"))
            {
                display = Markup.Color("keybind", binding.Replace("{{y|or}}", "{{y|或}}"));
                return true;
            }
            return false;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var binding = AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(ControlManager.InputDeviceType), typeof(bool) });
            var sites = Enumerable.Range(1, code.Count - 2).Where(i => code[i].Calls(binding)
                && code[i - 1].IsLdloc() && code[i + 1].IsStloc()).ToArray();
            if (sites.Length != 1 || code[sites[0] + 1].blocks.Count != 0)
                return code;

            int call = sites[0];
            int store = call + 1;
            var original = generator.DefineLabel();
            var localized = generator.DeclareLocal(typeof(string));
            code[store].labels.Add(original);
            code.InsertRange(store, new[] {
                new CodeInstruction(OpCodes.Dup),
                CodeInstruction.LoadLocal(code[call - 1].LocalIndex()),
                new CodeInstruction(OpCodes.Ldloca, localized),
                CodeInstruction.Call(typeof(LongCommandKeyArchivePatch), nameof(TryDisplay)),
                new CodeInstruction(OpCodes.Brfalse, original),
                new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldloc, localized),
                new CodeInstruction(OpCodes.Ret),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(NumberReplacers), nameof(NumberReplacers.Things),
        new[] { typeof(VariableContext), typeof(int), typeof(string), typeof(string) })]
    internal static class ReviewedQuillNumberArchivePatch
    {
        private static bool Prefix(VariableContext Context, int Number, string Singular, string Plural)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZhQuills"))
                return true;
            string noun = Number == 1 ? Singular : Plural ?? Grammar.Pluralize(Singular);
            Context.Value.Append(Number).Append(" 根").Append(noun);
            return false;
        }
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.Obfuscate))]
    internal static class MarkovObfuscationArchivePatch
    {
        private static void Prefix(VariableContext Context, out string __state)
            => __state = QuestText.IsChinese && Context.TryGetState<int>(MarkovConversationText.ReviewedSeedLimit, out _)
                ? Context.Value.ToString() : null;

        private static void Postfix(VariableContext Context, string __state)
        {
            if (string.IsNullOrEmpty(__state) || Context.Value.Length != __state.Length
                || !MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus))
                return;
            string display = MarkovSentenceText.PresentLimited(corpus, __state,
                Context.GetState(MarkovConversationText.ReviewedSeedLimit, 0));
            if (display == __state || display.Length == 0)
                return;
            int bodyLength = display.IndexOf('\n');
            if (bodyLength < 0)
                bodyLength = display.Length;
            var damaged = new StringBuilder(display);
            for (int index = 0; index < __state.Length && bodyLength > 0; index++)
            {
                if (__state[index] == Context.Value[index])
                    continue;
                int offset = (int)((long)index * bodyLength / __state.Length);
                if (damaged[offset] is >= '\u3400' and <= '\u9fff')
                    damaged[offset] = Context.Value[index];
            }
            Context.Value.Rebase(damaged.ToString());
        }
    }
}
