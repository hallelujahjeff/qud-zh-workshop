namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using HarmonyLib;
    using XRL.Language;
    using XRL.UI;
    using XRL.World.Conversations;
    using XRL.World.Conversations.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(ConversationXMLBlueprint), "LoadTextFromTranslation")]
    internal static class ConversationDisplayPatch
    {
        private const string Scope = "HallelujahJeff.QudZh.Conversation";

        private static bool Prefix(ConversationXMLBlueprint Blueprint, BuildContext Context)
        {
            if (!QuestText.IsChinese || string.IsNullOrWhiteSpace(Blueprint.Text))
                return true;
            string path = "Conversation " + Context.AssemblePathID();
            string key = Scope + ":" + QuestText.Part(path) + Blueprint.Text;
            if (!Strings.TryGetString(Scope, key, out string text) || string.IsNullOrEmpty(text))
                return true;
            Blueprint.Text = Context.Text.Clear().Append(text).Unindent().ToString();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ClassicConversationControlsPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.DeclaredMethod(typeof(ConversationUI), nameof(ConversationUI.RenderClassic)),
            AccessTools.DeclaredMethod(typeof(ConversationUI), nameof(ConversationUI.RenderBox)),
        };

        private static string More(string raw) => ClassicInterfaceText.Find("QudL10n.DialogueFaction.Classic", raw) ?? raw;

        private static string Trade(string prefix, string button, string suffix)
        {
            string display = QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.DialogueFaction.Actions", "Trade", ("button", button)) : null;
            return display == null ? string.Concat(prefix, button, suffix) : NativeParameterReplacers.StripRoundMarks(display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var patch = typeof(ClassicConversationControlsPatch);
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (original.Name == nameof(ConversationUI.RenderBox) && i > 0
                    && op.Calls(concat) && code[i - 1].LoadsConstant("}} - Trade "))
                    op.operand = AccessTools.DeclaredMethod(patch, nameof(Trade));
                yield return op;
                if (original.Name == nameof(ConversationUI.RenderClassic) && op.LoadsConstant("{{W|<more...>}}"))
                    yield return CodeInstruction.Call(patch, nameof(More));
            }
        }
    }

    [HarmonyPatch(typeof(TextInsert), nameof(TextInsert.Insert))]
    internal static class PilgrimSpeechPatch
    {
        private static string Present(string raw) => ClassicInterfaceText.Find("QudL10n.DialogueFaction.Pilgrim", raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.Field(typeof(TextInsert), nameof(TextInsert.Text));
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var insert = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Insert), new[] { typeof(int), typeof(string) });
            for (int i = 0; i < code.Count; i++)
            {
                yield return code[i];
                if (i + 1 < code.Count && code[i].LoadsField(text) && (code[i + 1].Calls(append) || code[i + 1].Calls(insert)))
                    yield return CodeInstruction.Call(typeof(PilgrimSpeechPatch), nameof(Present));
            }
        }
    }
}
