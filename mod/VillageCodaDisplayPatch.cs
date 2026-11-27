namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using HistoryKit;
    using Newtonsoft.Json.Linq;
    using Qud.API;
    using XRL;
    using XRL.Annals;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.ZoneBuilders;
    using ColorUtility = ConsoleLib.Console.ColorUtility;

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.GenerateMechanicalGolem))]
    internal static class CodaMechanicalGolemArchivePatch
    {
        private const string Prefix = "mechanical ";
        private const string OriginalName = "QudL10nCodaGolemRaw";
        private const string BodyName = "QudL10nCodaGolemBodyName";
        private const string BodyBlueprint = "QudL10nCodaGolemBlueprint";
        [ThreadStatic] private static DescriptionBuilder renderedGolem;

        internal static void Remember(GameObject golem, GameObjectBlueprint blueprint)
        {
            if (golem.Render?.DisplayName is not string name || !name.StartsWith(Prefix, StringComparison.Ordinal)
                || blueprint?.Name == null)
                return;
            golem.SetStringProperty(OriginalName, name);
            golem.SetStringProperty(BodyName, name[Prefix.Length..]);
            golem.SetStringProperty(BodyBlueprint, blueprint.Name);
        }

        internal static string Render(DescriptionBuilder builder, GetDisplayNameEvent display)
        {
            if (display.ForSort || !QuestText.IsChinese || builder.Object?.Blueprint != "Mechanical Golem")
                return ArchiveStockItemNameProjection.Render(builder, display);
            var previous = renderedGolem;
            renderedGolem = builder;
            try { return ArchiveStockItemNameProjection.Render(builder, display); }
            finally { renderedGolem = previous; }
        }

        internal static string Present(DescriptionBuilder builder, string raw)
        {
            if (!ReferenceEquals(renderedGolem, builder))
                return null;
            var golem = builder.Object;
            if (golem?.Render?.DisplayName != raw
                || golem.GetStringProperty(OriginalName) != raw
                || golem.GetStringProperty(BodyName) is not string name
                || golem.GetStringProperty(BodyBlueprint) is not string blueprintId
                || ClassicInterfaceText.Find("QudL10n.LOC-011533", "mechanical =bodyName=") is not string frame)
                return null;
            var blueprint = GameObjectFactory.Factory.GetBlueprintIfExists(blueprintId);
            if (blueprint == null)
                return null;
            name = ClassicInterfaceText.Find("QudL10n.ItemEquipment.GeneratedName.Blueprint." + blueprintId, name) ?? name;
            return frame.StartReplace().SetArgument("bodyName", name).SetArgument("blueprint", blueprint)
                .SetArgument("object", golem).SetArgument("blueprintId", blueprintId).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var getBlueprint = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetBlueprint), new[] { typeof(bool) });
            var displayName = AccessTools.DeclaredMethod(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.DisplayName));
            var render = AccessTools.DeclaredField(typeof(GameObject), nameof(GameObject.Render));
            var name = AccessTools.DeclaredField(typeof(XRL.World.Parts.Render), nameof(XRL.World.Parts.Render.DisplayName));
            var concatenate = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int[] sites = Enumerable.Range(2, code.Count - 9).Where(i => code[i].LoadsConstant(Prefix)
                && code[i - 2].opcode == OpCodes.Dup && code[i - 1].LoadsField(render)
                && code[i + 3].Calls(getBlueprint) && code[i + 4].Calls(displayName) && code[i + 5].Calls(concatenate)
                && code[i + 6].StoresField(name) && PlaceNameGenerationPatch.Unlabelled(code[i + 4])
                && PlaceNameGenerationPatch.Unlabelled(code[i + 7])).ToArray();
            if (sites.Length == 1)
            {
                int site = sites[0];
                var blueprint = generator.DeclareLocal(typeof(GameObjectBlueprint));
                code.InsertRange(site + 7, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Ldloc, blueprint),
                    CodeInstruction.Call(typeof(CodaMechanicalGolemArchivePatch), nameof(Remember)) });
                code.InsertRange(site + 4, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, blueprint) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(IConversationElement), nameof(IConversationElement.Prepare))]
    internal static class GeneratedVillageSpeechPatch
    {
        private const string Scope = "QudL10n.DialogueFaction.Generated";
        private const string SavedGreetingScope = "QudL10n.DialogueFaction.SavedSimpleGreeting";
        private const string StoryScope = "QudL10n.LOC-011023";
        private const string StoryPrompt = "Tell me about {{=color=|=snippet=}}...";
        private const string StoryPrefix = "Tell me about {{";
        private const string StorySuffix = "}}...";

        internal static string SavedGreeting(string pool, string selected)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet(SavedGreetingScope, pool + "\n" + selected, out string text)
                ? NativeParameterReplacers.StripRoundMarks(text) : selected;

        private static string Choose(string pool, char separator, bool trim, Random random, IConversationElement element)
        {
            string selected = pool.GetRandomSubstring(separator, trim, random);
            return Present(SavedGreeting(pool, selected), element);
        }

        private static string Present(string raw, IConversationElement element)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            var speaker = The.Speaker;
            string translated = speaker?.GetIntProperty("VillageWarden") == 1 ? ClassicInterfaceText.Find(Scope + ".Warden", raw) : null;
            translated ??= ClassicInterfaceText.Find(Scope, raw);
            if (translated != null)
                return translated;
            if (element is not Choice || speaker?.Blueprint is not ("Village Crier" or "Village Robot")
                || !raw.StartsWith(StoryPrefix, StringComparison.Ordinal) || !raw.EndsWith(StorySuffix, StringComparison.Ordinal))
                return raw;
            int separator = raw.IndexOf('|', StoryPrefix.Length);
            int end = raw.Length - StorySuffix.Length;
            if (separator <= StoryPrefix.Length || separator >= end)
                return raw;
            return CharacterSheetText.Frame(StoryScope, StoryPrompt,
                ("color", raw.Substring(StoryPrefix.Length, separator - StoryPrefix.Length)),
                ("snippet", raw.Substring(separator + 1, end - separator - 1))) ?? raw;
        }

        private static void Postfix(IConversationElement __instance)
        {
            if (QuestText.IsChinese && The.Speaker?.GetIntProperty("VillageWarden") == 1)
                __instance.Text = ClassicInterfaceText.Find(Scope + ".Warden", __instance.Text) ?? __instance.Text;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var draw = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.GetRandomSubstring),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(Random) });
            foreach (var op in instructions)
            {
                if (op.Calls(draw))
                {
                    yield return CodeInstruction.LoadArgument(0).MoveLabelsFrom(op);
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.DeclaredMethod(typeof(GeneratedVillageSpeechPatch), nameof(Choose));
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(VillageHistoryBook), nameof(VillageHistoryBook.HandleEvent), new[] { typeof(InventoryActionEvent) })]
    internal static class VillageBookReadingPatch
    {
        internal const string TitlePrefix = "History of ";
        private const string Preface = "{{w|This book recounts a tale from the history of the village ";
        private const string PrefaceEnd = ".}}\n\n";
        private const string Volume = ", Vol. ";
        private const string BodyScope = "VillageBase generateHistoryBooks book content";
        private const string BodyKey = Preface + "=villageName=" + PrefaceEnd + "=story=";

        private static string PrefaceVillage(string text, out int storyOffset)
        {
            storyOffset = 0;
            if (text?.StartsWith(Preface, StringComparison.Ordinal) != true)
                return null;
            int end = text.IndexOf(PrefaceEnd, Preface.Length, StringComparison.Ordinal);
            if (end <= Preface.Length)
                return null;
            storyOffset = end + PrefaceEnd.Length;
            return text[Preface.Length..end];
        }

        private static string PresentVillage(string village)
            => ClassicInterfaceText.Compact("QudL10n.SystemUI.SavedLocation", PlaceText.PresentDecorated(village));

        internal static string Title(VillageHistoryBook book)
        {
            string original = book.Title;
            if (!QuestText.IsChinese || original == null || !original.StartsWith(TitlePrefix, StringComparison.Ordinal)
                || string.IsNullOrEmpty(book.Events) || PrefaceVillage(book.Text, out _) is not string village)
                return original;
            string prefix = TitlePrefix + village;
            string display = PresentVillage(village);
            if (original == prefix)
                return CharacterSheetText.Frame("QudL10n.LOC-011536", "History of =villageName=", ("villageName", display)) ?? original;
            if (!original.StartsWith(prefix + Volume, StringComparison.Ordinal))
                return original;
            string roman = original[(prefix.Length + Volume.Length)..];
            return roman.Length > 0 && roman.All(ch => "IVXLCDM".Contains(ch))
                ? CharacterSheetText.Frame("QudL10n.LOC-011535", "History of =villageName=, Vol. =volumeRoman=",
                    ("villageName", display), ("volumeRoman", roman)) ?? original : original;
        }

        private static string Body(VillageHistoryBook book)
        {
            string text = book.Text;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(text) || string.IsNullOrEmpty(book.Events))
                return text;
            string village = PrefaceVillage(text, out int storyOffset);
            string story = text[storyOffset..];
            foreach (var id in book.Events.Split(','))
            {
                var note = JournalAPI.VillageNotes?.Find(candidate => candidate?.ID == id);
                if (string.IsNullOrEmpty(note?.Text) || note.Text.Contains("{{", StringComparison.Ordinal))
                    continue;
                int split = note.Text.IndexOf('|');
                string original = split < 0 ? note.Text : note.Text[..split];
                if (!string.IsNullOrEmpty(original) && note.GetShortText() is string display && original != display)
                    story = story.Replace(original, display);
            }
            return village == null ? story : CharacterSheetText.Frame(BodyScope, BodyKey,
                ("villageName", PresentVillage(village)), ("story", story)) ?? text[..storyOffset] + story;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var title = AccessTools.DeclaredField(typeof(VillageHistoryBook), nameof(VillageHistoryBook.Title));
            var body = AccessTools.DeclaredField(typeof(VillageHistoryBook), nameof(VillageHistoryBook.Text));
            var show = AccessTools.DeclaredMethod(typeof(BookUI), nameof(BookUI.ShowBook),
                new[] { typeof(string), typeof(string), typeof(string), typeof(Action<int>), typeof(Action<int>) });
            int window = code.FindIndex(op => op.Calls(show));
            int index = code.FindIndex(op => op.LoadsField(title));
            if (index >= 2 && window == index + 4 && code[index - 2].LoadsField(body))
            {
                code[index].opcode = OpCodes.Call;
                code[index].operand = AccessTools.DeclaredMethod(typeof(VillageBookReadingPatch), nameof(Title));
                code[index - 2].opcode = OpCodes.Call;
                code[index - 2].operand = AccessTools.DeclaredMethod(typeof(VillageBookReadingPatch), nameof(Body));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class VillageStoryDisplayPatch
    {
        private static readonly char[] SentenceEnds = { '。', '？', '！' };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var owner in new[] { typeof(VillageBase), typeof(VillageCodaBase) })
            {
                yield return AccessTools.DeclaredMethod(owner, nameof(VillageBase.placeStories));
                yield return AccessTools.DeclaredMethod(owner, nameof(VillageBase.generateHistoryBooks));
                yield return AccessTools.DeclaredMethod(owner, nameof(VillageBase.generatePreacherBook));
                if (owner == typeof(VillageBase))
                    yield return StoryDecorator(owner);
            }
            yield return AccessTools.DeclaredConstructor(typeof(VillageStoryReveal), new[] { typeof(JournalVillageNote), typeof(string) });
        }

        internal static MethodInfo StoryDecorator(Type owner)
            => owner.GetNestedTypes(BindingFlags.NonPublic).SelectMany(AccessTools.GetDeclaredMethods)
                .Single(method => method.Name == "<placeStories>b__0");

        internal static string Body(JournalVillageNote note) => Body(note.Text, note.ID);

        internal static string Body(string raw, string id)
        {
            if (string.IsNullOrEmpty(raw))
                return raw;
            int suffix = raw.LastIndexOf('|');
            if (suffix >= 0 && long.TryParse(raw.Substring(suffix + 1), out _))
                raw = raw.Substring(0, suffix);
            string scope = id switch {
                "JoppaSecret1" or "JoppaSecret2" => "Journal - Village Notes, Joppa",
                "KyakukyaSecret1" or "KyakukyaSecret2" => "Journal - Village Notes, Kyakukya",
                "YdFreeholdSecret1" or "YdFreeholdSecret2" => "Journal - Village Notes, Yd",
                _ => null,
            };
            return QuestText.IsChinese && scope != null && ScopedStringLoadPatch.TryGet(scope, raw, out string translated)
                ? translated : raw;
        }

        private static string StoryOptionBody(JournalVillageNote note) => QuestText.IsChinese ? Body(note) : note.Text.Split('|')[0];

        private static string CollectionStory(JournalVillageNote note)
            => QuestText.IsChinese ? NativeParameterReplacers.StripRoundMarks(Body(note)) : note.Text;

        private static string StorySnippet(JournalVillageNote note, int spaces, int characters)
        {
            if (!QuestText.IsChinese)
                return note.Text.Snippet(spaces, characters);
            string plain = ColorUtility.StripFormatting(NativeParameterReplacers.StripRoundMarks(Body(note))) ?? "";
            int boundary = plain.IndexOfAny(SentenceEnds);
            if (boundary >= 0 && boundary < characters)
                return plain.Substring(0, boundary);
            int length = Math.Min(characters, plain.Length);
            if (length > 0 && length < plain.Length && char.IsHighSurrogate(plain[length - 1]))
                length--;
            return plain.Substring(0, length);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var text = AccessTools.Field(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text));
            var snippet = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.Snippet));
            var split = AccessTools.DeclaredMethod(typeof(string), nameof(string.Split), new[] { typeof(char), typeof(StringSplitOptions) });
            bool collection = original.Name == nameof(VillageBase.generatePreacherBook);
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (op.LoadsField(text))
                {
                    if (collection)
                    {
                        yield return CodeInstruction.Call(typeof(VillageStoryDisplayPatch), nameof(CollectionStory)).MoveLabelsFrom(op);
                        continue;
                    }
                    if (i + 5 < code.Count && code[i + 1].LoadsConstant('|') && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(split)
                        && code[i + 4].LoadsConstant(0) && code[i + 5].opcode == OpCodes.Ldelem_Ref)
                    {
                        yield return CodeInstruction.Call(typeof(VillageStoryDisplayPatch), nameof(StoryOptionBody)).MoveLabelsFrom(op);
                        i += 5;
                        continue;
                    }
                    if (i + 3 < code.Count && code[i + 3].Calls(snippet))
                    {
                        var firstArgument = code[++i];
                        firstArgument.labels.AddRange(op.labels);
                        yield return firstArgument;
                        yield return code[++i];
                        yield return CodeInstruction.Call(typeof(VillageStoryDisplayPatch), nameof(StorySnippet)).MoveLabelsFrom(code[++i]);
                        continue;
                    }
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class CodaBookAndTattooDisplayPatch
    {
        private const string BookScope = "VillageBase generateHistoryBooks book content";

        private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[] {
            AccessTools.DeclaredMethod(typeof(VillageCodaBase), nameof(VillageCodaBase.generateHistoryBooks)),
            AccessTools.DeclaredMethod(typeof(VillageCodaBase), nameof(VillageCodaBase.generatePreacherBook)),
        };

        private static string Volume(string prefix, string village, string separator, string roman)
            => QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.LOC-011535", "History of =villageName=, Vol. =volumeRoman=",
                ("villageName", village), ("volumeRoman", roman)) ?? string.Concat(prefix, village, separator, roman)
                : string.Concat(prefix, village, separator, roman);

        private static string Collection(string prefix, string village)
            => QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.LOC-011536", "History of =villageName=",
                ("villageName", village)) ?? string.Concat(prefix, village) : string.Concat(prefix, village);

        private static string Preface(string prefix, string village, string suffix, bool collection)
            => QuestText.IsChinese ? CharacterSheetText.Frame(BookScope, collection ? "CodaCollectionPreface" : "CodaVolumePreface",
                ("villageName", village)) ?? string.Concat(prefix, village, suffix) : string.Concat(prefix, village, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(CodaBookAndTattooDisplayPatch);
            var two = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var three = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var four = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
            var roman = AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.GetRomanNumeral), new[] { typeof(int) });
            bool collection = original.Name == nameof(VillageBase.generatePreacherBook);
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i > 0 && op.Calls(four) && code[i - 1].Calls(roman))
                    op.operand = AccessTools.DeclaredMethod(host, nameof(Volume));
                else if (i >= 3 && collection && op.Calls(two) && code[i - 3].LoadsConstant("History of "))
                    op.operand = AccessTools.DeclaredMethod(host, nameof(Collection));
                else if (i > 0 && op.Calls(three) && code[i - 1].LoadsConstant(".}}\n\n"))
                {
                    yield return new CodeInstruction(collection ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0).MoveLabelsFrom(op);
                    op.operand = AccessTools.DeclaredMethod(host, nameof(Preface));
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class CodaTattooArchivePatch
    {
        internal const string VillageKey = "QudL10nCodaTattooVillage:";
        internal const string StoryKey = "QudL10nCodaTattooStory:";
        internal const string VillageIdKey = "QudL10nCodaTattooVillageID:";
        private const string SourceStoryKey = "QudL10nCodaTattooSourceStory:";

        private static MethodBase TargetMethod() => VillageStoryDisplayPatch.StoryDecorator(typeof(VillageCodaBase));

        internal static string Raw(string village, string story)
            => "a scene from the history of the village {{M|" + village + "}}{{C|: " + story + "}}";

        private static void Remember(GameObject subject, string raw, VillageCodaBase village, JournalVillageNote story)
        {
            string villageId = village.villageEntity?.id;
            string villageName = village.villageName ?? "";
            string storyHead = story.Text.Split('|')[0];
            if (villageId == null || raw != Raw(villageName, storyHead))
                return;
            subject.SetStringProperty(VillageKey + raw, villageName);
            subject.SetStringProperty(StoryKey + raw, storyHead);
            subject.SetStringProperty(VillageIdKey + raw, villageId);
            if (VillageStoryDisplayPatch.Body(story.Text, null) != storyHead)
                subject.SetStringProperty(SourceStoryKey + raw, story.Text);
        }

        internal static List<string> Present(List<string> descriptions, Tattoos part)
        {
            const string scope = "QudL10n.N300-181";
            const string key = "a scene from the history of the village {{M|=villageName=}}{{C|: =storyText=}}";
            if (!QuestText.IsChinese || !ScopedStringLoadPatch.TryGet(scope, key, out string template))
                return descriptions;
            var subject = part.ParentObject;
            List<string> shown = null;
            for (int i = 0; i < descriptions.Count; i++)
            {
                string raw = descriptions[i];
                if (raw == null || subject.GetStringProperty(VillageKey + raw) is not string village
                    || subject.GetStringProperty(StoryKey + raw) is not string story
                    || subject.GetStringProperty(VillageIdKey + raw) is not string villageId || raw != Raw(village, story))
                    continue;
                var reveal = subject.GetPart<VillageStoryReveal>();
                string source = subject.GetStringProperty(SourceStoryKey + raw) ?? story;
                string body = VillageStoryDisplayPatch.Body(source, reveal?.villageId == villageId ? reveal.secretId : null);
                string label = template.StartReplace().SetSubject(subject).SetArgument("villageName", PlaceText.Present(village), Silent: true)
                    .SetArgument("storyText", body, Silent: true).SetArgument("villageId", villageId, Silent: true).ToString();
                if (label != raw)
                {
                    shown ??= new List<string>(descriptions);
                    shown[i] = label;
                }
            }
            return shown ?? descriptions;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var apply = AccessTools.DeclaredMethod(typeof(Tattoos), nameof(Tattoos.ApplyTattoo),
                new[] { typeof(GameObject), typeof(bool), typeof(bool), typeof(string), typeof(string), typeof(string) });
            var success = AccessTools.DeclaredMethod(typeof(Tattoos), nameof(Tattoos.IsSuccess));
            var reveal = AccessTools.DeclaredConstructor(typeof(VillageStoryReveal), new[] { typeof(JournalVillageNote), typeof(string) });
            var owner = AccessTools.DeclaredField(original.DeclaringType, "<>4__this");
            var story = AccessTools.DeclaredField(original.DeclaringType, "story");
            int site = code.FindIndex(op => op.Calls(apply));
            if (site < 8 || site + 13 >= code.Count || !code[site - 5].IsLdloc() || !code[site + 1].Calls(success)
                || !code[site + 5].LoadsField(story) || code[site + 8].opcode != OpCodes.Newobj
                || !Equals(code[site + 8].operand, reveal)
                || code[site + 11].operand is not MethodInfo add || add.Name != nameof(GameObject.AddPart)
                || code[site + 12].opcode != OpCodes.Pop)
                return code;
            var raw = code[site - 5];
            code.InsertRange(site + 13, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(raw.opcode, raw.operand),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, owner),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, story),
                CodeInstruction.Call(typeof(CodaTattooArchivePatch), nameof(Remember)),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(Tattoos), nameof(Tattoos.GetTattoosDescription))]
    internal static class CodaTattooDescriptionArchivePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var bind = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 3).Where(i => code[i].LoadsConstant("descriptions")
                && code[i + 1].IsLdloc() && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(bind)).ToArray();
            if (sites.Length == 2)
                foreach (int i in sites.Reverse())
                    code.InsertRange(i + 2, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(CodaTattooArchivePatch), nameof(CodaTattooArchivePatch.Present)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalVillageNote), nameof(JournalVillageNote.GetShortText))]
    internal static class VillageJournalBodyPatch
    {
        private static void Postfix(JournalVillageNote __instance, ref string __result)
        {
            if (QuestText.IsChinese)
                __result = VillageStoryDisplayPatch.Body(__instance);
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.GenerateEndEvent))]
    internal static class CodaEndingPatch
    {
        private static string Translate(string source)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.LOC-007969", source, out string frame)
                && !string.IsNullOrEmpty(frame) ? frame : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var start = AccessTools.Method(typeof(XRL.GameText), nameof(XRL.GameText.StartReplace), new[] { typeof(string) });
            var subject = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetSubject), new[] { typeof(object), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 6)
                .Where(i => code[i].opcode == OpCodes.Ldloc_2 && code[i + 1].Calls(start)
                    && code[i + 6].Calls(subject) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(CodaEndingPatch), nameof(Translate)));
            return code;
        }
    }

    [HarmonyPatch(typeof(CodaWorships), nameof(CodaWorships.Generate))]
    internal static class CodaWorshipsArchivePatch
    {
        private const string Scope = "QudL10n.LOC-010914";
        private const string Toward = " toward ";
        private const string OriginalGospel = "The {0} of {1} was revealed to the people of {2} through {3}.|{4}";
        private const string GospelKey = "The =feeling= of =sultanName= was revealed to the people of =villageName= through =sacredThing=.";
        internal const string RawKey = "QudL10nCodaProfaneRaw";
        internal const string PrefixKey = "QudL10nCodaProfanePrefix";
        internal const string SultanKey = "QudL10nCodaProfaneSultan";

        private static string RememberProfane(string prefix, string sultan, CodaWorships record)
        {
            string raw = string.Concat(prefix, sultan);
            if (QuestText.IsChinese && prefix?.EndsWith(Toward, StringComparison.Ordinal) == true)
            {
                record.SetEntityProperty(RawKey, raw);
                record.SetEntityProperty(PrefixKey, prefix);
                record.SetEntityProperty(SultanKey, sultan);
            }
            return raw;
        }

        internal static string Profane(string raw, string recorded, string prefix, string sultan)
        {
            if (!QuestText.IsChinese || recorded == null || recorded != raw || prefix?.EndsWith(Toward, StringComparison.Ordinal) != true
                || raw != prefix + sultan)
                return raw;
            return CharacterSheetText.Frame(Scope, "=profanity= toward =sultanName=",
                ("profanity", prefix.Substring(0, prefix.Length - Toward.Length)), ("sultanName", sultan)) ?? raw;
        }

        private static string Gospel(string original, object[] values)
        {
            if (!QuestText.IsChinese || original != OriginalGospel || values.Length != 5
                || ArchiveJournalDisplayPatch.History(Scope, GospelKey, ("feeling", values[0]?.ToString()),
                    ("sultanName", values[1]?.ToString()), ("villageName", values[2]?.ToString()),
                    ("sacredThing", values[3]?.ToString())) is not string body)
                return string.Format(original, values);
            return body + string.Format("|{0}", values[4]);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.ExpandString), new[] { typeof(string) });
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var format = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object[]) });
            var add = AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.AddEntityListItem));
            int profane = code.FindIndex(op => op.LoadsConstant("<spice.commonPhrases.profanity.!random> toward "));
            int gospel = code.FindIndex(op => op.LoadsConstant(OriginalGospel));
            int render = gospel < 0 ? -1 : code.FindIndex(gospel + 1, op => op.Calls(format));
            if (profane < 0 || gospel <= profane + 5 || render < 0 || render + 6 >= code.Count
                || !code[profane + 1].Calls(expand) || !code[profane + 3].Calls(concat) || !code[profane + 5].Calls(add)
                || !code[render + 3].LoadsConstant("Gospels") || !code[render + 6].Calls(add))
                return code;
            code[render].operand = AccessTools.DeclaredMethod(typeof(CodaWorshipsArchivePatch), nameof(Gospel));
            code[profane + 3].operand = AccessTools.DeclaredMethod(typeof(CodaWorshipsArchivePatch), nameof(RememberProfane));
            code.Insert(profane + 3, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[profane + 3]));
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.GenerateVillageEntity))]
    internal static class CodaProverbArchivePatch
    {
        internal static string Profane(string raw, HistoricEvent record)
            => QuestText.IsChinese && record != null ? CodaWorshipsArchivePatch.Profane(raw,
                record.GetEntityProperty(CodaWorshipsArchivePatch.RawKey), record.GetEntityProperty(CodaWorshipsArchivePatch.PrefixKey),
                record.GetEntityProperty(CodaWorshipsArchivePatch.SultanKey)) : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var list = AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.GetListProperties));
            var construct = AccessTools.Constructor(typeof(VillageProverb), new[] { typeof(string), typeof(string), typeof(string), typeof(int) });
            int item = code.FindIndex(op => op.LoadsConstant("profaneThings"));
            int create = item < 0 ? -1 : code.FindIndex(item + 1, op => op.opcode == OpCodes.Newobj && Equals(op.operand, construct));
            if (item < 1 || create != item + 10 || !code[item - 1].IsLdloc() || !code[item + 1].Calls(list)
                || code[create - 2].operand is not MethodInfo draw || draw.Name != "GetRandomElement"
                || !code[create - 1].LoadsConstant(100) || code[create - 1].blocks.Count != 0)
                return code;
            var record = new CodeInstruction(code[item - 1].opcode, code[item - 1].operand).MoveLabelsFrom(code[create - 1]);
            code.InsertRange(create - 1, new[] { record, CodeInstruction.Call(typeof(CodaProverbArchivePatch), nameof(Profane)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.generateMayor))]
    internal static class CodaMayorProfaneArchivePatch
    {
        private static string Profane(string raw, VillageCoda village)
        {
            if (!QuestText.IsChinese)
                return raw;
            var snapshot = village.villageSnapshot;
            return CodaWorshipsArchivePatch.Profane(raw, snapshot.GetProperty(CodaWorshipsArchivePatch.RawKey, null),
                snapshot.GetProperty(CodaWorshipsArchivePatch.PrefixKey, null), snapshot.GetProperty(CodaWorshipsArchivePatch.SultanKey, null));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var replace = AccessTools.DeclaredMethod(typeof(string), nameof(string.Replace), new[] { typeof(string), typeof(string) });
            int profane = code.FindIndex(op => op.LoadsConstant("*profaneThing*"));
            if (profane >= 3 && profane + 2 < code.Count && code[profane - 3].LoadsConstant("*sacredThing*")
                && code[profane - 1].Calls(replace) && code[profane + 1].IsLdloc() && code[profane + 2].Calls(replace)
                && PlaceNameGenerationPatch.Unlabelled(code[profane + 2]))
                code.InsertRange(profane + 2, new[] {
                    CodeInstruction.LoadArgument(0),
                    CodeInstruction.Call(typeof(CodaMayorProfaneArchivePatch), nameof(Profane)),
                });
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class CodaEndingReplacers
    {
        private static readonly ConditionalWeakTable<JObject, Dictionary<string, string>> CanvasWords = new();

        [VariablePostProcessor(new[] { "reviewZhCodaWord" })]
        public static string Word(VariableContext context)
        {
            string original = context.Value.ToString();
            if (context.Parameters.Count == 0)
                return original;
            string group = context.Parameters[0];
            if (group == "title")
                return NativeParameterReplacers.FactionTerm(context);
            return Lookup(original, group);
        }

        internal static string Lookup(string original, string group)
        {
            string scope = group == "species" ? "QudNativeReview Apparent Species"
                : "HallelujahJeff.QudZh.CodaWord." + group;
            string key = group == "species" ? original : original.ToLowerInvariant();
            return Strings.TryGetString(scope, key, out string translated) ? translated : Term(original);
        }

        [VariablePostProcessor(new[] { "reviewZhCodaTerm" })]
        public static string Term(VariableContext context) => Term(context.Value.ToString());

        private static string Term(string original)
            => Strings.TryGetString("QudNativeReview Annal coda", original, out string display) ? display : original;

        [VariablePostProcessor(new[] { "reviewZhCodaYear" })]
        public static string Year(VariableContext context)
        {
            string original = context.Value.ToString();
            return original.EndsWith(" AR", StringComparison.Ordinal) ? original[..^3] : original;
        }

        [VariablePostProcessor(new[] { "reviewZhCodaPlace" })]
        public static string Place(VariableContext context)
            => NativeParameterReplacers.StripRoundMarks(PlaceText.Present(context.Value.ToString()));

        [VariablePostProcessor(new[] { "reviewZhCanvasInspiration" })]
        public static string CanvasInspiration(VariableContext context)
        {
            string source = context.Value.ToString();
            return HistoricSpice.root?["nativeTemplateReview"]?["codaTentInspiration"] is JObject words
                && CanvasWords.GetValue(words, BuildCanvasWords).TryGetValue(source, out string motif) ? motif : source;
        }

        private static Dictionary<string, string> BuildCanvasWords(JObject vocabulary)
        {
            var words = vocabulary.Properties().ToDictionary(item => item.Name, item => (string)item.Value, StringComparer.Ordinal);
            foreach (var item in vocabulary.Properties())
            {
                string plural = Grammar.Pluralize(item.Name);
                if (!words.ContainsKey(plural))
                    words.Add(plural, (string)item.Value);
            }
            return words;
        }
    }

    [HarmonyPatch]
    internal static class CodaStructurePatch
    {
        private const string Scope = "HallelujahJeff.QudZh.CodaStructure";
        private const string WallWords = "QudL10n.WorldExploration.VillageWall.Word";
        private const string PlanksFormat = "{0} of {1} have been cut in a {2} style and bound together with {3} and ";
        private const string BonesFormat = "Crack-stuck {0} binds together the stiff and {1} {2} of ";
        private const string WoodPrefix = @"\A(planks?|boards?) of ([^\r\n]+?) have been cut in (?:a|an) (strong|sturdy|tight|flimsy|quality|massive) style and bound together with (tar|asphalt|goop|resin|glue) and ";
        private const string BonePrefix = @"\ACrack-stuck (tar|asphalt|goop|resin|glue) binds together the stiff and (strong|sturdy|tight|flimsy|quality|massive) (bones?|shells?|scales?|carapaces?|spines|chitin) of ";
        private const string Hide = "(skin|scales?|shell|fur|hide|chitin|feathers|carapace)";
        private const string CanvasFrame = "A leather wrought from the peeled and tanned {0} of {1} was hung in a fashion inspired by {2}.";
        private const string NounQuery = "<spice.nouns.!random>";

        private static readonly (string Key, string Format, Regex Pattern, int Arguments)[] StoredWalls = {
            ("PlanksRope", PlanksFormat + "rope.", WallPattern(WoodPrefix + "rope"), 4),
            ("PlanksFiber", PlanksFormat + "{4} of {5} {6}.",
                WallPattern(WoodPrefix + @"(strips?|fibers?|threads?|strands?) of ([^\r\n]+?) (bark|fiber|wood|stems?)"), 7),
            ("PlanksNamedHide", PlanksFormat + "the {4} of {5}.", WallPattern(WoodPrefix + "the " + Hide + @" of ([^\r\n]+?)"), 6),
            ("PlanksHide", PlanksFormat + "{4} {5}.", WallPattern(WoodPrefix + @"([^\r\n]+?) " + Hide), 6),
            ("Bones", BonesFormat + "several slaughtered {3}.", WallPattern(BonePrefix + @"several slaughtered ([^\r\n]+?)"), 4),
            ("NamedBones", BonesFormat + "{3}.", WallPattern(BonePrefix + @"([^\r\n]+?)"), 4),
        };

        private static Regex WallPattern(string pattern)
            => new Regex(pattern + @"\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string StoredWallDescription(GameObject wall, string raw)
        {
            const string property = "QudL10nVillageWallDescription";
            string key = wall.GetStringProperty(property + "Key");
            string name = wall.Render?.DisplayName;
            bool planks = wall.Blueprint == "BrinestalkWall" && name?.EndsWith(" hedge", StringComparison.Ordinal) == true;
            bool bone = wall.Blueprint == "BaseSedimentaryRock" && name?.StartsWith("compacted ", StringComparison.Ordinal) == true;
            if (key == null ? !planks && !bone : raw != wall.GetStringProperty(property + "Raw"))
                return null;
            foreach (var row in StoredWalls)
            {
                if (key != null ? row.Key != key : planks != row.Key.StartsWith("Planks", StringComparison.Ordinal))
                    continue;
                var match = key == null ? row.Pattern.Match(raw) : null;
                if (match != null && !match.Success)
                    continue;
                if (!Frame(row.Format, out _))
                    return null;
                var words = new object[row.Arguments];
                for (int i = 0; i < words.Length; i++)
                {
                    string word = match == null ? wall.GetStringProperty(property + "Word" + i) : match.Groups[i + 1].Value;
                    if (word == null)
                        return null;
                    words[i] = word;
                }
                int firstWord = row.Key is "Bones" or "NamedBones" ? 0 : 2;
                for (int i = firstWord; i < firstWord + 2; i++)
                {
                    string word = (string)words[i];
                    if (ClassicInterfaceText.Find(WallWords, word.ToLowerInvariant()) is string reviewed)
                        words[i] = NativeParameterReplacers.StripRoundMarks(reviewed);
                }
                return FormatWallDescription(row.Format, words, stored: true);
            }
            return null;
        }

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.getAVillageWall)),
            AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.getAVillageCanvas)),
        };

        private static bool Frame(string original, out string frame)
        {
            frame = null;
            return QuestText.IsChinese && Strings.TryGetString(Scope, original, out frame) && !string.IsNullOrEmpty(frame);
        }

        private static string Reference(string text)
            => NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(text));

        private static string Skin(string text)
            => NativeParameterReplacers.StripRoundMarks(CodaEndingReplacers.Lookup(text, "material"));

        private static string HedgeName(string plant, string suffix)
            => Frame("=plantBaseName= hedge", out string frame)
                ? frame.StartReplace().SetArgument("plantBaseName", Reference(plant), Silent: true).ToString()
                : string.Concat(plant, suffix);

        private static string BoneName(string prefix, string first, string link, string second)
        {
            bool named = link == " of ";
            if (!Frame(named ? "compacted =material= of =creatureName=" : "compacted =creatureName= =material=", out string frame))
                return string.Concat(prefix, first, link, second);
            return frame.StartReplace().SetArgument("creatureName", Reference(named ? second : first), Silent: true)
                .SetArgument("material", NativeParameterReplacers.Material(named ? first : second, "hard-material"), Silent: true).ToString();
        }

        private static string CanvasName(string species, string space, string skin, string suffix)
            => Frame("=species= =skin= tent", out string frame)
                ? frame.StartReplace().SetArgument("species", Reference(CodaEndingReplacers.Lookup(species, "species")), Silent: true)
                    .SetArgument("skin", Skin(skin), Silent: true).ToString()
                : string.Concat(species, space, skin, suffix);

        private static string PoolWord(JToken stock, JToken reviewed, string source)
        {
            if (stock is JArray originals && reviewed is JArray translations && originals.Count == translations.Count)
                for (int i = 0; i < originals.Count; i++)
                    if ((string)originals[i] == source && translations[i] is JValue text)
                        return (string)text;
            return null;
        }

        private static string Style(JObject stock, JObject reviewed, string source)
        {
            if (string.IsNullOrWhiteSpace(source) || !Frame("Style", out string frame))
                return "";
            string word = null;
            if (stock?["elements"] is JObject elements && reviewed?["elements"] is JObject terms)
                foreach (var pair in elements.Properties())
                {
                    word = PoolWord((pair.Value as JObject)?["adjectives"], (terms[pair.Name] as JObject)?["adjectives"], source);
                    if (word != null)
                        break;
                }
            return frame.StartReplace().SetArgument("word", Reference(word ?? source), Silent: true).ToString();
        }

        private static string WallDescription(string format, object[] args) => FormatWallDescription(format, args, stored: false);

        private static string FormatWallDescription(string format, object[] args, bool stored)
        {
            if (!Frame(format, out string frame))
                return string.Format(format, args);
            bool bone = format.StartsWith("Crack-stuck ", StringComparison.Ordinal);
            var stock = HistoricSpice.root as JObject;
            var reviewed = stock?["nativeTemplateReview"] as JObject;
            string tar = (string)args[bone ? 0 : 3];
            string rawMaterial = bone ? (string)args[2] : ((string)args[0]).ToLowerInvariant();
            string material = Grammar.SingularFromPlural(rawMaterial);
            if (!bone && material == "staff" && rawMaterial == "staves")
                material = "stave";
            string Material(string source, string singular, string kind)
            {
                string translated = NativeParameterReplacers.Material(singular, kind);
                return stored && translated == singular
                    ? ClassicInterfaceText.Find(WallWords, source.ToLowerInvariant()) ?? translated
                    : translated;
            }
            var builder = frame.StartReplace()
                .SetArgument("tar", PoolWord(stock?["instancesOf"]?["tar"], reviewed?["instancesOf"]?["tar"], tar) ?? tar, Silent: true)
                .SetArgument("style", Style(stock, reviewed, (string)args[bone ? 1 : 2]), Silent: true)
                .SetArgument("material", Material(rawMaterial, material, bone ? "hard-material" : "building-material"), Silent: true);
            if (bone)
                return builder.SetArgument("creatureName", Reference(Grammar.SingularFromPlural((string)args[3])), Silent: true).ToString();
            builder.SetArgument("plant", Reference((string)args[1]), Silent: true);
            if (args.Length == 7)
                builder.SetArgument("other", Reference((string)args[5]), Silent: true)
                    .SetArgument("fiber", Material((string)args[4], Grammar.SingularFromPlural((string)args[4]), "building-material"), Silent: true)
                    .SetArgument("fiberMaterial", Material((string)args[6], (string)args[6], "building-material"), Silent: true);
            if (args.Length == 6)
            {
                bool named = format.EndsWith("the {4} of {5}.", StringComparison.Ordinal);
                builder.SetArgument("other", Reference((string)args[named ? 5 : 4]), Silent: true)
                    .SetArgument("skin", Skin((string)args[named ? 4 : 5]), Silent: true);
            }
            return builder.ToString();
        }

        private static string CanvasDescription(string format, object skin, object creature, object inspiration)
            => Frame(format, out string frame)
                ? frame.StartReplace().SetArgument("skin", Skin((string)skin), Silent: true)
                    .SetArgument("creatureReference", Reference((string)creature), Silent: true)
                    .SetArgument("inspiration", Reference((string)inspiration), Silent: true).ToString()
                : string.Format(format, skin, creature, inspiration);

        private static string CanvasInspiration(string input, Random random)
        {
            if (input != NounQuery || !Frame(CanvasFrame, out _) || HistoricSpice.root?["nativeTemplateReview"]?["nouns"] is not JArray)
                return Grammar.Pluralize(HistoricStringExpander.ExpandString(input, random));
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string original = Grammar.Pluralize(HistoricStringExpander.ExpandString(input, random));
                if (!draws.Recorded)
                    return original;
                string translated = HistoricStringExpander.ExpandString("=spice:nativeTemplateReview.nouns.!random=", draws.BeginReplay());
                return string.IsNullOrWhiteSpace(translated) || translated.Contains("<undefined") || translated.Contains("=spice:") ? original : translated;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool canvas = original.Name == nameof(VillageCodaBase.getAVillageCanvas);
            var setName = AccessTools.PropertySetter(typeof(GameObject), nameof(GameObject.DisplayName));
            var setShort = AccessTools.PropertySetter(typeof(Description), nameof(Description.Short));
            var article = AccessTools.Method(typeof(Grammar), nameof(Grammar.ConvertAtoAn), new[] { typeof(string) });
            var concatTwo = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var concatFour = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
            var format = AccessTools.Method(typeof(string), nameof(string.Format), canvas
                ? new[] { typeof(string), typeof(object), typeof(object), typeof(object) }
                : new[] { typeof(string), typeof(object[]) });
            var names = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(setName)).Select(i => i - 1).ToArray();
            var details = Enumerable.Range(0, code.Count - 2).Where(i => code[i].Calls(format)
                && code[i + 1].Calls(article) && code[i + 2].Calls(setShort)).ToArray();
            if (names.Length != (canvas ? 1 : 4) || details.Length != (canvas ? 2 : 6)
                || names.Count(i => code[i].Calls(concatTwo) && i > 0 && code[i - 1].LoadsConstant(" hedge")) != (canvas ? 0 : 2)
                || names.Count(i => code[i].Calls(concatFour)) != (canvas ? 1 : 2))
                return code;

            if (canvas)
            {
                var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString), new[] { typeof(string), typeof(Random) });
                var plural = AccessTools.Method(typeof(Grammar), nameof(Grammar.Pluralize), new[] { typeof(string) });
                if (names[0] < 1 || !code[names[0] - 1].LoadsConstant(" tent") || details.Any(i => i < 4 || !code[i - 4].LoadsConstant(NounQuery)
                    || !code[i - 2].Calls(expand) || !code[i - 1].Calls(plural) || !PlaceNameGenerationPatch.Unlabelled(code[i - 1])))
                    return code;
                foreach (int i in details)
                {
                    code[i - 2].operand = AccessTools.Method(typeof(CodaStructurePatch), nameof(CanvasInspiration));
                    code[i - 1].opcode = OpCodes.Nop;
                    code[i - 1].operand = null;
                }
            }

            foreach (int i in names)
                code[i].operand = AccessTools.Method(typeof(CodaStructurePatch), canvas ? nameof(CanvasName)
                    : code[i].Calls(concatTwo) ? nameof(HedgeName) : nameof(BoneName));
            foreach (int i in details)
                code[i].operand = AccessTools.Method(typeof(CodaStructurePatch), canvas ? nameof(CanvasDescription) : nameof(WallDescription));
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.SetStatueDescription))]
    internal static class CodaShrineDescriptionPatch
    {
        private const string Scope = "QudL10n.LOC-011668";
        private const string Original = "This shrine depicts a significant event from the life of the ancient =sultan.term= =subject.name=:\n\n";

        private static string TranslatePrefix(string text)
            => QuestText.IsChinese && Strings.TryGetString(Scope, text, out string localized) ? localized : text;

        private static string Description(string prefix, string eventText)
            => QuestText.IsChinese && Strings.TryGetString(Scope, Original, out _)
                ? prefix + NativeParameterReplacers.StripRoundMarks(eventText) + "〔第2轮〕"
                : prefix + eventText;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = AccessTools.PropertySetter(typeof(XRL.World.Parts.Description), nameof(XRL.World.Parts.Description.Short));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var start = AccessTools.Method(typeof(XRL.GameText), nameof(XRL.GameText.StartReplace), new[] { typeof(string) });
            var prefixes = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(Original) && code[i + 1].Calls(start)).ToArray();
            var sink = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(concat) && code[i + 1].Calls(setter)).ToArray();
            if (prefixes.Length == 1 && sink.Length == 1)
            {
                code[sink[0]].operand = AccessTools.Method(typeof(CodaShrineDescriptionPatch), nameof(Description));
                code.Insert(prefixes[0] + 1, CodeInstruction.Call(typeof(CodaShrineDescriptionPatch), nameof(TranslatePrefix)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageSurface), nameof(VillageSurface.CheckReveal))]
    internal static class VillageDiscoveryPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.VillageDiscovery";

        private static string Translate(string source, VillageSurface surface)
        {
            string name = surface.VillageName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(name))
                return source;

            string variant = source == "You discover the abandoned village of " + name + "."
                || source == "你发现了被遗弃的 " + name + " 村。" || source == "你发现了已经废弃的" + name + "村。" ? "Abandoned"
                : source == "You discover the village of " + name + "." || source == "你发现了 " + name + " 村。"
                    || source == "你发现了" + name + "村。" ? "Inhabited" : null;
            if (variant == null || !Strings.TryGetString(Scope, variant, out string frame) || string.IsNullOrEmpty(frame))
                return source;
            string place = NativeParameterReplacers.StripRoundMarks(PlaceText.Present(name));
            return frame.StartReplace().SetArgument("village", place, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var source = AccessTools.Field(typeof(VillageSurface), nameof(VillageSurface.RevealString));
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int[] sites = Enumerable.Range(0, code.Count - 8)
                .Where(i => code[i].LoadsField(source) && code[i + 2].LoadsConstant("sfx_newLocation_discovered")
                    && code[i + 8].Calls(popup) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(VillageDiscoveryPatch), nameof(Translate)) });
            return code;
        }
    }
}
