namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations.Parts;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(KithAndKinFinale), nameof(KithAndKinFinale.Reward))]
    internal static class KithAndKinRewardPatch
    {
        private const string Scope = "QudL10n.LOC-001658";
        private const string Heading = "In return for your service, you receive:\n";
        private const string Mark = "〔第2轮〕";
        private static readonly string[] Scrap = { "failed energy relay x", "fried processing core x", "cracked robotics housing x" };

        private static string TranslateHeading(string heading)
            => QuestText.IsChinese && Strings.TryGetString(Scope, heading, out string text) && !string.IsNullOrEmpty(text)
                ? text : heading;

        private static string RenderScrap(string prefix, string count)
            => QuestText.IsChinese && Strings.TryGetString(Scope, prefix + "=count=", out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("count", count).ToString() : string.Concat(prefix, count);

        private static string Finish(string reward)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, Heading, out string heading)
                || string.IsNullOrEmpty(heading) || !reward.StartsWith(heading, StringComparison.Ordinal))
                return reward;
            int end = reward.TrimEnd('\r', '\n').Length;
            return end >= Mark.Length && string.CompareOrdinal(reward, end - Mark.Length, Mark, 0, Mark.Length) == 0
                ? reward : reward.Insert(end, Mark);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.AppendLine), new[] { typeof(string) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var integerText = AccessTools.Method(typeof(int), nameof(int.ToString), Type.EmptyTypes);
            var toString = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int[] headings = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].LoadsConstant(Heading) && code[i + 1].Calls(append)).ToArray();
            int[] displays = Enumerable.Range(0, code.Count - 8)
                .Where(i => code[i].Calls(toString) && code[i + 2].LoadsConstant("Sounds/UI/ui_notification")
                    && code[i + 8].Calls(popup)).ToArray();
            var scrapCalls = new List<int>();
            foreach (string prefix in Scrap)
            {
                int[] sites = Enumerable.Range(0, code.Count - 1)
                    .Where(i => code[i].LoadsConstant(prefix)).ToArray();
                if (sites.Length != 1)
                    return code;
                int call = sites[0] + (prefix == Scrap[2] ? 7 : 3);
                if (call + 1 >= code.Count || !code[call - 1].Calls(integerText)
                    || !code[call].Calls(concat) || !code[call + 1].Calls(append))
                    return code;
                scrapCalls.Add(call);
            }
            if (headings.Length != 1 || displays.Length != 1
                || !PlaceNameGenerationPatch.Unlabelled(code[headings[0] + 1])
                || !PlaceNameGenerationPatch.Unlabelled(code[displays[0] + 1]))
                return code;

            foreach (int call in scrapCalls)
                code[call].operand = AccessTools.Method(typeof(KithAndKinRewardPatch), nameof(RenderScrap));
            code.Insert(displays[0] + 1, CodeInstruction.Call(typeof(KithAndKinRewardPatch), nameof(Finish)));
            code.Insert(headings[0] + 1, CodeInstruction.Call(typeof(KithAndKinRewardPatch), nameof(TranslateHeading)));
            return code;
        }
    }

    [HarmonyPatch(typeof(ConversationsAPI), nameof(ConversationsAPI.chooseOneItem))]
    internal static class ConversationRewardTitlePatch
    {
        private const string Title = "Choose a reward";

        private static string Translate(string original)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.LOC-013656", original, out string title)
                && !string.IsNullOrEmpty(title) ? title : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var picker = AccessTools.Method(typeof(Popup), nameof(Popup.PickOption));
            int[] titleSites = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].LoadsConstant(Title) && code[i + 1].opcode == OpCodes.Ldnull).ToArray();
            if (titleSites.Length == 1 && code.Skip(titleSites[0] + 1).Any(op => op.Calls(picker))
                && PlaceNameGenerationPatch.Unlabelled(code[titleSites[0] + 1]))
                code.Insert(titleSites[0] + 1, CodeInstruction.Call(typeof(ConversationRewardTitlePatch), nameof(Translate)));
            return code;
        }
    }

    [HarmonyPatch(typeof(SixDayZealot), nameof(SixDayZealot.ZealotDeclaim), new[] { typeof(GameObject), typeof(bool) })]
    internal static class ZealotSpeechPatch
    {
        private const string Lines = "SixDayZealot Declamation";
        private const string Wrapper = "SixDayZealot Declamation Wrapper";
        private const string Frame = "The zealot yells {{W|'=speech='}}";
        private const string Mark = "〔第2轮〕";

        private static string Announcement(string prefix, string speech, string suffix)
            => QuestText.IsChinese && !string.IsNullOrEmpty(speech) && Strings.TryGetString(Lines, speech, out string line)
                && !string.IsNullOrEmpty(line) && Strings.TryGetString(Wrapper, Frame, out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("speech", line).ToString() : string.Concat(prefix, speech, suffix);

        private static string Particle(string prefix, string speech, string suffix)
            => QuestText.IsChinese && !string.IsNullOrEmpty(speech) && Strings.TryGetString(Lines, speech, out string line)
                && !string.IsNullOrEmpty(line)
                ? string.Concat(prefix, NativeParameterReplacers.StripRoundMarks(line), suffix, Mark)
                : string.Concat(prefix, speech, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] Sites(string prefix, string suffix) => Enumerable.Range(0, code.Count - 3)
                .Where(i => code[i].LoadsConstant(prefix) && code[i + 1].opcode == OpCodes.Ldloc_0
                    && code[i + 2].LoadsConstant(suffix) && code[i + 3].Calls(concat)).ToArray();
            int[] spoken = Sites("The zealot yells {{W|'", "'}}");
            int[] particles = Sites("{{W|", "}}");
            if (spoken.Length == 1 && particles.Length == 1)
            {
                code[spoken[0] + 3].operand = AccessTools.Method(typeof(ZealotSpeechPatch), nameof(Announcement));
                code[particles[0] + 3].operand = AccessTools.Method(typeof(ZealotSpeechPatch), nameof(Particle));
            }
            return code;
        }
    }
}
