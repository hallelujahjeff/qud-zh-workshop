namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Security.Cryptography;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using Directions = XRL.Rules.Directions;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Skill;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class MissileTargetingPatch
    {
        private const string Scope = "QudL10n.CombatDamage.Targeting";
        private const string DisabledColor = " {{K||";

        private static string Caption(string raw)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, raw, out string text) || string.IsNullOrEmpty(text))
                return raw;
            // These fragments are followed by the original control key or countdown.
            return raw == DisabledColor || raw.EndsWith(" (", StringComparison.Ordinal)
                || (raw.StartsWith(" - ", StringComparison.Ordinal) && raw.EndsWith(" ", StringComparison.Ordinal))
                ? NativeParameterReplacers.StripRoundMarks(text) : text;
        }

        [HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Picker(IEnumerable<CodeInstruction> instructions)
        {
            var keys = new HashSet<string>(MissileRules.TargetingKeys, StringComparer.Ordinal);
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldstr && instruction.operand is string raw && keys.Contains(raw))
                    yield return CodeInstruction.Call(typeof(MissileTargetingPatch), nameof(Caption));
            }
        }

        [HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.GetRoundCooldown))]
        [HarmonyPostfix]
        private static void Cooldown(ref string __result)
        {
            const string prefix = "({{C|";
            if (!QuestText.IsChinese || __result == null || !__result.StartsWith(prefix, StringComparison.Ordinal))
                return;
            int end = __result.IndexOf("}} turn", StringComparison.Ordinal);
            if (end < prefix.Length || (__result[end..] != "}} turn)" && __result[end..] != "}} turns)")
                || !int.TryParse(__result.AsSpan(prefix.Length, end - prefix.Length), out int rounds)
                || !Strings.TryGetString(Scope, "Cooldown", out string frame) || string.IsNullOrEmpty(frame))
                return;
            __result = frame.StartReplace().SetArgument("rounds", rounds).ToString();
        }
    }

    [HarmonyPatch(typeof(Tactics_Kickback), nameof(Tactics_Kickback.HandleEvent),
        new[] { typeof(BeforeFireMissileWeaponsEvent) })]
    internal static class KickbackNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.Kickback";
        private static readonly (int Offset, string Key)[] Sites = {
            (0x0128, "Through"), (0x017C, "Through"), (0x023A, "Through"),
            (0x0395, "Resisted"), (0x03E6, "HeldGround"), (0x04DB, "Resisted"),
            (0x056E, "Pushed"), (0x05C2, "Pushed"), (0x0652, "Pushed"),
        };

        private static string Actor(GameObject actor)
            => NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(actor));

        private static void Emit(string original, string color, bool capitalize, string key, BeforeFireMissileWeaponsEvent e)
        {
            if (QuestText.IsChinese)
            {
                if (key == "Resisted" && e.ApparentTarget.IsPlayer())
                    key = "HeldGround";
                if (Strings.TryGetString(Scope, key, out string frame) && !string.IsNullOrEmpty(frame))
                {
                    string subject = Actor(e.Actor);
                    if (!e.Actor.IsPlayer() && e.Actor.Holder is GameObject holder)
                        subject = Actor(holder) + "的" + subject;
                    var message = frame.StartReplace().SetArgument("actor", subject);
                    if (key != "HeldGround")
                        message.SetArgument("target", Actor(e.ApparentTarget), Silent: true);
                    original = message.ToString();
                }
            }
            IComponent<GameObject>.AddPlayerMessage(original, color, capitalize);
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var emit = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var sites = Sites.Select(site => (Index: Array.IndexOf(offsets, site.Offset), site.Key)).ToArray();
            if (sites.Any(site => site.Index < 0 || !code[site.Index].Calls(emit)
                || !PlaceNameGenerationPatch.Unlabelled(code[site.Index])))
            {
                foreach (var op in code)
                    yield return op;
                yield break;
            }

            var keys = sites.ToDictionary(site => site.Index, site => site.Key);
            for (int i = 0; i < code.Count; i++)
            {
                if (keys.TryGetValue(i, out string key))
                {
                    yield return new CodeInstruction(OpCodes.Ldstr, key);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    code[i].operand = AccessTools.Method(typeof(KickbackNoticePatch), nameof(Emit));
                }
                yield return code[i];
            }
        }
    }

    internal enum MissileSource { None, MessageOrigin, Attacker, Owner }
    internal enum MissileTarget { None, Actor, SelfOrigin, SelfOwner }
    internal enum MissileDirection { None, OwnerTowardDefender, DefenderTowardOwner, PlayerTowardOwner }
    [Flags]
    internal enum MissileFields { None = 0, Ammo = 1, Projectile = 2, OwnedAmmo = 4, Critical = 8, Outcome = 16, Penetrations = 32, Damage = 64 }

    internal sealed class MissileRule
    {
        internal readonly int Start;
        internal readonly int End;
        internal readonly int Call;
        internal readonly int Destination;
        internal readonly string Site;
        internal readonly MissileSource Source;
        internal readonly MissileTarget Target;
        internal readonly MissileDirection Direction;
        internal readonly MissileFields Fields;

        internal MissileRule(int start, int end, int call, int destination, string site, MissileSource source,
            MissileTarget target, MissileDirection direction, MissileFields fields)
        {
            Start = start;
            End = end;
            Call = call;
            Destination = destination;
            Site = site;
            Source = source;
            Target = target;
            Direction = direction;
            Fields = fields;
        }
    }

    [HarmonyPatch]
    internal static class MissileNoticePatch
    {
        internal const string Scope = "HallelujahJeff.QudZh.Missile";
        private const string StockBody = "29DC4178103215F485B80BB9D7E9D1E20D6EEE948D92FD3246C70E3114A5F3E0";
        private const string Mental = ", but your mental attack has no effect";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var method = FixedNoticePatch.FindCaller(0x0600B131, "XRL.World.Parts.MissileWeapon::MissileHit");
            byte[] il = method?.GetMethodBody()?.GetILAsByteArray();
            if (il == null)
                yield break;
            using (var digest = SHA256.Create())
                if (BitConverter.ToString(digest.ComputeHash(il)).Replace("-", "") != StockBody)
                    yield break;
            yield return method;
        }

        private static string Actor(GameObject actor)
            => actor.IsPlayer() ? "你" : actor.GetDisplayName(WithoutTitles: true, Short: true, Reference: true);

        private static string Origin(GameObject origin)
        {
            if (origin.IsPlayer())
                return "你";
            if (!origin.HasProperName && origin.Equipped is GameObject holder)
                return Actor(holder) + "的" + ProjectileName(origin, true);
            return ProjectileName(origin, true);
        }

        private static string ProjectileName(GameObject projectile, bool shortName = false)
            => projectile.GetDisplayName(WithoutTitles: shortName, Short: shortName);

        private static string Place(string direction)
        {
            switch (direction?.ToUpperInvariant())
            {
                case "N": case "NE": case "E": case "SE": case "S": case "SW": case "W": case "NW":
                    return Directions.GetDirectionShortDescription(direction) + "边";
                case "U": case "<": return "上方";
                case "D": case ">": return "下方";
                case ".": return "近处";
                default: return "某处";
            }
        }

        private static bool TryText(string key, out string value)
            => Strings.TryGetString(Scope, Scope + ":" + key, out value) && !string.IsNullOrEmpty(value);

        internal static string TranslateOutcome(string fragment)
        {
            if (string.IsNullOrEmpty(fragment))
                return "";
            string prefix = "";
            if (fragment.StartsWith(Mental, StringComparison.Ordinal) && TryText("MentalShield", out string mental))
            {
                prefix = mental;
                fragment = fragment.Substring(Mental.Length);
            }
            if ((fragment == ", but manages to latch on anyway" || fragment == ", but manage to latch on anyway")
                && TryText("Grapple", out string grapple))
                fragment = grapple;
            return prefix + fragment;
        }

        internal static string Render(int index, GameObject attacker, GameObject defender, GameObject owner, GameObject projectile,
            GameObject origin, bool critical, int penetrations, Damage damage, string outcome)
        {
            if (!QuestText.IsChinese)
                return null;
            var rule = MissileRules.Entries[index];
            if (!TryText(rule.Site, out string template))
                return null;
            var builder = template.StartReplace();
            switch (rule.Source)
            {
                case MissileSource.MessageOrigin: builder.SetArgument("source", Origin(origin), Silent: true); break;
                case MissileSource.Attacker: builder.SetArgument("source", Actor(attacker), Silent: true); break;
                case MissileSource.Owner: builder.SetArgument("source", Actor(owner), Silent: true); break;
            }
            if (rule.Target != MissileTarget.None)
            {
                bool self = (rule.Target == MissileTarget.SelfOrigin && defender == origin)
                    || (rule.Target == MissileTarget.SelfOwner && defender == owner);
                builder.SetArgument("target", self ? "自己" : Actor(defender), Silent: true);
            }
            switch (rule.Direction)
            {
                case MissileDirection.OwnerTowardDefender:
                    builder.SetArgument("location", Place(owner.GetDirectionToward(defender)), Silent: true);
                    break;
                case MissileDirection.DefenderTowardOwner:
                    builder.SetArgument("location", Place(defender.GetDirectionToward(owner)), Silent: true);
                    break;
                case MissileDirection.PlayerTowardOwner:
                    builder.SetArgument("location", Place(The.Player.GetDirectionToward(owner)), Silent: true);
                    break;
            }
            var fields = rule.Fields;
            if ((fields & MissileFields.Ammo) != 0)
                builder.SetArgument("ammo", ProjectileName(projectile), Silent: true);
            if ((fields & MissileFields.Projectile) != 0)
                builder.SetArgument("projectile", ProjectileName(projectile, true), Silent: true);
            if ((fields & MissileFields.OwnedAmmo) != 0)
                builder.SetArgument("ownedAmmo", Actor(owner) + "的" + ProjectileName(projectile), Silent: true);
            if ((fields & MissileFields.Critical) != 0)
                builder.SetArgument("critical", critical ? "暴击" : "", Silent: true);
            if ((fields & MissileFields.Outcome) != 0)
                builder.SetArgument("outcome", TranslateOutcome(outcome), Silent: true);
            if ((fields & MissileFields.Penetrations) != 0)
                builder.SetArgument("penetrations", penetrations, Silent: true);
            if ((fields & MissileFields.Damage) != 0)
                builder.SetArgument("damage", damage.Amount, Silent: true);
            return builder.ToString();
        }

        private static Dictionary<Label, int> Labels(List<CodeInstruction> code)
        {
            var result = new Dictionary<Label, int>();
            for (int i = 0; i < code.Count; i++)
                foreach (var label in code[i].labels)
                    result[label] = i;
            return result;
        }

        private static bool SameStockCode(List<CodeInstruction> code, List<CodeInstruction> stock)
        {
            if (code.Count != stock.Count)
                return false;
            var labels = Labels(code);
            var originals = Labels(stock);
            for (int i = 0; i < code.Count; i++)
            {
                var a = code[i];
                var b = stock[i];
                if (a.opcode != b.opcode || !a.blocks.Select(block => (block.blockType, block.catchType))
                    .SequenceEqual(b.blocks.Select(block => (block.blockType, block.catchType))))
                    return false;
                if (a.operand is Label branch && b.operand is Label original)
                {
                    if (!labels.TryGetValue(branch, out int to) || !originals.TryGetValue(original, out int stockTo) || to != stockTo)
                        return false;
                }
                else if (a.operand is Label[] branches && b.operand is Label[] stockBranches)
                {
                    if (!branches.Select(label => labels[label]).SequenceEqual(stockBranches.Select(label => originals[label])))
                        return false;
                }
                else if (a.operand is LocalBuilder local && b.operand is LocalBuilder stockLocal)
                {
                    if (local.LocalIndex != stockLocal.LocalIndex || local.LocalType != stockLocal.LocalType)
                        return false;
                }
                else if (a.operand is ParameterInfo arg && b.operand is ParameterInfo stockArg)
                {
                    if (arg.Position != stockArg.Position || arg.ParameterType != stockArg.ParameterType)
                        return false;
                }
                else if (!Equals(a.operand, b.operand))
                    return false;
            }
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            if (!SameStockCode(code, PatchProcessor.GetOriginalInstructions(original)))
                return code;
            var indexByOffset = FixedNoticePatch.StockOffsets(code).Select((offset, index) => (offset, index))
                .ToDictionary(pair => pair.offset, pair => pair.index);
            var locals = code.Select(instruction => instruction.operand).OfType<LocalBuilder>()
                .GroupBy(local => local.LocalIndex).ToDictionary(group => group.Key, group => group.First());
            var bounds = new List<(int Start, int End, int Rule)>();
            for (int i = 0; i < MissileRules.Entries.Length; i++)
            {
                var rule = MissileRules.Entries[i];
                if (!indexByOffset.TryGetValue(rule.Start, out int start) || !indexByOffset.TryGetValue(rule.End, out int end)
                    || !indexByOffset.TryGetValue(rule.Call, out int call) || !(start < end && end < call)
                    || code[call].opcode != OpCodes.Call || !(code[call].operand is MethodInfo emit) || emit.MetadataToken != rule.Destination
                    || code[start].blocks.Count != 0 || code[end].blocks.Count != 0)
                    return code;
                bounds.Add((start, end, i));
            }
            if (!locals.ContainsKey(9) || !locals.ContainsKey(11) || !locals.ContainsKey(12))
                return code;
            foreach (var span in bounds.OrderByDescending(span => span.Start))
            {
                var join = generator.DefineLabel();
                code[span.End].labels.Add(join);
                var first = new CodeInstruction(OpCodes.Ldc_I4, span.Rule);
                first.labels.AddRange(code[span.Start].labels);
                code[span.Start].labels.Clear();
                code.InsertRange(span.Start, new[]
                {
                    first,
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Ldarg_3),
                    new CodeInstruction(OpCodes.Ldarg_S, (byte)4),
                    new CodeInstruction(OpCodes.Ldarg_S, (byte)15),
                    new CodeInstruction(OpCodes.Ldloc_0),
                    new CodeInstruction(OpCodes.Ldloc, locals[11]),
                    new CodeInstruction(OpCodes.Ldloc, locals[9]),
                    new CodeInstruction(OpCodes.Ldloc, locals[12]),
                    CodeInstruction.Call(typeof(MissileNoticePatch), nameof(Render)),
                    new CodeInstruction(OpCodes.Dup),
                    new CodeInstruction(OpCodes.Brtrue, join),
                    new CodeInstruction(OpCodes.Pop),
                });
            }
            return code;
        }
    }
}
