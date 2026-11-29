namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Parts;
    using XRL.World.Parts.Skill;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.ProcessFor))]
    internal static class GeneratedObjectNameDisplayPatch
    {
        private static string Present(DescriptionBuilder builder, GetDisplayNameEvent display)
        {
            if (!display.ForSort && !display.ColorOnly && QuestText.IsChinese
                && ArchiveNameProjection.Replacement(builder) == null && builder.Object is GameObject item && builder.PrimaryBase is string raw
                && builder.TryGetValue(raw, out int order))
            {
                string sludge = SludgeDisplayText.Name(item, raw);
                string lair = display.Context == "LairName" ? null : LairNameRun.Display(item, raw);
                string label = lair ?? (sludge != null && display.NoColor ? Markup.Strip(sludge) : sludge ?? GeneratedObjectText.Name(item, raw));
                if (label != null)
                    display.ReplacePrimaryBase(label, order - 10);
            }
            return CodaMechanicalGolemArchivePatch.Render(builder, display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var render = AccessTools.DeclaredMethod(typeof(DescriptionBuilder), nameof(DescriptionBuilder.ToString), Type.EmptyTypes);
            var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString), Type.EmptyTypes);
            var builder = AccessTools.Field(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.DB));
            var wrap = AccessTools.DeclaredMethod(typeof(Markup), nameof(Markup.Wrap), new[] { typeof(string) });
            int site = code.FindIndex(1, op => op.Calls(wrap)) - 1;
            if (site > 0 && code[site - 1].LoadsField(builder) && (code[site].Calls(render) || code[site].Calls(toString))
                && PlaceNameGenerationPatch.Unlabelled(code[site]))
            {
                code[site] = CodeInstruction.Call(typeof(GeneratedObjectNameDisplayPatch), nameof(Present));
                code.Insert(site, new CodeInstruction(OpCodes.Ldarg_0));
            }
            return code;
        }
    }

    internal static class GeneratedObjectText
    {
        private const string MinerScope = "QudL10n.ItemEquipment.GeneratedName.Miner";
        private const string StatueScope = "QudL10n.ItemEquipment.GeneratedName.Statue";
        private const string SourceName = "QudL10n.ItemEquipment.GeneratedName.Blueprint.";
        private const string RevealedTerrain = "QudL10n.ItemEquipment.GeneratedName.RevealedTerrain";
        private const string WallSnapshot = "QudL10n.ItemEquipment.GeneratedName.WallSnapshot.";

        internal static string MinerLabel(string key, string payload, string rank)
            => ClassicInterfaceText.Find(MinerScope + ".Payload", payload) is string name
                ? CharacterSheetText.Frame(MinerScope, key, ("payload", name), ("mark", rank)) : null;

        internal static string Name(GameObject item, string raw)
        {
            if (raw != item.Render?.DisplayName)
                return null;
            if (MultiHornsEquipmentArchivePatch.Present(item, raw) is string horns)
                return horns;
            if (RegionalCreatureDisplayPatch.Name(item, raw) is string regional)
                return regional;
            if (item.Blueprint == HologramCopiedNamePatch.Blueprint)
                return HologramCopiedNamePatch.Display(item, raw);
            if (SludgeDisplayText.Name(item, raw) is string sludgeName)
                return sludgeName;
            bool minerName = raw.Contains("miner mk ", StringComparison.Ordinal) || raw.Contains("bomber mk ", StringComparison.Ordinal);
            bool statueName = raw.Contains(" of ", StringComparison.Ordinal);
            bool terrainName = item.Blueprint == "PondDown";
            bool cherubName = CherubDisplayText.IsCherub(item);
            bool wallName = item.Physics != null && item.IsWall();
            if (!(minerName || statueName || terrainName || cherubName || wallName) || item.GetIntProperty("Renamed") != 0
                || item.GetHasProperName(AsIfKnown: true))
                return null;
            if (cherubName)
                return CherubDisplayText.Name(item, raw);
            if (wallName)
                return ClassicInterfaceText.Find(WallSnapshot + "Name." + item.Blueprint, raw);
            if (minerName && item.GetPart<Miner>() is Miner miner && !string.IsNullOrEmpty(miner.MineName))
            {
                string rank = Grammar.GetRomanNumeral(miner.Mark);
                if (raw == miner.MineName + "miner mk " + rank)
                    return MinerLabel("Miner", miner.MineName, rank);
                if (raw == miner.MineName + "bomber mk " + rank)
                    return MinerLabel("Bomber", miner.MineName, rank);
            }
            if (statueName && item.GetPart<RandomStatue>() is RandomStatue statue)
            {
                string type = StatueType(statue);
                if (StatueShape(statue, type) is string shape)
                {
                    string prefix = Grammar.InitLower(statue.Material) + " " + type + " of ";
                    if (raw.StartsWith(prefix, StringComparison.Ordinal) && raw.Length > prefix.Length)
                        return CharacterSheetText.Frame(StatueScope, "Name", ("shape", shape),
                            ("creature", Subject(statue.BaseBlueprint, raw[prefix.Length..])));
                }
            }
            return terrainName && item.GetPart<HiddenRender>() is { Found: true } hidden && hidden.DisplayName == raw
                ? ClassicInterfaceText.Find(RevealedTerrain, raw) : null;
        }

        internal static string Description(GameObject item, string raw)
        {
            if (item.Physics != null && item.IsWall()
                && ClassicInterfaceText.Find(WallSnapshot + "Description." + item.Blueprint, raw) is string wall)
                return wall;
            if (!raw.Contains(" intricately depicts ", StringComparison.Ordinal) || item.GetPart<RandomStatue>() is not RandomStatue statue)
                return null;
            string type = StatueType(statue);
            if (StatueShape(statue, type) is not string shape)
                return null;
            string prefix = "This " + type + " worked from " + statue.Material + " intricately depicts ";
            if (!raw.StartsWith(prefix, StringComparison.Ordinal))
                return null;
            const string separator = ":\n\n";
            int end = raw.IndexOf(separator, prefix.Length, StringComparison.Ordinal);
            if (end <= prefix.Length)
                return null;
            string subject = Subject(statue.BaseBlueprint, raw[prefix.Length..end]);
            string body = raw[(end + separator.Length)..].Trim();
            if (body.Length == 0)
                return CharacterSheetText.Frame(StatueScope, "DetailWithoutText", ("shape", shape), ("creature", subject));
            string detail = ClassicInterfaceText.Find(StatueScope + ".SubjectDetail." + statue.BaseBlueprint, body)
                ?? ClassicInterfaceText.Find(DescriptionDisplayPatch.Scope, body) ?? body;
            return CharacterSheetText.Frame(StatueScope, "Detail", ("shape", shape), ("creature", subject), ("detail", detail));
        }

        private static string StatueType(RandomStatue statue) => string.IsNullOrEmpty(statue.StatueType) ? "statue" : statue.StatueType;

        private static string StatueShape(RandomStatue statue, string type)
            => ClassicInterfaceText.Find(StatueScope + ".Shape", statue.Material?.ToLowerInvariant() + " " + type);

        private static string Subject(string blueprint, string original)
        {
            string name = CombatNoticeText.Reference(original);
            string translated = ClassicInterfaceText.Find(SourceName + blueprint, name);
            return translated == null ? name : ColorUtility.StripFormatting(translated);
        }
    }

    [HarmonyPatch(typeof(DecoyHologramEmitter), nameof(DecoyHologramEmitter.CreateHologramOf))]
    internal static class HologramCopiedNamePatch
    {
        internal const string Blueprint = "Hologram Distraction";
        private const string CanonicalName = "QudZh.Hologram.SourceName";
        private const string LocalizedName = "QudZh.Hologram.DisplayName";

        private static string Copy(GameObject source, string raw)
            => source?.Blueprint != Blueprint && source?.Render?.DisplayName == raw && raw != null
                ? GeneratedObjectText.Name(source, raw) : null;

        private static void Postfix(GameObject Object, GameObject __result)
        {
            if (!QuestText.IsChinese || __result?.Render?.DisplayName is not string raw || Copy(Object, raw) is not string label)
                return;
            __result.SetStringProperty(CanonicalName, raw);
            __result.SetStringProperty(LocalizedName, label);
        }

        internal static string Display(GameObject hologram, string raw)
        {
            if (hologram.GetIntProperty("Renamed") != 0)
                return null;
            if (hologram.GetStringProperty(CanonicalName) is string saved)
                return saved == raw ? hologram.GetStringProperty(LocalizedName) : null;
            return Copy(hologram.GetPart<Distraction>()?.Original, raw);
        }
    }

    [HarmonyPatch(typeof(PluckablePolyp), nameof(PluckablePolyp.FinalizeRead))]
    internal static class PolypLegacyDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.GeneratedName.Polyp";
        private const string Growth = " with coral growth";

        private static string RemoveGrowth(string source, string growth, string replacement)
            => ClassicInterfaceText.Compact(Scope, source) switch
            {
                string localized when localized != source => localized,
                _ => source.Replace(growth, replacement),
            };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var replace = AccessTools.DeclaredMethod(typeof(string), nameof(string.Replace), new[] { typeof(string), typeof(string) });
            var site = code.Where((op, index) => index >= 2 && op.Calls(replace) && code[index - 2].LoadsConstant(Growth)).ToArray();
            if (site.Length == 1)
            {
                site[0].opcode = OpCodes.Call;
                site[0].operand = AccessTools.DeclaredMethod(typeof(PolypLegacyDisplayPatch), nameof(RemoveGrowth));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class InvalidObjectDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.InvalidObject";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject),
                new[] { typeof(string), typeof(int), typeof(int), typeof(string), typeof(Action<GameObject>),
                    typeof(Action<GameObject>), typeof(string), typeof(List<GameObject>) });
            yield return AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject),
                new[] { typeof(string), typeof(Action<GameObject>) });
            yield return AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetCachedObjects), new[] { typeof(string) });
        }

        private static string Blueprint(string first, string id, string last)
            => ClassicInterfaceText.Find(Scope, "InvalidBlueprint") is string frame
                ? frame.StartReplace().SetArgument("id", id).ToString() : string.Concat(first, id, last);

        private static string Cache(string prefix, string id)
            => ClassicInterfaceText.Find(Scope, "InvalidCache") is string frame
                ? frame.StartReplace().SetArgument("id", id ?? "").ToString() : string.Concat(prefix, id);

        private static string Failed(string prefix, string id, string separator, string exception)
            => ClassicInterfaceText.Find(Scope, "BuildFailed") is string frame
                ? frame.StartReplace().SetArgument("id", id).SetArgument("exception", exception).ToString()
                : string.Concat(prefix, id, separator, exception);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            foreach (var (literal, arity, adapter) in new[] {
                ("[invalid blueprint:", 3, nameof(Blueprint)), ("INVALID CACHE OBJECT: ", 2, nameof(Cache)),
                ("Failed building: ", 4, nameof(Failed)),
            })
            {
                int start = code.FindIndex(op => op.LoadsConstant(literal));
                if (start < 0)
                    continue;
                var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), arity).ToArray());
                int site = code.FindIndex(start + 1, op => op.Calls(concat));
                if (site > start && site - start <= 12)
                    code[site].operand = AccessTools.DeclaredMethod(typeof(InvalidObjectDisplayPatch), adapter);
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Tinkering_Mine), "CheckInteraction")]
    internal static class MineInteractionDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Crafting.Deployment";

        private static string Reach(string prefix, string name, string suffix)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "ReachInteraction", ("mine", CombatNoticeText.Reference(name))) : null)
                ?? string.Concat(prefix, name, suffix);

        private static string Phase(string[] parts)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "PhaseInteraction",
                ("hand", parts[1] == "appendages" ? "肢体" : parts[1]), ("mine", CombatNoticeText.Reference(parts[3]))) : null)
                ?? string.Concat(parts);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            foreach (var (literal, signature, adapter) in new[] {
                ("You cannot reach ", new[] { typeof(string), typeof(string), typeof(string) }, nameof(Reach)),
                (" pass through ", new[] { typeof(string[]) }, nameof(Phase)),
            })
            {
                int start = code.FindIndex(op => op.LoadsConstant(literal));
                if (start < 0)
                    continue;
                var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), signature);
                int index = code.FindIndex(start + 1, op => op.Calls(concat));
                if (index > start && index + 1 < code.Count && code[index + 1].Calls(fail))
                    code[index].operand = AccessTools.DeclaredMethod(typeof(MineInteractionDisplayPatch), adapter);
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.CheckInfluence), new[] { typeof(string), typeof(GameObject), typeof(bool) })]
    internal static class InfluenceFailureDisplayPatch
    {
        internal static string Display(string source, GameObject subject, GameObject target, bool stripColors)
            => GameText.VariableReplace(ClassicInterfaceText.Find("QudL10n.ItemEquipment.Interaction.Influence", source) ?? source,
                subject, target, stripColors);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GameText), nameof(GameText.VariableReplace),
                new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) }),
                AccessTools.DeclaredMethod(typeof(InfluenceFailureDisplayPatch), nameof(Display)));
    }

    [HarmonyPatch]
    internal static class DeploymentPromptPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Crafting.Deployment";
        private const string TurretScope = "QudL10n.LOC-005583";
        private const string DisarmScope = "QudL10n.ItemEquipment.Crafting.Disarm";
        private const int Skill = 0x0600C692;
        private const int Existing = 0x0600BD23;
        private const int Turret = 0x0600C66D;
        private const int Disarm = 0x0600BD24;
        private const string Direction = "Lay Mine";
        private const string Invalid = "You can't deploy there!";
        private static readonly (int Method, int Offset, string Raw)[] Sites = {
            (Skill, 0x0030, "Select an explosive to lay as a mine:\n\n"),
            (Skill, 0x0037, "Select an explosive to set as a bomb:\n\n"),
            (Skill, 0x0064, "You have no explosives to deploy!"),
            (Skill, 0x00A9, Direction),
            (Skill, 0x0100, Invalid),
            (Skill, 0x0125, "For how many rounds would you like to set the timer? (max=10)"),
            (Existing, 0x0051, Direction),
            (Existing, 0x008F, Invalid),
            (Turret, 0x0066, "You have no missile weapons to deploy."),
            (Turret, 0x0073, "[Select a weapon to deploy on the turret]\n\n"),
            (Turret, 0x00EB, Invalid),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Tinkering_LayMine), "AttemptLayMine");
            yield return AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.AttemptLay));
            yield return AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.AttemptDisarm));
            yield return AccessTools.DeclaredMethod(typeof(Tinkering_DeployTurret), nameof(Tinkering_DeployTurret.FireEvent));
        }

        private static string Read(string scope, string key)
            => QuestText.IsChinese && Strings.TryGetString(scope, key, out string text) && !string.IsNullOrEmpty(text) ? text : null;

        private static string Translate(string original) => Read(Scope, original) ?? original;
        private static string TurretPrompt(string original) => Read(TurretScope, original) ?? original;

        private static string TurretTitle(string prefix, string weapon)
        {
            string frame = Read(TurretScope, "Deploy =weaponName=");
            return frame == null ? string.Concat(prefix, weapon) : frame.StartReplace()
                .SetArgument("weaponName", weapon, Silent: true).ToString();
        }

        private static string DisarmPrompt(string original, Tinkering_Mine mine, int chance, int precision, string color)
        {
            bool below = chance < precision;
            string frame = Read(DisarmScope, below ? "Below estimate" : "Approximate estimate");
            return frame == null ? original : frame.StartReplace()
                .SetArgument("mine", CreatureNoticeText.VisibleName(mine.ParentObject), Silent: true)
                .SetArgument("chance", color + (below ? precision : chance) + "%" + color, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> DisarmInstructions(List<CodeInstruction> code, int[] offsets)
        {
            int estimate = Array.IndexOf(offsets, 0x019C);
            int name = Array.IndexOf(offsets, 0x01D0);
            int interval = Array.IndexOf(offsets, 0x0200);
            int producer = Array.IndexOf(offsets, 0x0270);
            int display = Array.IndexOf(offsets, 0x027D);
            if (estimate < 0 || name <= estimate || interval <= name || producer <= interval || display <= producer
                || code[estimate].operand is not LocalBuilder color || code[interval].operand is not LocalBuilder precision
                || code[name].operand is not MethodInfo { Name: "t" } getter || getter.DeclaringType != typeof(GameObject)
                || !code[producer].Calls(AccessTools.Method(typeof(object), nameof(object.ToString)))
                || !code[display].Calls(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)))
                || !PlaceNameGenerationPatch.Unlabelled(code[producer + 1]))
                return code;
            code.InsertRange(producer + 1, new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Ldloc_2),
                new CodeInstruction(OpCodes.Ldloc, precision), new CodeInstruction(OpCodes.Ldloc, color),
                CodeInstruction.Call(typeof(DeploymentPromptPatch), nameof(DisarmPrompt)) });
            return code;
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            if (original.MetadataToken == Disarm)
                return DisarmInstructions(code, offsets);
            var matches = new List<int>();
            foreach (var site in Sites.Where(site => site.Method == original.MetadataToken))
            {
                int index = Array.IndexOf(offsets, site.Offset);
                if (index < 0 || !code[index].LoadsConstant(site.Raw))
                    return code;
                matches.Add(index);
            }
            bool turret = original.MetadataToken == Turret;
            if (turret)
            {
                int prefix = Array.IndexOf(offsets, 0x008B);
                int concat = Array.IndexOf(offsets, 0x00BD);
                if (prefix < 0 || concat <= prefix || !code[prefix].LoadsConstant("Deploy ")
                    || !code[concat].Calls(AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) })))
                    return code;
                code[concat].operand = AccessTools.Method(typeof(DeploymentPromptPatch), nameof(TurretTitle));
            }
            var translate = AccessTools.Method(typeof(DeploymentPromptPatch), turret ? nameof(TurretPrompt) : nameof(Translate));
            foreach (int index in matches.OrderByDescending(i => i))
                code.Insert(index + 1, new CodeInstruction(OpCodes.Call, translate));
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class DeploymentNameReplacer
    {
        private static readonly Regex ExplosiveType = new Regex(@"手榴弹|手雷|榴弹|地雷|炸弹|\b(?:grenade|mine|bomb)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.RightToLeft);
        private static readonly Regex TurretTail = new Regex(@"(?:步枪|手枪|炮塔|\b(?:rifle|pistol|gun|pump|tube|rack|turret)\b)(?=(?:\}\})*$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        [VariablePostProcessor(new[] { "reviewZhDeploymentName" })]
        public static string Name(VariableContext context)
        {
            string name = context.Value.ToString().TrimEnd();
            if (name.Length == 0)
                return "";
            string kind = context.GetParameter(0);
            string suffix = kind switch { "mine" => "地雷", "bomb" => "炸弹", "turret" => "炮塔", _ => null };
            if (suffix == null)
                return name;
            Match replace = (kind == "turret" ? TurretTail : ExplosiveType).Match(name);
            if (replace.Success)
                return name[..replace.Index].TrimEnd() + suffix + name[(replace.Index + replace.Length)..];
            int end = name.Length;
            while (end >= 2 && name[end - 2] == '}' && name[end - 1] == '}')
                end -= 2;
            return name[..end].TrimEnd() + suffix + name[end..];
        }
    }

    [HarmonyPatch]
    internal static class DeploymentNamePatch
    {
        private const string Sources = "HallelujahJeff.QudZh.DeploymentSource.";
        private const string ExplosiveScope = "QudL10n.LOC-011610";
        private const string TurretScope = "QudL10n.LOC-011619";
        private const string TurretOverride = "QudL10n.ItemEquipment.GeneratedName.Turret.Override.";
        private const string AmmoScope = "QudL10n.RightPanelLog.LOC-001211";
        private const string AmmoPrefix = "You have no ammunition to supply ";
        private const string AmmoSuffix = " with. ";
        private const string MineState = "Mine State Adjective";
        private const string TurretRaw = "QudL10nTurretRaw";
        private const string TurretSource = "QudL10nTurretSourceName";
        private const string TurretBlueprint = "QudL10nTurretWeaponBlueprint";
        private const string MineRaw = "QudL10nDeployRaw";
        private const string MineSource = "QudL10nDeploySourceName";
        private const string MineBlueprint = "QudL10nDeployBlueprint";

        private sealed class DetonatedName
        {
            internal string Original;
            internal string Display;
        }
        private static readonly ConditionalWeakTable<GameObject, DetonatedName> Detonated = new();

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(IntegratedWeaponHosts), nameof(IntegratedWeaponHosts.GenerateTurret)),
            AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.Boom)),
            AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.HandleEvent), new[] { typeof(GetDisplayNameEvent) }),
            AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.HandleEvent), new[] { typeof(GetShortDescriptionEvent) }),
            AccessTools.DeclaredMethod(typeof(Tinkering_LayMine), nameof(Tinkering_LayMine.CreateBomb),
                new[] { typeof(GameObject), typeof(GameObject), typeof(int) }),
        };

        private static string SourceName(string blueprint, string raw) =>
            Strings.TryGetString(Sources + blueprint, raw, out string translated) && !string.IsNullOrEmpty(translated)
                ? translated : raw;

        private static string ExplosiveName(string blueprint, string source, string raw)
        {
            if (string.IsNullOrEmpty(source))
                return raw;
            // A live bomb's countdown can reach zero before the stock name is transferred.
            string Stock(string kind) => source.Contains("grenade") ? source.Replace("grenade", kind) : source + " " + kind;
            string key = raw == Stock("bomb") ? "=explosiveName|qudBombName=" : raw == Stock("mine") ? "=explosiveName|qudMineName=" : null;
            return key != null && Strings.TryGetString(ExplosiveScope, key, out string template)
                ? template.StartReplace().SetArgument("sourceName", SourceName(blueprint, source), Silent: true).ToString()
                : raw;
        }

        internal static string Project(GameObject item, string raw)
        {
            if (raw != item.DisplayNameBase)
                return raw;
            if (Detonated.TryGetValue(item, out var detonated) && detonated.Original == raw)
                return detonated.Display;
            if (item.GetPart<Tinkering_Mine>() is Tinkering_Mine mine)
            {
                if (mine.Explosive is GameObject payload)
                    return ExplosiveName(payload.Blueprint, payload.Render?.DisplayName, raw);
                if (raw == item.GetStringProperty(MineRaw) && item.GetStringProperty(MineBlueprint) is string explosive)
                    return ExplosiveName(explosive, item.GetStringProperty(MineSource), raw);
                if (item.Blueprint == "MineShell" && SourceName(item.Blueprint, raw) is string shell && shell != raw)
                    return shell + "〔第2轮〕";
            }
            if (item.Blueprint == "TinkerTurret" && raw == item.GetStringProperty(TurretRaw)
                && item.GetStringProperty(TurretBlueprint) is string blueprint)
            {
                string weapon = item.GetStringProperty(TurretSource);
                if (weapon == null && Strings.TryGetString(TurretOverride + blueprint, raw, out string configured))
                    return configured + "〔第2轮〕";
                if (weapon != null && Strings.TryGetString(TurretScope, "=weaponName|qudTurretName=", out string template))
                    return template.StartReplace().SetArgument("weaponName", SourceName(blueprint, weapon), Silent: true).ToString();
            }
            return raw;
        }

        private static void SetTurretName(GameObject turret, string name, GameObject weapon)
        {
            turret.DisplayName = name;
            if (!QuestText.IsChinese)
                return;
            bool configured = !string.IsNullOrEmpty(weapon.GetTagOrStringProperty("TurretName"));
            string source = configured ? null : weapon.Render?.DisplayName;
            if (configured ? !Strings.TryGetString(TurretOverride + weapon.Blueprint, name, out _) : string.IsNullOrEmpty(source))
                return;
            turret.SetStringProperty(TurretRaw, name);
            turret.SetStringProperty(TurretBlueprint, weapon.Blueprint);
            if (source != null)
                turret.SetStringProperty(TurretSource, source);
        }

        private static string AmmoNotice(string original)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(AmmoScope, "Ammo", out string template))
                return original;
            int end = original.IndexOf(AmmoSuffix, AmmoPrefix.Length, StringComparison.Ordinal);
            return end > AmmoPrefix.Length ? template.StartReplace().SetArgument("turret", original[AmmoPrefix.Length..end],
                Silent: true).ToString() : original;
        }

        private static string Snapshot(Tinkering_Mine mine)
        {
            if (!QuestText.IsChinese || mine.ParentObject?.Render is not Render render || mine.Explosive is not GameObject payload)
                return null;
            string reviewed = CharacterSheetText.Frame("QudL10n.CombatDamage.DetonatedMine", "Name",
                ("name", CreatureNoticeText.VisibleName(mine.ParentObject, shortName: true)));
            if (!string.IsNullOrEmpty(reviewed) && reviewed != render.DisplayName)
                return reviewed;
            string display = ExplosiveName(payload.Blueprint, payload.Render?.DisplayName, render.DisplayName);
            return display == render.DisplayName ? null : display;
        }

        private static void Transfer(Render render, string original, GameObject payload, string display)
        {
            render.DisplayName = original;
            if (display == null)
                return;
            Detonated.Remove(payload);
            Detonated.Add(payload, new DetonatedName { Original = original, Display = display });
        }

        private static void SetMineName(Render render, string original, GameObject payload)
        {
            render.DisplayName = original;
            if (!QuestText.IsChinese || render.ParentObject is not GameObject shell || payload.Render?.DisplayName is not string source)
                return;
            shell.SetStringProperty(MineRaw, original);
            shell.SetStringProperty(MineBlueprint, payload.Blueprint);
            shell.SetStringProperty(MineSource, source);
        }

        private static string StateLabel(string original) =>
            QuestText.IsChinese && Strings.TryGetString(MineState, original, out string translated) ? translated : original;

        private static string TimerLabel(string original, int seconds) =>
            QuestText.IsChinese && Strings.TryGetString(MineState, "Timer", out string template)
                ? template.StartReplace().SetArgument("seconds", seconds, Silent: true).ToString() : original;

        private static TextBuilder Disarmed(TextBuilder description, string subject, string suffix)
        {
            const string context = "QudL10n.LOC-008124";
            const string key = "=object.exactCapitalItHas= been disarmed.";
            return QuestText.IsChinese && Strings.TryGetString(context, key, out string translated)
                ? description.Compound(translated) : description.Compound(subject).Append(suffix);
        }

        private static IEnumerable<CodeInstruction> MineDisplay(List<CodeInstruction> code)
        {
            int literal = code.FindIndex(op => op.LoadsConstant(" sec}}]}}"));
            var add = AccessTools.Method(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTag));
            int timer = literal < 0 ? -1 : code.FindIndex(literal + 1, op => op.Calls(add)) - 1;
            if (timer <= literal || !code[timer].LoadsConstant(0L) || !PlaceNameGenerationPatch.Unlabelled(code[timer]))
                return code;
            var labels = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsConstant("empty") || code[i].LoadsConstant("disarmed")).ToArray();
            if (labels.Length != 2 || labels.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i + 1])))
                return code;
            var edits = labels.Select(i => (Index: i + 1, Code: new[] { CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(StateLabel)) })).ToList();
            edits.Add((timer, new[] { new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.LoadField(typeof(Tinkering_Mine), nameof(Tinkering_Mine.Timer)),
                CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(TimerLabel)) }));
            foreach (var edit in edits.OrderByDescending(edit => edit.Index))
                code.InsertRange(edit.Index, edit.Code);
            return code;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            var displayField = AccessTools.Field(typeof(Render), nameof(Render.DisplayName));
            if (original.DeclaringType == typeof(Tinkering_LayMine))
            {
                int store = code.FindIndex(op => op.StoresField(displayField));
                if (store >= 0 && PlaceNameGenerationPatch.Unlabelled(code[store]))
                {
                    code[store] = CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(SetMineName));
                    code.Insert(store, new CodeInstruction(OpCodes.Ldarg_0));
                }
                return code;
            }
            if (original.Name == nameof(Tinkering_Mine.HandleEvent))
            {
                if (original.GetParameters()[0].ParameterType == typeof(GetDisplayNameEvent))
                    return MineDisplay(code);
                var compound = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Compound), new[] { typeof(string) });
                var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
                int suffix = code.FindIndex(op => op.LoadsConstant(" been disarmed."));
                if (suffix > 0 && code[suffix - 1].Calls(compound) && code[suffix + 1].Calls(append)
                    && PlaceNameGenerationPatch.Unlabelled(code[suffix - 1]) && PlaceNameGenerationPatch.Unlabelled(code[suffix + 1]))
                {
                    code[suffix + 1] = CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(Disarmed));
                    code.RemoveAt(suffix - 1);
                }
                return code;
            }
            if (original.DeclaringType == typeof(IntegratedWeaponHosts))
            {
                var get = AccessTools.DeclaredMethod(typeof(IntegratedWeaponHosts), nameof(IntegratedWeaponHosts.GetTurretNameFromWeapon));
                var set = AccessTools.PropertySetter(typeof(GameObject), nameof(GameObject.DisplayName));
                int setter = code.FindIndex(op => op.Calls(get)) + 1;
                int literal = code.FindIndex(op => op.LoadsConstant(AmmoPrefix));
                int notice = literal < 0 ? 0 : code.FindIndex(literal + 1, op => op.operand is MethodInfo method
                    && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat)) + 1;
                if (setter <= 0 || !code[setter].Calls(set) || notice <= setter || !PlaceNameGenerationPatch.Unlabelled(code[setter])
                    || !PlaceNameGenerationPatch.Unlabelled(code[notice]))
                    return code;
                code.Insert(notice, CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(AmmoNotice)));
                code[setter] = CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(SetTurretName));
                code.Insert(setter, new CodeInstruction(OpCodes.Ldarg_0));
                return code;
            }

            var source = AccessTools.Field(typeof(Tinkering_Mine), nameof(Tinkering_Mine.Explosive));
            int savePayload = code.FindIndex(op => op.LoadsField(source)) + 1;
            int clear = code.FindIndex(op => op.Calls(AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.SetExplosive))));
            int transfer = code.FindIndex(op => op.StoresField(displayField));
            if (savePayload <= 0 || !code[savePayload].IsStloc() || clear <= savePayload || transfer <= clear
                || !PlaceNameGenerationPatch.Unlabelled(code[clear]) || !PlaceNameGenerationPatch.Unlabelled(code[transfer]))
                return code;
            var snapshot = generator.DeclareLocal(typeof(string));
            code[transfer] = CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(Transfer));
            code.InsertRange(transfer, new[] { CodeInstruction.LoadLocal(code[savePayload].LocalIndex()),
                new CodeInstruction(OpCodes.Ldloc, snapshot) });
            code.InsertRange(clear, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                CodeInstruction.Call(typeof(DeploymentNamePatch), nameof(Snapshot)), new CodeInstruction(OpCodes.Stloc, snapshot) });
            return code;
        }
    }
}
