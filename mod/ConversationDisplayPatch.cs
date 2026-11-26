namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL.Language;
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
