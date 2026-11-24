namespace HallelujahJeff.QudZhWorkshopProbe
{
    using HarmonyLib;
    using XRL.Language;
    using XRL.World.Conversations;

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
}
