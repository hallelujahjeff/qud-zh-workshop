using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using Genkit;
using HarmonyLib;
using XRL;
using XRL.CharacterBuilds.Qud;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Genotype;
using XRL.World.Parts.Mutation;
using XRL.World.Text;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // 2.0.213（含 Diaspora）新增或改写的代码里直接写死、不经 _T/_S 的玩家可见英文。
    // 译文在 Strings.Code213.zh.xml 的 HallelujahJeff.QudZh.Code213 作用域；按名字找方法，匹配不上的站点记进 Rejected（测试驱动 rejected 命令可见）。
    internal static class Code213Text
    {
        internal const string Scope = "HallelujahJeff.QudZh.Code213";
        internal static readonly Dictionary<string, string> Rejected = new Dictionary<string, string>();

        internal static string Text(string key) => QuestText.IsChinese
            && Strings.TryGetString(Scope, Scope + ":" + key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        internal static string Swap(string original, string key) => Text(key) ?? original;

        internal static string Frame(string key, params (string Name, object Value)[] arguments)
        {
            string template = Text(key);
            if (template == null)
                return null;
            var builder = template.StartReplace();
            foreach (var (name, value) in arguments)
                builder.SetArgument(name, value, Silent: true);
            return builder.ToString();
        }

        internal static void Reject(string site, string reason)
        {
            lock (Rejected)
                Rejected[site] = reason;
        }

        internal static bool IsLiteral(CodeInstruction instruction, string text)
            => instruction.opcode == OpCodes.Ldstr && instruction.operand as string == text;

        internal static IEnumerable<MethodInfo> Declared(Type type, string name)
            => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(method => method.Name == name && method.GetMethodBody() != null);

        // 声明在 type 上、名为 name、且原始指令里含 literal 的唯一方法；找不到或不唯一时记 Rejected 并返回 null
        internal static MethodInfo Unique(Type type, string name, string literal, string site)
        {
            var hits = Declared(type, name)
                .Where(method => PatchProcessor.GetOriginalInstructions(method).Any(op => IsLiteral(op, literal))).ToList();
            if (hits.Count == 1)
                return hits[0];
            Reject(site, hits.Count == 0 ? "missing" : "ambiguous");
            return null;
        }
    }

    // 直接作为显示参数的固定英文：在 ldstr 之后插入按键取译文（与 FixedNoticePatch 同理，但按名字定位方法，不需要方法编号）
    [HarmonyPatch]
    internal static class Code213LiteralPatch
    {
        private sealed class Rule
        {
            internal Type Type;
            internal string NestedPrefix;
            internal string Method;
            internal string Literal;
            internal string Key;
            internal int Count = 1;
        }

        private static readonly Rule[] Rules =
        {
            new Rule { Type = typeof(Hydration), Method = "StageChanged", Literal = "You are drying out!", Key = "Hydration.DryingOut" },
            new Rule { Type = typeof(Hydration), Method = "StageChanged", Literal = "You are dying of thirst!", Key = "Hydration.DyingOfThirst" },
            new Rule { Type = typeof(Hydration), Method = nameof(Hydration.FireEvent),
                Literal = "Drinking that much will probably make you sick, do you want to continue?", Key = "Hydration.DrinkTooMuchQuestion" },
            new Rule { Type = typeof(Hydration), Method = nameof(Hydration.FireEvent), Literal = "You drank way too much!", Key = "Hydration.DrankTooMuch" },
            new Rule { Type = typeof(Famished), Method = nameof(Famished.HandleEvent),
                Literal = "You're too famished to travel long distances.", Key = "Famished.TooFamishedToTravel" },
            new Rule { Type = typeof(DigestiveJuices), Method = nameof(DigestiveJuices.HandleEvent),
                Literal = "That is out of range! (8 squares)", Key = "DigestiveJuices.OutOfRange" },
            new Rule { Type = typeof(PsionicHand), Method = "IntegralCompatibility",
                Literal = "Must have at least {0} Floating Nearby slots.", Key = "PsionicHand.SlotsRequired" },
            new Rule { Type = typeof(StickyTongue), Method = nameof(StickyTongue.HandleEvent), Literal = "Extend your tongue where?", Key = "StickyTongue.Picker" },
            new Rule { Type = typeof(Qud.UI.MainMenu), NestedPrefix = "<DiasporaClick>", Method = "MoveNext",
                Literal = "You must switch to the 'diaspora' Steam branch to access the expansion content. Would you like to switch now?",
                Key = "MainMenu.DiasporaBranch" },
            new Rule { Type = typeof(MutatedAnimal), Method = nameof(MutatedAnimal.HandleEvent), Literal = "quadruped body", Key = "MutatedAnimal.QuadrupedBody", Count = 2 },
            new Rule { Type = typeof(MutatedBird), Method = nameof(MutatedBird.HandleEvent), Literal = " Genotype", Key = "MutatedBird.GenotypeSuffix" },
            new Rule { Type = typeof(Mutations), Method = nameof(Mutations.SpeciesAdvancement),
                Literal = "Your species traits become more pronounced!", Key = "Species.Pronounced" },
            new Rule { Type = typeof(Mutations), Method = nameof(Mutations.SpeciesAdvancement), Literal = "Species trait rank advancement", Key = "Species.Title" },
            new Rule { Type = typeof(Mutations), Method = nameof(Mutations.SpeciesAdvancement), Literal = "{{G| + grow a new body part}}", Key = "Species.GrowPart" },
            new Rule { Type = typeof(XRL.World.Parts.Skill.Tactics_DeathFromAbove), Method = "PerformDeathFromAbove",
                Literal = "You cannot perform Death From Above while overburdened.", Key = "DeathFromAbove.Overburdened" },
            new Rule { Type = typeof(XRL.World.Parts.Skill.Tactics_DeathFromAbove), Method = "PerformDeathFromAbove",
                Literal = "There is nobody there to perform Death From Above on.", Key = "DeathFromAbove.Nobody" },
            new Rule { Type = typeof(XRL.World.Parts.Skill.Tactics_DeathFromAbove), Method = "PerformDeathFromAbove",
                Literal = "While flying, you can only perform Death From Above on nearby targets.", Key = "DeathFromAbove.FlyingNearby" },
            new Rule { Type = typeof(XRL.World.Parts.Skill.Tactics_DeathFromAbove), Method = "PerformDeathFromAbove",
                Literal = "You cannot perform Death From Above on a wall.", Key = "DeathFromAbove.Wall" },
            new Rule { Type = typeof(XRL.World.Parts.Skill.Tactics_DeathFromAbove), Method = "PerformDeathFromAbove",
                Literal = "You cannot perform Death From Above on a door.", Key = "DeathFromAbove.Door" },
            // 经典（控制台）日志界面的空列表提示和墓刻标记
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{K|You have no knowledge of any villages.}}", Key = "Journal.NoVillages" },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{K|You have no knowledge of the sultans.}}", Key = "Journal.NoSultans" },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{K|You have no map notes.}}", Key = "Journal.NoMapCategories" },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{K|You have no history. That's pretty weird to be honest.}}", Key = "Journal.NoHistory" },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{K|You have made no observations.}}", Key = "Journal.NoObservations" },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{K|You have learned no recipes.}}", Key = "Journal.NoRecipes" },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries),
                Literal = "{{w|[tomb engraving] ", Key = "Journal.TombEngraving" },
        };

        private static readonly Dictionary<MethodBase, List<Rule>> Targets = new Dictionary<MethodBase, List<Rule>>();

        private static string Site(Rule rule) => "Literal " + rule.Type.Name + "::" + rule.Method + " " + rule.Key;

        // Harmony aborts every later patch when a class has no target, so skip this class when its targets are gone.
        private static bool Prepare(MethodBase original) => original != null || TargetMethods().Any();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            Targets.Clear();
            foreach (var rule in Rules)
            {
                var hosts = rule.NestedPrefix == null ? new[] { rule.Type }
                    : rule.Type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
                        .Where(type => type.Name.StartsWith(rule.NestedPrefix, StringComparison.Ordinal)).ToArray();
                var found = hosts.Select(host => Code213Text.Declared(host, rule.Method)
                    .Where(method => PatchProcessor.GetOriginalInstructions(method).Any(op => Code213Text.IsLiteral(op, rule.Literal))))
                    .SelectMany(methods => methods).ToList();
                if (found.Count != 1)
                {
                    Code213Text.Reject(Site(rule), found.Count == 0 ? "missing" : "ambiguous");
                    continue;
                }
                if (!Targets.TryGetValue(found[0], out var list))
                    Targets.Add(found[0], list = new List<Rule>());
                list.Add(rule);
            }
            return Targets.Keys.ToList();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (!Targets.TryGetValue(original, out var rules))
                return code;
            var swap = AccessTools.DeclaredMethod(typeof(Code213Text), nameof(Code213Text.Swap));
            foreach (var rule in rules)
            {
                var sites = Enumerable.Range(0, code.Count).Where(i => Code213Text.IsLiteral(code[i], rule.Literal)).ToList();
                if (sites.Count != rule.Count)
                {
                    Code213Text.Reject(Site(rule), "count " + sites.Count);
                    continue;
                }
                for (int k = sites.Count - 1; k >= 0; k--)
                    code.InsertRange(sites[k] + 1, new[] { new CodeInstruction(OpCodes.Ldstr, rule.Key), new CodeInstruction(OpCodes.Call, swap) });
            }
            return code;
        }
    }

    // 物种特性升级（Mutations.SpeciesAdvancement）：选项弹窗的说明由 TextBuilder 逐行拼成，结果弹窗由 string.Concat 拼成。
    // 说明在交给弹窗前按行解析重写；结果按片段重写。标题、开场提示和“长出新身体部位”由 Code213LiteralPatch 处理。
    [HarmonyPatch(typeof(Mutations), nameof(Mutations.SpeciesAdvancement))]
    internal static class SpeciesAdvancementDisplayPatch
    {
        private const string Patch = "SpeciesAdvancement";
        private const string TitleLiteral = "Species trait rank advancement";
        private const string ResultStart = "You have advanced ";
        private static readonly Regex Line = new Regex(
            @"\A(?<name>.+?)(?:'s|') rank (?:increases from \{\{C\|(?<from>-?\d+)\}\} to \{\{C\|(?<to>-?\d+)\}\}|remains at \{\{C\|(?<at>-?\d+)\}\})\.\z");
        private const string Choose = "Choose a species trait to advance by an additional rank:";

        internal static string Intro(object builder)
        {
            string text = builder?.ToString();
            if (text == null || Code213Text.Text("Species.Increase") == null)
                return text;
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == Choose)
                {
                    lines[i] = Code213Text.Text("Species.Choose") ?? lines[i];
                    continue;
                }
                var match = Line.Match(lines[i]);
                if (!match.Success)
                    continue;
                string name = match.Groups["name"].Value;
                lines[i] = (match.Groups["at"].Success
                    ? Code213Text.Frame("Species.Remain", ("mutation", name), ("rank", match.Groups["at"].Value))
                    : Code213Text.Frame("Species.Increase", ("mutation", name), ("from", match.Groups["from"].Value), ("to", match.Groups["to"].Value)))
                    ?? lines[i];
            }
            return string.Join("\n", lines);
        }

        // pieces: "You have advanced ", 名称, " by one additional rank to rank {{C|", 等级, "}}!"
        internal static string Result(string[] pieces)
            => (pieces.Length == 5 ? Code213Text.Frame("Species.Advanced", ("mutation", pieces[1]), ("rank", pieces[3])) : null)
                ?? string.Concat(pieces);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var toString = AccessTools.Method(typeof(object), nameof(object.ToString), Type.EmptyTypes);
            var concatArray = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });

            // 标题字面量之后（Code213LiteralPatch 可能已在其后插入取译文的两条指令）最近的 ldloc 文本构建器; ToString() 就是弹窗说明
            int title = code.FindIndex(op => Code213Text.IsLiteral(op, TitleLiteral));
            int read = title < 0 ? -1 : code.FindIndex(title, Math.Min(5, code.Count - title), op => op.Calls(toString));
            if (title < 0 || code.FindLastIndex(op => Code213Text.IsLiteral(op, TitleLiteral)) != title || read < 0 || !code[read - 1].IsLdloc())
                Code213Text.Reject(Patch + " intro", "shape");
            else
            {
                code[read].opcode = OpCodes.Call;
                code[read].operand = AccessTools.DeclaredMethod(typeof(SpeciesAdvancementDisplayPatch), nameof(Intro));
            }

            int start = code.FindIndex(op => Code213Text.IsLiteral(op, ResultStart));
            int join = start < 0 ? -1 : code.FindIndex(start, op => op.Calls(concatArray));
            if (start < 0 || code.FindLastIndex(op => Code213Text.IsLiteral(op, ResultStart)) != start || join < 0)
                Code213Text.Reject(Patch + " result", "shape");
            else
                code[join].operand = AccessTools.DeclaredMethod(typeof(SpeciesAdvancementDisplayPatch), nameof(Result));
            return code;
        }
    }

    // 角色创建等处的变异兼容性提示：2.0.213 的多个变异把英文直接加进 GetMutationCompatibilityEvent.Messages。
    // 事件求值结束后按原文逐条换成译文（已是中文或没有译文的保持不动）。
    [HarmonyPatch(typeof(GetMutationCompatibilityEvent), nameof(GetMutationCompatibilityEvent.Get))]
    internal static class MutationCompatibilityMessagePatch
    {
        private static void Postfix(GetMutationCompatibilityEvent __instance)
        {
            if (!QuestText.IsChinese)
                return;
            var messages = __instance.Messages;
            for (int i = 0; i < messages.Count; i++)
                if (!string.IsNullOrEmpty(messages[i]) && Code213Text.Text("Compat:" + messages[i]) is string text)
                    messages[i] = text;
        }
    }

    // 角色创建的数据错误提示：变异无效但没有兼容性消息时，回退为“<变异名> is invalid.”
    [HarmonyPatch(typeof(QudMutationsModule), nameof(QudMutationsModule.DataErrors))]
    internal static class MutationInvalidDataErrorPatch
    {
        private const string Suffix = " is invalid.";

        internal static string Invalid(string name, string suffix)
            => Code213Text.Frame("Chargen.MutationInvalid", ("mutation", name)) ?? string.Concat(name, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var sites = Enumerable.Range(0, code.Count - 1)
                .Where(i => Code213Text.IsLiteral(code[i], Suffix) && code[i + 1].Calls(concat)).ToList();
            if (sites.Count != 1)
            {
                Code213Text.Reject("MutationInvalid DataErrors", "shape");
                return code;
            }
            code[sites[0] + 1].operand = AccessTools.DeclaredMethod(typeof(MutationInvalidDataErrorPatch), nameof(Invalid));
            return code;
        }
    }

    // 装备赋予变异的物品描述：“Grants you X at level N.” / “Grants you X.”，X 是蓝图里写的英文变异名。
    [HarmonyPatch(typeof(MutationOnEquip), nameof(MutationOnEquip.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class MutationOnEquipDescriptionPatch
    {
        private const string Start = "Grants you ";

        private static string MutationName(MutationOnEquip part)
            => MutationFactory.TryGetMutationEntry(part.DisplayName, part.ClassName, out var entry) ? entry.GetDisplayName() : part.DisplayName;

        internal static string WithLevel(string[] pieces, MutationOnEquip part)
            => Code213Text.Frame("MutationOnEquip.Level", ("mutation", MutationName(part)), ("level", part.Level)) ?? string.Concat(pieces);

        internal static string Plain(string first, string name, string end, MutationOnEquip part)
            => Code213Text.Frame("MutationOnEquip.Plain", ("mutation", MutationName(part))) ?? string.Concat(first, name, end);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concatArray = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var concat3 = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var starts = Enumerable.Range(0, code.Count).Where(i => Code213Text.IsLiteral(code[i], Start)).ToList();
            var joins = starts.Select(s => code.FindIndex(s, op => op.Calls(concatArray) || op.Calls(concat3))).ToList();
            if (starts.Count != 2 || joins.Any(j => j < 0) || !code[joins[0]].Calls(concatArray) || !code[joins[1]].Calls(concat3)
                || code[joins[0]].labels.Count != 0 || code[joins[1]].labels.Count != 0)
            {
                Code213Text.Reject("MutationOnEquip description", "shape");
                return code;
            }
            var host = typeof(MutationOnEquipDescriptionPatch);
            code[joins[1]].operand = AccessTools.DeclaredMethod(host, nameof(Plain));
            code.Insert(joins[1], new CodeInstruction(OpCodes.Ldarg_0));
            code[joins[0]].operand = AccessTools.DeclaredMethod(host, nameof(WithLevel));
            code.Insert(joins[0], new CodeInstruction(OpCodes.Ldarg_0));
            return code;
        }
    }

    // 植物物种长出新肢体的弹窗：“Some/A set of X sprout / A X sprouts from your Y!”，按新部位及其父部位重写。
    [HarmonyPatch(typeof(MutatedPlant), "ForkParent")]
    internal static class MutatedPlantGrowthPatch
    {
        internal static void Show(string Message, string Title, string Sound, bool CopyScrap, bool Capitalize, bool DimBackground,
            bool LogMessage, Location2D PopupLocation, BodyPart added)
        {
            BodyPart parent = added?.ParentPart;
            string text = parent == null ? null : Code213Text.Frame("MutatedPlant.Grow", ("part", added), ("parent", parent));
            Popup.Show(text ?? Message, Title, Sound, CopyScrap, Capitalize, DimBackground, LogMessage, PopupLocation);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var show = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show), new[] { typeof(string), typeof(string), typeof(string),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(Location2D) });
            var adds = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].operand is MethodInfo m && m.DeclaringType == typeof(BodyPart) && m.Name == nameof(BodyPart.AddPart)
                    && m.ReturnType == typeof(BodyPart) && code[i + 1].IsStloc()).ToList();
            var shows = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(show)).ToList();
            if (adds.Count != 1 || shows.Count != 1 || shows[0] < adds[0] || code[shows[0]].labels.Count != 0)
            {
                Code213Text.Reject("MutatedPlant ForkParent", "shape");
                return code;
            }
            int local = code[adds[0] + 1].LocalIndex();
            if (original.GetMethodBody().LocalVariables[local].LocalType != typeof(BodyPart))
            {
                Code213Text.Reject("MutatedPlant ForkParent", "local");
                return code;
            }
            code[shows[0]].operand = AccessTools.DeclaredMethod(typeof(MutatedPlantGrowthPatch), nameof(Show));
            code.Insert(shows[0], CodeInstruction.LoadLocal(local));
            return code;
        }
    }

    // TeleportOthers 的激活消息：字段默认值，以及 Diaspora 眨眼犬（Wink Dog）蓝图覆写的 ActivationMessage
    [HarmonyPatch(typeof(TeleportOthers), nameof(TeleportOthers.Activate))]
    internal static class TeleportOthersMessagePatch
    {
        private const string Stock = "Spacetime gurgles in the local region.";
        private const string WinkDog = "=subject.T= =verb:bark=! Spacetime gurgles in the local region.";

        private static void Prefix(ref string Message)
        {
            if (Message == Stock)
                Message = Code213Text.Swap(Message, "TeleportOthers.Default");
            else if (Message == WinkDog)
                Message = Code213Text.Swap(Message, "TeleportOthers.Bark");
        }
    }

    // DidX 系列里没有本地化键的叙述：中文时改用整句模板（主语/宾语按名称替换），英文时原样调用。
    [HarmonyPatch]
    internal static class Code213NarrativePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
        {
            Code213Text.Unique(typeof(Hydration), nameof(Hydration.Hydrate), "a sip of fresh water from", "Narrative Hydration"),
            Code213Text.Unique(typeof(DigestiveJuices), nameof(DigestiveJuices.HandleEvent), "a stream of digestive acid", "Narrative DigestiveJuices"),
        }.Where(method => method != null);

        // Harmony aborts every later patch when a class has no target, so skip this class when its targets are gone.
        private static bool Prepare(MethodBase original) => original != null || TargetMethods().Any();

        private static bool Emit(IComponent<GameObject> self, string key, GameObject target, bool fromDialog, bool usePopup, bool alwaysVisible,
            GameObject good, GameObject bad)
        {
            GameObject actor = self?.GetBasisGameObject();
            string template = Code213Text.Text(key);
            if (actor == null || template == null)
                return false;
            var builder = template.StartReplace().SetSubject(actor);
            if (target != null)
                builder.SetObject(target);
            Messaging.EmitMessage(actor, builder.ToString(), ' ', fromDialog, usePopup, alwaysVisible, good, bad);
            return true;
        }

        internal static void Sip(IComponent<GameObject> self, string Verb, string Preposition, GameObject Object, string Extra, string EndMark,
            string SubjectOverride, string Color, GameObject ColorAsGoodFor, GameObject ColorAsBadFor, bool UseFullNames, bool IndefiniteSubject,
            bool IndefiniteObject, bool IndefiniteObjectForOthers, bool PossessiveObject, GameObject SubjectPossessedBy, GameObject ObjectPossessedBy,
            GameObject Source, bool DescribeSubjectDirection, bool DescribeSubjectDirectionLate, bool AlwaysVisible, bool FromDialog, bool UsePopup,
            GameObject UseVisibilityOf, string ExpectMessage)
        {
            if (!Emit(self, "Hydration.Sip", Object, FromDialog, UsePopup, AlwaysVisible, ColorAsGoodFor, ColorAsBadFor))
                self.DidXToY(Verb, Preposition, Object, Extra, EndMark, SubjectOverride, Color, ColorAsGoodFor, ColorAsBadFor, UseFullNames,
                    IndefiniteSubject, IndefiniteObject, IndefiniteObjectForOthers, PossessiveObject, SubjectPossessedBy, ObjectPossessedBy, Source,
                    DescribeSubjectDirection, DescribeSubjectDirectionLate, AlwaysVisible, FromDialog, UsePopup, UseVisibilityOf, ExpectMessage);
        }

        internal static void Pour(IComponent<GameObject> self, string Verb, string DirectPreposition, GameObject DirectObject, string IndirectPreposition,
            GameObject IndirectObject, string Extra, string EndMark, string SubjectOverride, string Color, GameObject ColorAsGoodFor,
            GameObject ColorAsBadFor, bool UseFullNames, bool IndefiniteSubject, bool IndefiniteDirectObject, bool IndefiniteIndirectObject,
            bool IndefiniteDirectObjectForOthers, bool IndefiniteIndirectObjectForOthers, bool PossessiveDirectObject, bool PossessiveIndirectObject,
            GameObject SubjectPossessedBy, GameObject DirectObjectPossessedBy, GameObject IndirectObjectPossessedBy, GameObject Source,
            bool DescribeSubjectDirection, bool DescribeSubjectDirectionLate, bool AlwaysVisible, bool FromDialog, bool UsePopup,
            GameObject UseVisibilityOf, string ExpectMessage)
        {
            if (!Emit(self, "Hydration.Pour", DirectObject, FromDialog, UsePopup, AlwaysVisible, ColorAsGoodFor, ColorAsBadFor))
                self.DidXToYWithZ(Verb, DirectPreposition, DirectObject, IndirectPreposition, IndirectObject, Extra, EndMark, SubjectOverride, Color,
                    ColorAsGoodFor, ColorAsBadFor, UseFullNames, IndefiniteSubject, IndefiniteDirectObject, IndefiniteIndirectObject,
                    IndefiniteDirectObjectForOthers, IndefiniteIndirectObjectForOthers, PossessiveDirectObject, PossessiveIndirectObject,
                    SubjectPossessedBy, DirectObjectPossessedBy, IndirectObjectPossessedBy, Source, DescribeSubjectDirection,
                    DescribeSubjectDirectionLate, AlwaysVisible, FromDialog, UsePopup, UseVisibilityOf, ExpectMessage);
        }

        internal static void Spit(IComponent<GameObject> self, string Verb, string Extra, string EndMark, string SubjectOverride, string Color,
            GameObject ColorAsGoodFor, GameObject ColorAsBadFor, bool UseFullNames, bool IndefiniteSubject, GameObject SubjectPossessedBy,
            GameObject Source, bool DescribeSubjectDirection, bool DescribeSubjectDirectionLate, bool AlwaysVisible, bool FromDialog, bool UsePopup,
            GameObject UseVisibilityOf, string ExpectMessage)
        {
            if (!Emit(self, "DigestiveJuices.Spit", null, FromDialog, UsePopup, AlwaysVisible, ColorAsGoodFor, ColorAsBadFor))
                self.DidX(Verb, Extra, EndMark, SubjectOverride, Color, ColorAsGoodFor, ColorAsBadFor, UseFullNames, IndefiniteSubject,
                    SubjectPossessedBy, Source, DescribeSubjectDirection, DescribeSubjectDirectionLate, AlwaysVisible, FromDialog, UsePopup,
                    UseVisibilityOf, ExpectMessage);
        }

        // 每个站点：动词字面量 + 目标方法名 + 替换方法；只接受动词字面量之后最近的一次同名调用
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var sites = original.DeclaringType == typeof(Hydration)
                ? new[] { ("pour", "fresh water from", "DidXToYWithZ", 30, nameof(Pour)), ("take", "a sip of fresh water from", "DidXToY", 24, nameof(Sip)) }
                : new[] { ("spit", "a stream of digestive acid", "DidX", 18, nameof(Spit)) };
            foreach (var (verb, extra, name, arity, replacement) in sites)
            {
                var anchors = Enumerable.Range(0, code.Count - 1)
                    .Where(i => Code213Text.IsLiteral(code[i], verb) && Code213Text.IsLiteral(code[i + 1], extra)).ToList();
                int anchor = anchors.Count == 1 ? anchors[0] : -1;
                int call = anchor < 0 ? -1 : code.FindIndex(anchor, op => op.operand is MethodInfo m && m.Name == name
                    && m.DeclaringType == typeof(IComponent<GameObject>) && m.GetParameters().Length == arity);
                if (call < 0)
                {
                    Code213Text.Reject("Narrative " + original.DeclaringType.Name + " " + verb, "shape");
                    continue;
                }
                code[call].opcode = OpCodes.Call;
                code[call].operand = AccessTools.DeclaredMethod(typeof(Code213NarrativePatch), replacement);
            }
            return code;
        }
    }

    // 拼接句：锚点字面量之后最近的一次 string.Concat 改为整句模板。片段和所在实例（静态方法为 null）交给渲染函数，
    // 中文没有译文或片段对不上时原样拼接。排在最后运行，按原始指令偏移定位的补丁先看到原样指令。
    [HarmonyPatch]
    internal static class Code213ConcatPatch
    {
        private sealed class Rule
        {
            internal Type Type;
            internal string Method;
            internal string Anchor;
            internal string Key;
            internal Func<string, string[], object, string> Render;
        }

        private static readonly Regex LeadingCount = new Regex(@"\A(-?\d+) ");

        // "2 squares" 之类由 Things() 生成的片段，取出数字
        private static string Squares(string key, string piece)
        {
            var match = LeadingCount.Match(piece ?? "");
            return match.Success ? Code213Text.Frame(key, ("count", match.Groups[1].Value)) : null;
        }

        private static string Device(string key, object self, (string Name, object Value)? extra = null)
        {
            if ((self as IPart)?.ParentObject is not GameObject device)
                return null;
            return extra.HasValue
                ? Code213Text.Frame(key, ("device", device), extra.Value)
                : Code213Text.Frame(key, ("device", device));
        }

        private static readonly Type DeathFromAbove = typeof(XRL.World.Parts.Skill.Tactics_DeathFromAbove);
        private static readonly Type Defibrillator = typeof(AutomatedExternalDefibrillator);

        private static readonly Rule[] Rules =
        {
            new Rule { Type = DeathFromAbove, Method = "PerformDeathFromAbove", Key = "DeathFromAbove.TooClose",
                Anchor = "To perform Death From Above from the ground, you must select a target at least ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Squares(key, pieces[1]) : null },
            new Rule { Type = DeathFromAbove, Method = "PerformDeathFromAbove", Key = "DeathFromAbove.TooFar",
                Anchor = "To perform Death From Above from the ground, you must select a target no more than ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Squares(key, pieces[1]) : null },
            new Rule { Type = DeathFromAbove, Method = "PerformDeathFromAbove", Key = "DeathFromAbove.Self",
                Anchor = "You cannot perform Death From Above on ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Code213Text.Text(key) : null },
            new Rule { Type = Defibrillator, Method = nameof(AutomatedExternalDefibrillator.AttemptDefibrillate), Key = "Defibrillator.Unskilled",
                Anchor = "You don't know how to use ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Device(key, self) : null },
            new Rule { Type = Defibrillator, Method = nameof(AutomatedExternalDefibrillator.AttemptDefibrillate), Key = "Defibrillator.NoOne",
                Anchor = "There is no one there to use ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Device(key, self) : null },
            new Rule { Type = Defibrillator, Method = nameof(AutomatedExternalDefibrillator.AttemptDefibrillate), Key = "Defibrillator.NoTarget",
                Anchor = "There is no one there you can use ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Device(key, self) : null },
            // 片段：患者.T()、Is、" not in cardiac arrest. Do you want to use "、设备、" on "、them、" anyway?"
            new Rule { Type = Defibrillator, Method = nameof(AutomatedExternalDefibrillator.AttemptDefibrillate), Key = "Defibrillator.ConfirmOther",
                Anchor = " not in cardiac arrest. Do you want to use ",
                Render = (key, pieces, self) => pieces.Length == 7 && !string.IsNullOrEmpty(pieces[0])
                    ? Device(key, self, ("patient", (object)CombatNoticeText.Reference(pieces[0]))) : null },
            new Rule { Type = Defibrillator, Method = nameof(AutomatedExternalDefibrillator.AttemptDefibrillate), Key = "Defibrillator.ConfirmSelf",
                Anchor = "You are not in cardiac arrest. Do you want to use ",
                Render = (key, pieces, self) => pieces.Length == 5 ? Device(key, self) : null },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries), Key = "Journal.NoMapNotes",
                Anchor = "{{K|You have made no map notes. Hit ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Code213Text.Frame(key, ("key", pieces[1])) : null },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries), Key = "Journal.NoGeneralNotes",
                Anchor = "{{K|You have made no general notes. Hit ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Code213Text.Frame(key, ("key", pieces[1])) : null },
        };

        private static readonly Dictionary<MethodBase, List<int>> Targets = new Dictionary<MethodBase, List<int>>();

        private static string Site(Rule rule) => "Concat " + rule.Type.Name + "::" + rule.Method + " " + rule.Key;

        // Harmony aborts every later patch when a class has no target, so skip this class when its targets are gone.
        private static bool Prepare(MethodBase original) => original != null || TargetMethods().Any();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            Targets.Clear();
            for (int i = 0; i < Rules.Length; i++)
            {
                var method = Code213Text.Unique(Rules[i].Type, Rules[i].Method, Rules[i].Anchor, Site(Rules[i]));
                if (method == null)
                    continue;
                if (!Targets.TryGetValue(method, out var list))
                    Targets.Add(method, list = new List<int>());
                list.Add(i);
            }
            return Targets.Keys.ToList();
        }

        private static string Join(string[] pieces, object self, int rule)
        {
            var row = Rules[rule];
            return (QuestText.IsChinese ? row.Render(row.Key, pieces, self) : null) ?? string.Concat(pieces);
        }

        internal static string Join2(string a, string b, object self, int rule) => Join(new[] { a, b }, self, rule);
        internal static string Join3(string a, string b, string c, object self, int rule) => Join(new[] { a, b, c }, self, rule);
        internal static string Join4(string a, string b, string c, string d, object self, int rule) => Join(new[] { a, b, c, d }, self, rule);
        internal static string JoinMany(string[] pieces, object self, int rule) => Join(pieces, self, rule);

        private static string Replacement(MethodInfo concat)
        {
            if (concat == null || concat.DeclaringType != typeof(string) || concat.Name != nameof(string.Concat))
                return null;
            var parameters = concat.GetParameters().Select(p => p.ParameterType).ToArray();
            if (parameters.Length == 1 && parameters[0] == typeof(string[]))
                return nameof(JoinMany);
            if (parameters.Any(type => type != typeof(string)))
                return null;
            return parameters.Length switch { 2 => nameof(Join2), 3 => nameof(Join3), 4 => nameof(Join4), _ => null };
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (!Targets.TryGetValue(original, out var rules))
                return code;
            var edits = new List<(int Index, int Rule, string Join)>();
            foreach (int rule in rules)
            {
                var anchors = Enumerable.Range(0, code.Count).Where(i => Code213Text.IsLiteral(code[i], Rules[rule].Anchor)).ToList();
                int call = anchors.Count == 1 ? code.FindIndex(anchors[0], Math.Min(60, code.Count - anchors[0]),
                    op => op.operand is MethodInfo m && m.DeclaringType == typeof(string) && m.Name == nameof(string.Concat)) : -1;
                string join = call < 0 ? null : Replacement(code[call].operand as MethodInfo);
                if (join == null || edits.Any(edit => edit.Index == call))
                {
                    Code213Text.Reject(Site(Rules[rule]), anchors.Count == 1 ? "shape" : "count " + anchors.Count);
                    continue;
                }
                edits.Add((call, rule, join));
            }
            foreach (var (index, rule, join) in edits.OrderByDescending(edit => edit.Index))
            {
                var self = original.IsStatic ? new CodeInstruction(OpCodes.Ldnull) : new CodeInstruction(OpCodes.Ldarg_0);
                code[index].opcode = OpCodes.Call;
                code[index].operand = AccessTools.DeclaredMethod(typeof(Code213ConcatPatch), join);
                code.InsertRange(index, new[] { self.MoveLabelsFrom(code[index]), new CodeInstruction(OpCodes.Ldc_I4, rule) });
            }
            return code;
        }
    }
}

namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using HarmonyLib;
    using XRL.Templates;
    using XRL.World;
    using XRL.World.Parts;

    // 213 版本的光合作用（Photosynthesis，植物基因型）和光合皮肤共用能力命令 CommandBask，能力描述模板却仍是光合皮肤那份：
    // 光合作用不提供 BonusRegen / BonusQuickness，两行会原样显示成灰色的键名（英文版同样如此）。
    // 中文时按光合作用自己的数值（属性、抗性加成）重写这条能力描述。
    // 光合作用走 DescribeMyActivatedAbility(ID, CollectStats) 的委托版本：模板用 StatCollector.Instance 收集数值，返回后数值仍留在里面。
    [HarmonyPatch(typeof(GameObject), nameof(GameObject.DescribeActivatedAbility), new[] { typeof(Guid), typeof(Action<StatCollector>) })]
    internal static class PhotosynthesisBaskDescriptionPatch
    {
        private static void Postfix(GameObject __instance, Guid ID)
        {
            var values = StatCollector.Instance;
            if (!QuestText.IsChinese || values == null || values.Get("BonusRegen") != null || values.Get("BonusPhysical") == null)
                return;
            var ability = __instance.GetActivatedAbility(ID);
            if (ability == null || ability.CommandForDescription != "CommandBask")
                return;
            var lines = new List<string>();
            void Add(string key, params (string Name, object Value)[] arguments)
            {
                if (Code213Text.Frame(key, arguments) is string line)
                    lines.Add(line);
            }
            void Bonus(string key, string stat)
            {
                if (int.TryParse(values.Get(stat), out int amount) && amount != 0)
                    Add(key, ("n", amount.Signed()));
            }
            Add("Photosynthesis.Intro");
            lines.Add("");
            Add("Photosynthesis.Duration", ("days", values.Get("DurationDay") ?? "?"));
            lines.Add("");
            Bonus("Photosynthesis.Physical", "BonusPhysical");
            Bonus("Photosynthesis.Mental", "BonusMental");
            Bonus("Photosynthesis.Resist", "BonusResist");
            if (lines.Count > 4)
                ability.Description = string.Join("\n", lines);
        }
    }
}
