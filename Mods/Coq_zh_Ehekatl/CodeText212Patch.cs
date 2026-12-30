using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // 212.33 和 213 共用这些硬编码提示。只匹配指定方法中的唯一原文，保留英文和未知版本的原始输出。
    internal static class Code212Text
    {
        internal const string Scope = "HallelujahJeff.QudZh.Code212";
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
    internal static class Code212LiteralPatch
    {
        private sealed class Rule
        {
            internal Type Type;
            internal string Method;
            internal string Literal;
            internal string Key;
            internal int Count = 1;
        }

        private static readonly Rule[] Rules =
        {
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
                var method = Code212Text.Unique(rule.Type, rule.Method, rule.Literal, Site(rule));
                if (method == null)
                    continue;
                if (!Targets.TryGetValue(method, out var list))
                    Targets.Add(method, list = new List<Rule>());
                list.Add(rule);
            }
            return Targets.Keys.ToList();
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (!Targets.TryGetValue(original, out var rules))
                return code;
            var swap = AccessTools.DeclaredMethod(typeof(Code212Text), nameof(Code212Text.Swap));
            foreach (var rule in rules)
            {
                var sites = Enumerable.Range(0, code.Count).Where(i => Code212Text.IsLiteral(code[i], rule.Literal)).ToList();
                if (sites.Count != rule.Count)
                {
                    Code212Text.Reject(Site(rule), "count " + sites.Count);
                    continue;
                }
                for (int k = sites.Count - 1; k >= 0; k--)
                    code.InsertRange(sites[k] + 1, new[] { new CodeInstruction(OpCodes.Ldstr, rule.Key), new CodeInstruction(OpCodes.Call, swap) });
            }
            return code;
        }
    }

    // 物种特性升级（Mutations.SpeciesAdvancement）：选项弹窗的说明由 TextBuilder 逐行拼成，结果弹窗由 string.Concat 拼成。
    // 说明在交给弹窗前按行解析重写；结果按片段重写。标题、开场提示和“长出新身体部位”由 Code212LiteralPatch 处理。
    // 拼接句：锚点字面量之后最近的一次 string.Concat 改为整句模板。片段和所在实例（静态方法为 null）交给渲染函数，
    // 中文没有译文或片段对不上时原样拼接。排在最后运行，按原始指令偏移定位的补丁先看到原样指令。
    [HarmonyPatch]
    internal static class Code212ConcatPatch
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
            return match.Success ? Code212Text.Frame(key, ("count", match.Groups[1].Value)) : null;
        }

        private static string Device(string key, object self, (string Name, object Value)? extra = null)
        {
            if ((self as IPart)?.ParentObject is not GameObject device)
                return null;
            return extra.HasValue
                ? Code212Text.Frame(key, ("device", device), extra.Value)
                : Code212Text.Frame(key, ("device", device));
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
                Render = (key, pieces, self) => pieces.Length == 3 ? Code212Text.Text(key) : null },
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
                Render = (key, pieces, self) => pieces.Length == 3 ? Code212Text.Frame(key, ("key", pieces[1])) : null },
            new Rule { Type = typeof(JournalScreen), Method = nameof(JournalScreen.UpdateEntries), Key = "Journal.NoGeneralNotes",
                Anchor = "{{K|You have made no general notes. Hit ",
                Render = (key, pieces, self) => pieces.Length == 3 ? Code212Text.Frame(key, ("key", pieces[1])) : null },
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
                var method = Code212Text.Unique(Rules[i].Type, Rules[i].Method, Rules[i].Anchor, Site(Rules[i]));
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
                var anchors = Enumerable.Range(0, code.Count).Where(i => Code212Text.IsLiteral(code[i], Rules[rule].Anchor)).ToList();
                int call = anchors.Count == 1 ? code.FindIndex(anchors[0], Math.Min(60, code.Count - anchors[0]),
                    op => op.operand is MethodInfo m && m.DeclaringType == typeof(string) && m.Name == nameof(string.Concat)) : -1;
                string join = call < 0 ? null : Replacement(code[call].operand as MethodInfo);
                if (join == null || edits.Any(edit => edit.Index == call))
                {
                    Code212Text.Reject(Site(Rules[rule]), anchors.Count == 1 ? "shape" : "count " + anchors.Count);
                    continue;
                }
                edits.Add((call, rule, join));
            }
            foreach (var (index, rule, join) in edits.OrderByDescending(edit => edit.Index))
            {
                var self = original.IsStatic ? new CodeInstruction(OpCodes.Ldnull) : new CodeInstruction(OpCodes.Ldarg_0);
                code[index].opcode = OpCodes.Call;
                code[index].operand = AccessTools.DeclaredMethod(typeof(Code212ConcatPatch), join);
                code.InsertRange(index, new[] { self.MoveLabelsFrom(code[index]), new CodeInstruction(OpCodes.Ldc_I4, rule) });
            }
            return code;
        }
    }
}
