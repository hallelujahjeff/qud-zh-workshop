namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using XRL.Language;
    using XRL.Messages;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text;
    using Cudgel_Conk = XRL.World.Parts.Skill.Cudgel_Conk;
    using Cudgel_Backswing = XRL.World.Parts.Skill.Cudgel_Backswing;
    using Cudgel_SmashUp = XRL.World.Parts.Skill.Cudgel_SmashUp;

    [HarmonyPatch(typeof(LongBladesCore), nameof(LongBladesCore.FireEvent))]
    internal static class LongBladeNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.LongBlades";
        private static readonly int[] Labels = { 0x0154, 0x01AD, 0x0206, 0x02D4, 0x0308, 0x03DE, 0x03ED,
            0x0659, 0x0698, 0x0849, 0x08A7, 0x08B6, 0x0AC5, 0x0EBB, 0x0F19, 0x0F28, 0x1026, 0x105F, 0x10BC, 0x10E8 };

        private static bool Read(string key, out string frame)
        {
            frame = null;
            return QuestText.IsChinese && Strings.TryGetString(Scope, key, out frame) && !string.IsNullOrEmpty(frame);
        }

        private static string Label(string text) => Read(text, out string display) ? display : text;

        private static string Guard(string count, string suffix, LongBladesCore part)
            => Read("GuardRemaining", out string frame)
                ? frame.StartReplace().SetArgument("turns", part.Ultmode).ToString() : string.Concat(count, suffix);

        private static string PlayerTarget(string start, string article, string name, string end, LongBladesCore part,
            GameObject target, string key)
            => Read(key, out string frame) ? frame.StartReplace().SetArgument("actor", "你", Silent: true)
                .SetArgument("target", part.ParentObject == target ? "自己" : CreatureNoticeText.VisibleActor(target)).ToString()
                : string.Concat(start, article, name, end);

        private static string Interrupted(string subject, string end, LongBladesCore part)
            => Read("Interrupted", out string frame)
                ? frame.StartReplace().SetArgument("actor", Actor(part)).ToString() : string.Concat(subject, end);

        private static string Actor(LongBladesCore part)
            => NarrativeDisplayPatch.ArchiveActionActor(part.ParentObject);

        private static string Observed(string[] parts, LongBladesCore part, GameObject target, string key)
        {
            if (!Read(key, out string frame))
                return string.Concat(parts);
            var result = frame.StartReplace().SetArgument("actor", Actor(part));
            if (target != null)
                result.SetArgument("target", target == part.ParentObject ? "自己" : CreatureNoticeText.VisibleActor(target));
            return result.ToString();
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var labels = Labels.Select(offset => Array.IndexOf(offsets, offset)).ToHashSet();
            var routes = new (int Offset, string Handler, int TargetLocal, string Key, int Arity)[] {
                (0x0070, nameof(Guard), -1, null, 2),
                (0x0384, nameof(PlayerTarget), 7, "Blocked", 4),
                (0x04C8, nameof(Interrupted), -1, null, 2),
                (0x0569, nameof(PlayerTarget), 8, "Through", 4),
                (0x05D5, nameof(Observed), 8, "Through", 1),
                (0x098A, nameof(PlayerTarget), 20, "Through", 4),
                (0x09F6, nameof(Observed), 20, "Through", 1),
                (0x0BB9, nameof(Observed), -1, "AggressiveSwipe", 1),
                (0x0D7C, nameof(Observed), -1, "DefensiveSwipe", 1),
            }.Select(route => (Index: Array.IndexOf(offsets, route.Offset), Route: route)).ToArray();
            var locals = original.GetMethodBody().LocalVariables;
            bool Concat(CodeInstruction op, int count)
                => op.operand is MethodInfo method && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat)
                    && method.GetParameters().Select(p => p.ParameterType).SequenceEqual(
                        count == 1 ? new[] { typeof(string[]) } : Enumerable.Repeat(typeof(string), count));
            if (labels.Any(i => i < 0 || code[i].opcode != OpCodes.Ldstr)
                || routes.Any(route => route.Index < 0 || !Concat(code[route.Index], route.Route.Arity)
                    || (route.Route.TargetLocal >= 0 && (route.Route.TargetLocal >= locals.Count
                        || locals[route.Route.TargetLocal].LocalType != typeof(GameObject)))
                    || !PlaceNameGenerationPatch.Unlabelled(code[route.Index])))
            {
                foreach (var op in code)
                    yield return op;
                yield break;
            }
            var byIndex = routes.ToDictionary(route => route.Index, route => route.Route);
            for (int i = 0; i < code.Count; i++)
            {
                var instruction = code[i];
                if (byIndex.TryGetValue(i, out var route))
                {
                    yield return CodeInstruction.LoadArgument(0);
                    if (route.Key != null)
                    {
                        yield return route.TargetLocal < 0 ? new CodeInstruction(OpCodes.Ldnull) : CodeInstruction.LoadLocal(route.TargetLocal);
                        yield return new CodeInstruction(OpCodes.Ldstr, route.Key);
                    }
                    instruction.operand = AccessTools.Method(typeof(LongBladeNoticePatch), route.Handler);
                }
                yield return instruction;
                if (labels.Contains(i))
                    yield return CodeInstruction.Call(typeof(LongBladeNoticePatch), nameof(Label));
            }
        }
    }

    [HarmonyPatch]
    internal static class CudgelFollowupDisplayPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.CudgelFollowup";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Cudgel_Backswing), nameof(Cudgel_Backswing.FireEvent)),
            AccessTools.DeclaredMethod(typeof(Cudgel_SmashUp), nameof(Cudgel_SmashUp.FireEvent)),
            AccessTools.DeclaredMethod(typeof(Cudgel_SmashingUp), nameof(Cudgel_SmashingUp.FireEvent)),
        };

        private static string Backswing(string original, Event action, bool player)
        {
            string template = ClassicInterfaceText.Find(Scope, player ? "LOC-005311" : "LOC-005312");
            if (template == null)
                return original;
            var builder = template.StartReplace().SetArgument("weapon",
                CreatureNoticeText.VisibleName(action.GetGameObjectParameter("Weapon")), Silent: true);
            if (!player)
                builder.SetArgument("actor", CreatureNoticeText.VisibleActor(action.GetGameObjectParameter("Attacker")), Silent: true);
            return builder.ToString();
        }

        private static string DemolishText(string original) => ClassicInterfaceText.Find(Scope, "LOC-005370") ?? original;

        private static string Countdown(string original, Cudgel_SmashingUp effect)
            => ClassicInterfaceText.Find(Scope, "LOC-002487") is string template
                ? template.StartReplace().SetArgument("remaining", effect.Duration, Silent: true).ToString() : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType == typeof(Cudgel_SmashUp))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                    new[] { typeof(string), typeof(string), typeof(string) });
                int site = code.FindIndex(op => op.LoadsConstant(" for demolition.}}"));
                if (site >= 0 && site + 2 < code.Count && code[site + 1].Calls(concat)
                    && PlaceNameGenerationPatch.Unlabelled(code[site + 2]))
                    code.Insert(site + 2, CodeInstruction.Call(typeof(CudgelFollowupDisplayPatch), nameof(DemolishText)));
                return code;
            }
            if (original.DeclaringType == typeof(Cudgel_SmashingUp))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
                int site = code.FindIndex(op => op.LoadsConstant(" until you stop demolishing."));
                if (site >= 0 && site + 2 < code.Count && code[site + 1].Calls(concat)
                    && PlaceNameGenerationPatch.Unlabelled(code[site + 2]))
                    code.InsertRange(site + 2, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(CudgelFollowupDisplayPatch), nameof(Countdown)) });
                return code;
            }

            var output = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 2)
                .Where(i => (code[i].LoadsConstant((int)'g') || code[i].LoadsConstant((int)'r'))
                    && code[i + 1].LoadsConstant(1) && code[i + 2].Calls(output)).ToArray();
            if (sites.Length != 2 || sites.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            foreach (int i in sites.Reverse())
                code.InsertRange(i, new[] { new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(code[i].LoadsConstant((int)'g') ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    CodeInstruction.Call(typeof(CudgelFollowupDisplayPatch), nameof(Backswing)) });
            return code;
        }
    }

    internal static class MeleeNoticeText
    {
        private const string Scope = "QudL10n.RightPanelLog.Melee";
        private const string DirectCause = "you are under attack by ";
        // Match the original Message instance so damage handlers can still replace or suppress it.
        private static readonly ConditionalWeakTable<string, Hit> Hits = new();

        private sealed class Hit
        {
            internal string Template;
            internal string Weapon;
            internal string Penetration;
            internal int Damage;
            internal int Roll;
            internal bool Defending;
        }

        internal static string Name(GameObject obj, bool shortName = true)
            => NativeParameterReplacers.StripRoundMarks(obj.GetDisplayName(WithoutTitles: shortName, Short: shortName,
                Reference: shortName));

        private static string Actor(GameObject actor) => actor.IsPlayer() ? "你" : Name(actor);

        private static bool Read(string section, string key, out string text)
            => Strings.TryGetString(Scope + section, key, out text) && !string.IsNullOrEmpty(text);

        internal static string CriticalParticle(string original)
            => QuestText.IsChinese && Read("Outcome", "LOC-002859", out string text) ? text : original;

        internal static string ShieldBlock(string original, GameObject shield, int armor)
            => QuestText.IsChinese && Read("Guard", "LOC-002852", out string frame)
                ? frame.StartReplace().SetArgument("shield", CreatureNoticeText.VisibleName(shield, shortName: true))
                    .SetArgument("armor", armor.Signed()).ToString()
                : original;

        internal static string ShieldParticle(string prefix, string armor, string suffix)
            => QuestText.IsChinese && Read("Guard", "LOC-002853", out string frame)
                ? frame.StartReplace().SetArgument("armor", armor).ToString()
                : string.Concat(prefix, armor, suffix);

        internal static string ShieldStagger(string original, Combat combat, GetDefenderHitDiceEvent hit, bool playerBlocks)
        {
            if (!QuestText.IsChinese || !Read("Guard", playerBlocks ? "LOC-002854" : "LOC-002855", out string frame))
                return original;
            return playerBlocks ? frame.StartReplace().SetArgument("attacker", Actor(hit.Attacker)).ToString()
                : frame.StartReplace().SetArgument("blocker", Actor(combat.ParentObject)).ToString();
        }

        internal static string BlockedReach(string original, GameObject attacker, GameObject defender, bool phase)
            => QuestText.IsChinese && Read("Guard", phase ? "LOC-002857" : "LOC-002856", out string frame)
                ? frame.StartReplace().SetArgument("attacker", Actor(attacker)).SetArgument("defender", Actor(defender)).ToString()
                : original;

        internal static string Outcome(string original, string id, GameObject attacker, GameObject defender, GameObject weapon, int roll)
        {
            if (!QuestText.IsChinese || !Read("Outcome", id, out string frame))
                return original;
            var builder = frame.StartReplace().SetArgument("roll", roll, Silent: true);
            if (frame.Contains("=attacker="))
                builder.SetArgument("attacker", Actor(attacker), Silent: true);
            if (frame.Contains("=defender="))
                builder.SetArgument("defender", Actor(defender), Silent: true);
            if (frame.Contains("=weapon=") && weapon != null)
                builder.SetArgument("weapon", Name(weapon), Silent: true);
            return builder.ToString();
        }

        internal static string RememberHit(string raw, GameObject attacker, GameObject defender, GameObject weapon,
            bool critical, int penetrations, Damage damage, string color, int roll)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            bool defending = !attacker.IsPlayer();
            if (defending && !defender.IsPlayer())
                return raw;
            bool terse = IComponent<GameObject>.TerseMessages;
            string key = (defending ? "defend" : "attack") + (terse ? ".terse." : weapon == null ? ".verbose.unarmed." : ".verbose.armed.")
                + (damage.Amount > 0 ? "positive." : "zero.") + (critical ? "critical" : "normal");
            if (Read("Hit", key, out string frame))
                Hits.GetValue(raw, _ => new Hit {
                    Template = frame, Weapon = !terse && weapon != null ? Name(weapon, shortName: false) : "",
                    Penetration = "{{" + color + "|（×" + penetrations + "）}}", Damage = damage.Amount,
                    Roll = roll, Defending = defending,
                });
            return raw;
        }

        internal static string DisplayHit(string raw, GameObject source, GameObject target)
        {
            if (raw == null || !Hits.TryGetValue(raw, out var hit))
                return null;
            string attacker = !hit.Defending ? "" : source == null ? "来袭的攻击" : source == target ? "自己" : Actor(source);
            return hit.Template.StartReplace().SetArgument("attacker", attacker, Silent: true)
                .SetArgument("weapon", hit.Weapon, Silent: true).SetArgument("penetrationDisplay", hit.Penetration, Silent: true)
                .SetArgument("damage", hit.Damage, Silent: true).SetArgument("roll", hit.Roll, Silent: true).ToString();
        }

        internal static void Interrupt(string cause, Cell cell, GameObject actor, bool threat)
        {
            string display = QuestText.IsChinese ? InterruptText(cause) : null;
            ThreatNoticeText.InterruptWithDisplay(cause, cell, actor, threat, display);
        }

        private static string InterruptText(string raw)
        {
            const string fighting = " fighting";
            if (string.IsNullOrEmpty(raw))
                return null;
            if (raw.StartsWith(DirectCause, StringComparison.Ordinal))
                return RenderCause("Direct", raw.Substring(DirectCause.Length), null);
            string key = raw.StartsWith("you see ", StringComparison.Ordinal) ? "Seen"
                : raw.StartsWith("you hear ", StringComparison.Ordinal) ? "Heard" : null;
            if (key == null)
                return null;
            int start = key == "Seen" ? 8 : 9;
            int split = raw.LastIndexOf(fighting, StringComparison.Ordinal);
            if (split <= start)
                return null;
            string direction = raw.Substring(split + fighting.Length).Trim();
            string compass = direction.Replace(" ", "");
            if (compass.StartsWith("往", StringComparison.Ordinal) || compass.StartsWith("向", StringComparison.Ordinal))
                compass = compass.Substring(1);
            string place = compass switch {
                "北" or "东北" or "东" or "东南" or "南" or "西南" or "西" or "西北" => "在" + compass + "边",
                "here" => "在近处", "somewhere" => "在某处",
                _ => NarrativeDisplayPatch.StationaryDirection(direction),
            };
            return RenderCause(key, raw.Substring(start, split - start), place);
        }

        private static string RenderCause(string key, string name, string direction)
        {
            if (!string.IsNullOrEmpty(direction))
                key += "Direction";
            return Read("Interrupt", key, out string frame)
                ? frame.StartReplace().SetArgument("actor", NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(name)))
                    .SetArgument("direction", direction ?? "", Silent: true).ToString()
                : null;
        }
    }

    [HarmonyPatch(typeof(Combat), "MeleeAttackWithWeaponInternal")]
    internal static class MeleeNoticePatch
    {
        private static readonly int[] Interrupts = { 0x05C4, 0x08D5, 0x098E };
        private static readonly (int Offset, string Id, bool Colored)[] Outcomes = {
            (0x11C6, "LOC-002858", false), (0x19D9, "LOC-002860", true),
            (0x1A4E, "LOC-002861", false), (0x1AF4, "LOC-002862", true),
            (0x1B53, "LOC-002863", true), (0x1B9C, "LOC-002864", true),
            (0x1BF1, "LOC-002865", false), (0x1C68, "LOC-002866", false), (0x1CB4, "LOC-002867", false),
        };

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count <= 59 || locals[1].LocalType != typeof(int)
                || locals[5].LocalType != typeof(Damage) || locals[11].LocalType != typeof(int)
                || locals[13].LocalType != typeof(bool) || locals[54].LocalType != typeof(string)
                || locals[57].LocalType != typeof(Event) || locals[59].LocalType != typeof(TextBuilder))
                return code;
            var offsets = FixedNoticePatch.StockOffsets(code);
            int CallAt(int offset, MethodInfo to)
            {
                int i = Array.IndexOf(offsets, offset);
                return i > 3 && code[i].Calls(to) && PlaceNameGenerationPatch.Unlabelled(code[i]) ? i : -1;
            }

            var interrupt = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
                new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
            var colored = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            var plain = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var set = AccessTools.Method(typeof(Event), nameof(Event.SetParameter), new[] { typeof(string), typeof(string) });
            int[] interrupts = Interrupts.Select(offset => CallAt(offset, interrupt)).ToArray();
            int[] outcomes = Outcomes.Select(rule => CallAt(rule.Offset, rule.Colored ? colored : plain)).ToArray();
            int hit = CallAt(0x1778, set);
            var particle = AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) });
            var critical = Enumerable.Range(0, code.Count - 7).Where(i => code[i].LoadsConstant("*critical hit*")
                && code[i + 1].IsLdarg(0) && PlaceNameGenerationPatch.Unlabelled(code[i + 1]) && code[i + 7].Calls(particle)).ToArray();
            if (hit < 0 || !ValidHitBuilder(code, hit) || interrupts.Any(index => index < 0)
                || outcomes.Any(index => index < 0 || !FixedNoticePatch.SimpleArgument(code[index - 2])
                    || !code[index - 1].LoadsConstant(1L)) || critical.Length != 1)
                return code;

            var boundInterrupt = AccessTools.Method(typeof(MeleeNoticeText), nameof(MeleeNoticeText.Interrupt));
            foreach (int i in interrupts)
                code[i].operand = boundInterrupt;
            var display = AccessTools.Method(typeof(MeleeNoticeText), nameof(MeleeNoticeText.Outcome));
            var remember = AccessTools.Method(typeof(MeleeNoticeText), nameof(MeleeNoticeText.RememberHit));
            var inserts = new Dictionary<int, CodeInstruction[]> {
                [critical[0] + 1] = new[] { CodeInstruction.Call(typeof(MeleeNoticeText), nameof(MeleeNoticeText.CriticalParticle)) },
                [hit] = new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)13), new CodeInstruction(OpCodes.Ldloc_1),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)5), new CodeInstruction(OpCodes.Ldloc_S, (byte)54),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)11), new CodeInstruction(OpCodes.Call, remember),
                },
            };
            for (int i = 0; i < outcomes.Length; i++)
                inserts.Add(outcomes[i] - 2, new[] {
                    new CodeInstruction(OpCodes.Ldstr, Outcomes[i].Id), new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)11), new CodeInstruction(OpCodes.Call, display),
                });
            foreach (var insert in inserts.OrderByDescending(item => item.Key))
                code.InsertRange(insert.Key, insert.Value);
            return code;
        }

        private static bool ValidHitBuilder(List<CodeInstruction> code, int i)
            => code[i - 4].IsLdloc() && code[i - 4].LocalIndex() == 57 && code[i - 3].LoadsConstant("Message")
                && code[i - 2].IsLdloc() && code[i - 2].LocalIndex() == 59
                && code[i - 1].Calls(AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes));
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.HandleEvent), new[] { typeof(GetDefenderHitDiceEvent) })]
    internal static class ShieldNoticePatch
    {
        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var log = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var signed = AccessTools.Method(typeof(Extensions), nameof(Extensions.Signed), new[] { typeof(int), typeof(bool) });
            var particle = AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) });
            int[] logs = new[] { 0x0147, 0x02A8, 0x02DF }.Select(offset => Array.IndexOf(offsets, offset)).ToArray();
            int floatAt = code.FindIndex(op => op.LoadsConstant("*block ("));
            var locals = original.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count < 2 || locals[0].LocalType != typeof(GameObject) || locals[1].LocalType != typeof(Shield)
                || logs.Where((site, index) => site < 2 || !code[site].Calls(log)
                    || !code[site - 1].LoadsConstant(1L) || !code[site - 2].LoadsConstant(index == 2 ? 'r' : 'g')
                    || !PlaceNameGenerationPatch.Unlabelled(code[site - 2])).Any()
                || floatAt < 0 || floatAt + 14 >= code.Count || !code[floatAt + 4].Calls(signed)
                || !code[floatAt + 5].LoadsConstant(" AV)") || !code[floatAt + 6].Calls(concat)
                || !code[floatAt + 14].Calls(particle))
                return code;

            code[floatAt + 6].operand = AccessTools.Method(typeof(MeleeNoticeText), nameof(MeleeNoticeText.ShieldParticle));
            for (int i = 2; i > 0; i--)
                code.InsertRange(logs[i] - 2, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(i == 1 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    CodeInstruction.Call(typeof(MeleeNoticeText), nameof(MeleeNoticeText.ShieldStagger)),
                });
            code.InsertRange(logs[0] - 2, new[] {
                new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldloc_1),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(Shield), nameof(Shield.AV))),
                CodeInstruction.Call(typeof(MeleeNoticeText), nameof(MeleeNoticeText.ShieldBlock)),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.PerformMeleeAttack))]
    internal static class MeleeReachNoticePatch
    {
        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var emit = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage),
                new[] { typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool),
                    typeof(GameObject), typeof(GameObject), typeof(string) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            int[] calls = { Array.IndexOf(offsets, 0x0071), Array.IndexOf(offsets, 0x00CB) };
            if (calls.Any(site => site < 8 || !code[site].Calls(emit) || !code[site - 8].Calls(concat)
                || !code[site - 7].LoadsConstant(32L) || !PlaceNameGenerationPatch.Unlabelled(code[site - 7])))
                return code;
            for (int i = calls.Length - 1; i >= 0; i--)
                code.InsertRange(calls[i] - 7, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(i == 1 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    CodeInstruction.Call(typeof(MeleeNoticeText), nameof(MeleeNoticeText.BlockedReach)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(Cudgel_Conk), nameof(Cudgel_Conk.PerformConk))]
    internal static class ConkNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.CudgelConk";
        private const string MissingWeapon = "You must have a cudgel equipped in your primary hand to conk.";
        private const string MissingTarget = "There's nothing there you can conk.";
        private const string NoHead = " have anything like a head to conk.";

        private static bool Read(string key, out string display)
        {
            display = null;
            return QuestText.IsChinese && Strings.TryGetString(Scope, key, out display) && !string.IsNullOrEmpty(display);
        }

        private static string Failure(string original) => Read(original, out string display) ? display : original;
        private static string DirectionTitle(string original) => Read("DirectionTitle", out string display) ? display : original;

        private static string Headless(string original)
        {
            if (!Read("Headless", out string frame) || !original.EndsWith(NoHead, StringComparison.Ordinal))
                return original;
            string subject = original[..^NoHead.Length];
            string verb = subject.EndsWith(" doesn't", StringComparison.Ordinal) ? " doesn't" : " don't";
            if (!subject.EndsWith(verb, StringComparison.Ordinal))
                return original;
            string name = NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(subject[..^verb.Length].TrimEnd(',')));
            return frame.StartReplace().SetArgument("target", name == "You" ? "你" : name, Silent: true).ToString();
        }

        private static string Confirm(string original, GameObject target, string location)
        {
            if (!Read("Self", out string frame) || NarrativeDisplayPatch.ConkHead(target, location, out _) is not string head)
                return original;
            return frame.StartReplace().SetArgument("head", head, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var location = AccessTools.Method(typeof(Cudgel_Conk), nameof(Cudgel_Conk.GetConkLocation));
            var pick = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection), new[] { typeof(string), typeof(GameObject) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var concatArray = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var yesNo = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo),
                new[] { typeof(string), typeof(string), typeof(bool), typeof(DialogResult), typeof(Action<DialogResult>) });
            int[] failures = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(MissingWeapon) || code[i].LoadsConstant(MissingTarget)).ToArray();
            int direction = Enumerable.Range(0, code.Count - 2).Where(i => code[i].LoadsConstant("Conk")
                && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].Calls(pick)).DefaultIfEmpty(-1).First();
            int loc = code.FindIndex(op => op.Calls(location));
            int headless = code.FindIndex(op => op.LoadsConstant(NoHead));
            int prompt = code.FindIndex(op => op.LoadsConstant("Are you sure you want to conk "));
            int yesNoSite = code.FindIndex(op => op.Calls(yesNo));
            if (failures.Length != 2 || direction < 0 || loc < 1 || !code[loc - 1].IsLdloc() || !code[loc + 1].IsStloc()
                || headless < 0 || !code[headless + 1].Calls(concat) || prompt <= headless || yesNoSite <= prompt)
                return code;
            int assemble = code.FindIndex(prompt, yesNoSite - prompt, op => op.Calls(concatArray));
            if (assemble < 0 || new[] { headless + 2, assemble + 1, direction + 1 }.Concat(failures.Select(i => i + 1))
                .Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            var sites = new List<(int Index, CodeInstruction[] Payload)> {
                (assemble + 1, new[] { CodeInstruction.LoadLocal(code[loc - 1].LocalIndex()), CodeInstruction.LoadLocal(code[loc + 1].LocalIndex()),
                    CodeInstruction.Call(typeof(ConkNoticePatch), nameof(Confirm)) }),
                (headless + 2, new[] { CodeInstruction.Call(typeof(ConkNoticePatch), nameof(Headless)) }),
                (direction + 1, new[] { CodeInstruction.Call(typeof(ConkNoticePatch), nameof(DirectionTitle)) }),
            };
            foreach (int i in failures)
                sites.Add((i + 1, new[] { CodeInstruction.Call(typeof(ConkNoticePatch), nameof(Failure)) }));
            foreach (var (index, payload) in sites.OrderByDescending(site => site.Index))
                code.InsertRange(index, payload);
            return code;
        }
    }
}
