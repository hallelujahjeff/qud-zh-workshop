namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;

    internal static class CreatureNoticeText
    {
        internal const string Prefix = "QudL10n.RightPanelLog.";

        internal static bool TryText(string original, string name, out string text)
        {
            text = null;
            return QuestText.IsChinese && !string.IsNullOrEmpty(original)
                && Strings.TryGetString(Prefix + name, original, out text) && !string.IsNullOrEmpty(text);
        }

        internal static string Lookup(string original, string name)
            => TryText(original, name, out string text) ? text : original;

        internal static string ReactionName(GameObject actor)
            => GeneratedBlueprintText.Name(actor.Blueprint, CombatNoticeText.Actor(actor));

        internal static string VisibleName(GameObject item, bool shortName = false)
            => NativeParameterReplacers.StripRoundMarks(item.GetDisplayName(Visible: true, WithoutTitles: shortName,
                Short: shortName, IncludeImplantPrefix: true));

        internal static string VisibleActor(GameObject actor)
            => actor.IsPlayer() ? "你" : NativeParameterReplacers.StripRoundMarks(actor.GetDisplayName(
                Visible: true, WithoutTitles: true, Short: true, Reference: true, IncludeImplantPrefix: true));
    }

    [HarmonyPatch(typeof(Belcher), nameof(Belcher.Cast))]
    internal static class BelchNoticePatch
    {
        private const string Line = "LOC-005860";
        private const string Verb = "Narrative.Belcher.BelchVerb";
        private const string Direction = "Narrative.Belcher.BelchPreposition";

        private static string Picker(string original, Belcher mutation)
            => AbilityStatusText.Match("AbilityName", mutation.EventKey, original) is string label
                ? NativeParameterReplacers.StripRoundMarks(label) : original;

        private static string Present(string original, Belcher mutation, GameObject actor,
            Dictionary<string, int> counts, Dictionary<string, GameObject> examples)
        {
            if (!QuestText.IsChinese || !string.IsNullOrEmpty(mutation.BelchAdverb)
                || !CreatureNoticeText.TryText(mutation.BelchVerb, Verb, out string verb)
                || !CreatureNoticeText.TryText(mutation.BelchPreposition, Direction, out string direction)
                || !CreatureNoticeText.TryText("Quantity", Line, out string quantity)
                || !CreatureNoticeText.TryText(original.EndsWith("!", StringComparison.Ordinal) ? "Hostile" : "Friendly", Line, out string frame))
                return original;
            var names = new List<string>(counts.Count);
            foreach (var pair in counts)
            {
                string name = CreatureNoticeText.VisibleName(examples[pair.Key], shortName: true);
                names.Add(NativeParameterReplacers.StripRoundMarks(quantity).StartReplace()
                    .SetArgument("count", pair.Value, Silent: true).SetArgument("name", name, Silent: true).ToString());
            }
            return frame.StartReplace()
                .SetArgument("subject", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(actor)), Silent: true)
                .SetArgument("action", NativeParameterReplacers.StripRoundMarks(verb + direction), Silent: true)
                .SetArgument("spawns", names, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var output = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var visible = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.Visible), new[] { typeof(GameObject) });
            var count = AccessTools.Constructor(typeof(Dictionary<string, int>), new[] { typeof(int) });
            var example = AccessTools.Constructor(typeof(Dictionary<string, GameObject>), new[] { typeof(int) });
            int counts = code.FindIndex(op => op.opcode == OpCodes.Newobj && Equals(op.operand, count));
            int examples = code.FindIndex(op => op.opcode == OpCodes.Newobj && Equals(op.operand, example));
            int actor = code.FindIndex(op => op.Calls(visible));
            var sites = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(output) && code[i - 1].opcode == OpCodes.Ldc_I4_1
                && code[i - 2].opcode == OpCodes.Ldnull && code[i - 3].Calls(AccessTools.Method(typeof(object), nameof(object.ToString))))
                .ToArray();
            if (sites.Length != 1 || actor < 2 || counts < actor || examples < counts || sites[0] <= examples + 1
                || !code[actor - 2].IsLdloc() || code[actor - 1].opcode != OpCodes.Ldfld
                || code[actor - 1].operand is not FieldInfo field || field.FieldType != typeof(GameObject)
                || !code[counts + 1].IsStloc() || !code[examples + 1].IsStloc()
                || !PlaceNameGenerationPatch.Unlabelled(code[sites[0] - 2]))
                return code;
            code.InsertRange(sites[0] - 2, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(code[actor - 2].opcode, code[actor - 2].operand), new CodeInstruction(OpCodes.Ldfld, field),
                new CodeInstruction(OpCodes.Ldloc, code[counts + 1].operand),
                new CodeInstruction(OpCodes.Ldloc, code[examples + 1].operand),
                CodeInstruction.Call(typeof(BelchNoticePatch), nameof(Present)) });
            var picker = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickBurst),
                new[] { typeof(int), typeof(int), typeof(bool), typeof(AllowVis), typeof(string) });
            int title = code.FindIndex(op => op.Calls(picker));
            if (title > 0 && code[title - 1].LoadsConstant("Belch"))
            {
                var load = CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[title]);
                code.InsertRange(title, new[] { load, CodeInstruction.Call(typeof(BelchNoticePatch), nameof(Picker)) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class InteractionDisplayLiteralPatch
    {
        private const string Dialogue = "QudL10n.DialogueFaction.Actions";
        private const string Keyboard = "QudL10n.SystemUI.Accessibility";
        private const string Destination = "QudL10n.LOC-013704";
        private const string CyberneticRules = "QudL10n.ItemEquipment.Interaction.CyberneticRules";
        private static readonly (int Token, string Caller, string Literal, string Scope, string Key, bool Compact)[] Sites =
        {
            (0x06000D3D, "UAP_VirtualKeyboard::SetNumbersLayout", "abc", Keyboard, "Keyboard_Letters", true),
            (0x06000D3E, "UAP_VirtualKeyboard::SetSymbolsLayout", "abc", Keyboard, "Keyboard_Letters", true),
            (0x06002725, "Qud.API.ConversationsAPI::addSimpleRootInformationOption", "I have more to ask.", Dialogue, null, false),
            (0x06002967, "Qud.UI.Credits::UpdateMenuBars", "space", "QudL10n.SystemUI.ControlLabels", null, true),
            (0x06006025, "XRL.World.GameObject::PullDown", "Current location", Destination, null, true),
            (0x06006025, "XRL.World.GameObject::PullDown", "Center", Destination, null, true),
            (0x06006025, "XRL.World.GameObject::PullDown", "Arrival location", Destination, null, true),
            (0x06006025, "XRL.World.GameObject::PullDown", "Select a destination", Destination, null, false),
            (0x06007F30, "XRL.World.Conversations.Parts.PaxInfectLimb::HandleEvent", "{{g|[Select limb to infect]}}", Dialogue, null, false),
            (0x06007F5B, "XRL.World.Conversations.Parts.StartFight::HandleEvent", "{{R|[Fight]}}", Dialogue, null, false),
            (0x06008BFA, "XRL.World.Effects.QuantumStabilized::HandleEvent", "stable", "QudL10n.LOC-012073", null, true),
            (0x06009925, "XRL.World.Parts.GiantClamProperties::TeleportToClamWorld",
                "This zone didn't build properly, do you wish to rebuild it?", "QudL10n.WorldExploration.Obstructions", null, false),
            (0x06009C51, "XRL.World.Parts.ShugruithChord::AppendRules", "\n• Omniphase", "QudL10n.ItemEquipment.Interaction.RelicRules", null, false),
            (0x06009E53, "XRL.World.Parts.CyberneticsCommunicationsInterlock::HandleEvent",
                "For mutants, the first communications interlock allows the use of Rebuke Robot at a level of ability comparable to that of a True Kin with no communications interlock.",
                CyberneticRules, null, false),
            (0x06009E5F, "XRL.World.Parts.CyberneticsCustomVisage::ApplyVisage",
                "Choose a model faction for your facial reconstruction.", "QudL10n.LOC-013748", null, false),
            (0x0600B879, "XRL.World.Parts.EnergyCellRack::HandleEvent", "{{y|[{{K|no cells}}]}}", "QudL10n.LOC-012273", null, false),
            (0x0600B879, "XRL.World.Parts.EnergyCellRack::HandleEvent", "{{y|[1 cell]}}", "QudL10n.LOC-012273", null, false),
            (0x0600B7CD, "XRL.World.Parts.ArtificialIntelligence::HandleEvent", "{{y|[{{K|deactivated}}]}}", "QudL10n.ItemEquipment.Interaction.Robot", null, false),
            (0x0600B7CE, "XRL.World.Parts.ArtificialIntelligence::HandleEvent", "Deactivated: Currently without power.", "QudL10n.LOC-008074", null, false),
            (0x0600B7CE, "XRL.World.Parts.ArtificialIntelligence::HandleEvent", "Deactivated: Currently switched off.", "QudL10n.LOC-008074", null, false),
            (0x0600B7CE, "XRL.World.Parts.ArtificialIntelligence::HandleEvent", "Deactivated: Currently non-functional.", "QudL10n.LOC-008074", null, false),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Sites.Select(site => (site.Token, site.Caller)).Distinct()
                .Select(site => FixedNoticePatch.FindCaller(site.Token, site.Caller)).Where(method => method != null);

        private static string Text(string original, string scope, string key)
            => ClassicInterfaceText.Find(scope, key ?? original) ?? original;

        private static string CompactText(string original, string scope, string key)
            => NativeParameterReplacers.StripRoundMarks(Text(original, scope, key));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var edits = new List<(int Index, string Scope, string Key, bool Compact)>();
            foreach (var site in Sites.Where(site => site.Token == original.MetadataToken))
            {
                var matches = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(site.Literal)).ToArray();
                if (matches.Length == 1 && code[matches[0] + 1].blocks.Count == 0)
                    edits.Add((matches[0], site.Scope, site.Key, site.Compact));
            }
            foreach (var edit in edits.OrderByDescending(item => item.Index))
                code.InsertRange(edit.Index + 1, new[]
                {
                    new CodeInstruction(OpCodes.Ldstr, edit.Scope),
                    edit.Key == null ? new CodeInstruction(OpCodes.Ldnull) : new CodeInstruction(OpCodes.Ldstr, edit.Key),
                    CodeInstruction.Call(typeof(InteractionDisplayLiteralPatch), edit.Compact ? nameof(CompactText) : nameof(Text)),
                });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class JourneyConfirmationDisplayPatch
    {
        private const string Panel = CreatureNoticeText.Prefix;
        private const string Destination = "QudL10n.LOC-013704";
        private const string EntombPrefix = "The sealing mechanisms inside this sarcophagus will certainly kill you if you close ";
        private const string EntombTail = " inside. Are you sure you want to enter the sarcophagus?\n\nType 'ENTOMB' to confirm.";
        private static readonly (int Token, string Caller, string Anchor, Type[] Join, string Renderer)[] Sites =
        {
            (0x06003A5C, "XRL.PopulationManager::RollOneFrom", "Error generating population:",
                new[] { typeof(string), typeof(string), typeof(string) }, nameof(PopulationFailure)),
            (0x06006025, "XRL.World.GameObject::PullDown", ", ", new[] { typeof(string), typeof(string), typeof(string) }, nameof(Note)),
            (0x06006025, "XRL.World.GameObject::PullDown", " (", new[] { typeof(string), typeof(string), typeof(string), typeof(string) }, nameof(Direction)),
            (0x06006025, "XRL.World.GameObject::PullDown", " (C)", new[] { typeof(string), typeof(string) }, nameof(Center)),
            (0x06006CC1, "XRL.World.ZoneManager::GenerateZone", "Zone build failure:",
                new[] { typeof(string), typeof(string) }, nameof(ZoneFailure)),
            (0x060087BF, "XRL.World.Effects.DeepDream::Crungle", "You woke from a long, convincing dream and returned to your life as the ",
                new[] { typeof(string[]) }, nameof(Dream)),
            (0x06009841, "XRL.World.Parts.Combat::FireMissileWeapon", "You do not have ",
                new[] { typeof(string), typeof(string), typeof(string) }, nameof(NoMissileWeapon)),
            (0x06009A5D, "XRL.World.Parts.Engulfing::HandleEvent", "You cannot fly while engulfing ",
                new[] { typeof(string), typeof(string), typeof(string) }, nameof(EngulfingFlight)),
            (0x0600A392, "XRL.World.Parts.ReshephsCrypt::FireEvent", EntombTail,
                new[] { typeof(string), typeof(string), typeof(string) }, nameof(Entomb)),
            (0x0600B879, "XRL.World.Parts.EnergyCellRack::HandleEvent", "{{y|[",
                new[] { typeof(string), typeof(string), typeof(string) }, nameof(RackCellCount)),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Sites.Select(site => (site.Token, site.Caller)).Distinct()
                .Select(site => FixedNoticePatch.FindCaller(site.Token, site.Caller)).Where(method => method != null);

        private static string Note(string location, string separator, string note)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Destination, "=location=, =noteText=", ("location", location), ("noteText", note)) : null)
                ?? string.Concat(location, separator, note);

        private static string Direction(string location, string open, string direction, string close)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Destination, "=location= (" + direction + ")", ("location", location)) : null)
                ?? string.Concat(location, open, direction, close);

        private static string Center(string location, string original)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Destination, "=location= (C)", ("location", location)) : null)
                ?? string.Concat(location, original);

        private static string Dream(string[] fragments, XRL.World.Effects.DeepDream dream)
        {
            if (!QuestText.IsChinese || fragments.Length != 5 || dream.Target is not GameObject target)
                return string.Concat(fragments);
            string kind = GeneratedBlueprintText.Name(target.Blueprint, fragments[1]);
            string name = GeneratedBlueprintText.Name(target.Blueprint, fragments[3]);
            string identity = string.IsNullOrEmpty(name) || string.IsNullOrEmpty(kind) ? kind + name
                : string.Equals(ConsoleLib.Console.ColorUtility.StripFormatting(name), ConsoleLib.Console.ColorUtility.StripFormatting(kind), StringComparison.OrdinalIgnoreCase)
                    ? name : kind + "「" + name + "」";
            return CharacterSheetText.Frame("QudL10n.QuestJournal.DeepDream", "Woke", ("identity", identity)) ?? string.Concat(fragments);
        }

        private static string Entomb(string prefix, string pronoun, string tail)
            => ClassicInterfaceText.Find("QudL10n.LOC-003478", EntombPrefix + "=reflexive=" + EntombTail) ?? string.Concat(prefix, pronoun, tail);

        private static string NoMissileWeapon(string prefix, string article, string tail)
        {
            string original = string.Concat(prefix, article, tail);
            return ClassicInterfaceText.Find("QudL10n.LOC-014658", original) ?? original;
        }

        private static string EngulfingFlight(string prefix, string target, string tail)
            => (QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.LOC-014667",
                "You cannot fly while engulfing =target.exactDefiniteName=.", ("target", target)) : null)
                ?? string.Concat(prefix, target, tail);

        private static string RackCellCount(string prefix, string count, string tail)
            => (QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.LOC-012273", "{{y|[=count= cells]}}", ("count", count)) : null)
                ?? string.Concat(prefix, count, tail);

        private static string PopulationFailure(string prefix, string table, string tail)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Panel + "LOC-000471", "Statement", ("table", table),
                ("contact", "support@freeholdgames.com")) : null) ?? string.Concat(prefix, table, tail);

        private static string ZoneFailure(string prefix, string detail)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Panel + "LOC-001123", "Error", ("detail", detail)) : null)
                ?? string.Concat(prefix, detail);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            foreach (var site in Sites.Where(site => site.Token == original.MetadataToken))
            {
                int[] anchors = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsConstant(site.Anchor)).ToArray();
                if (anchors.Length != 1)
                    continue;
                var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), site.Join);
                int anchor = anchors[0] + 1;
                int join = code.FindIndex(anchor, Math.Min(48, code.Count - anchor), op => op.Calls(concat));
                if (join < 0)
                    continue;
                if (site.Renderer == nameof(Dream))
                {
                    code.Insert(join, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[join]));
                    join++;
                }
                code[join].operand = AccessTools.DeclaredMethod(typeof(JourneyConfirmationDisplayPatch), site.Renderer);
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class PartNoticeDisplayPatch
    {
        private const string Log = CreatureNoticeText.Prefix;
        private const string Journal = "QudL10n.QuestJournal.";
        private const string Dance = Log + "DanceRitual";
        private const string Slam = "You must have a cudgel equipped in order to use slam.";
        private static readonly (int Token, string Caller, string Anchor, int Loc)[] Sites =
        {
            (0x06008F43, "XRL.World.Effects.MutationInfection::FireEvent", "You gain ", 2479),
            (0x06008F43, "XRL.World.Effects.MutationInfection::FireEvent", "Your larva gestated and you gained the ", 2480),
            (0x060093B7, "XRL.World.Parts.GritGateMainframeTerminal::HandleEvent", " unresponsive.", 2684),
            (0x060099D3, "XRL.World.Parts.TabulaRasae::HandleEvent", "Your attack does not affect ", 3003),
            (0x060099D4, "XRL.World.Parts.TabulaRasae::HandleEvent", "The Tabula Rasae adapt to ", 3004),
            (0x06009B68, "XRL.World.Parts.HologramInvulnerability::HandleEvent", " passes harmlessly through ", 3126),
            (0x06009C28, "XRL.World.Parts.NephalProperties::HandleEvent", "A sphere of light in the chord of ", 3150),
            (0x06009C2D, "XRL.World.Parts.NephalProperties::TryPacify", " in pacification and radiates a chord of light.", 3151),
            (0x0600A1CB, "XRL.World.Parts.StatOnEat::FireEvent", "You ate ", 3387),
            (0x0600AEC9, "XRL.World.Parts.Tonic::FireEvent", " destroyed.", 4130),
            (0x0600BBF0, "XRL.World.Parts.PlayerDanceRitual::ExecuteMove", " steps ", 4636),
            (0x0600BBF3, "XRL.World.Parts.PlayerDanceRitual::PassStep", "&GYou executed that step correctly! [", 4637),
            (0x0600BBF4, "XRL.World.Parts.PlayerDanceRitual::FailStep", "&RYou executed that step incorrectly! [", 4638),
            (0x0600BBF5, "XRL.World.Parts.PlayerDanceRitual::FailDance", "The dance ended in failure! [", 4639),
            (0x0600BBF6, "XRL.World.Parts.PlayerDanceRitual::SuccessDance", "The dance ended in success! [", 4640),
            (0x0600C3F3, "XRL.World.Parts.Skill.Cudgel_Slam::FireEvent", Slam, 11176),
            (0x0600C7A8, "XRL.World.Parts.Mutation.PackRat::FireEvent", " to work up the willpower to drop something!", 5643),
            (0x0600CAF4, "XRL.World.Parts.Mutation.Decarbonizer::ShutDownTargeting", " goes offline.", 5880),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Sites.Select(site => (site.Token, site.Caller)).Distinct()
                .Select(site => FixedNoticePatch.FindCaller(site.Token, site.Caller)).Where(method => method != null);

        private static string Frame(string scope, string key, string name, string value)
            => CharacterSheetText.Frame(scope, key, (name, value));

        private static string Join(string prefix, string name, string suffix, int loc)
        {
            if (QuestText.IsChinese)
            {
                string translated = loc switch
                {
                    2479 => Frame(Log + "LOC-002479", "Mutation", "mutation", name),
                    2480 => Frame(Journal + "MutationInfection", "Mutation", "mutation", name),
                    3004 => Adaptation(name),
                    3150 => Frame(Log + "LOC-003150", "Absorbed", "name", name),
                    3387 => Frame(Journal + "Eating", "Meal", "food", CombatNoticeText.Reference(name)),
                    4637 => DanceResult("StepRight", name),
                    4638 => DanceResult("StepWrong", name),
                    4639 => DanceResult("DanceFailed", name),
                    4640 => DanceResult("DanceSucceeded", name),
                    _ => null,
                };
                if (translated != null)
                    return translated;
            }
            return string.Concat(prefix, name, suffix);
        }

        private static string Adaptation(string attribute)
        {
            const string scope = Log + "LOC-003004";
            return Strings.TryGetString(scope, "Attribute." + attribute.ToLowerInvariant(), out string name)
                ? Frame(scope, "Adaptation", "attribute", name)
                : ClassicInterfaceText.Find(scope, "UnknownAdaptation");
        }

        private static string DanceResult(string key, string reason)
        {
            string detail = string.IsNullOrEmpty(reason) ? "" : "［" +
                NativeParameterReplacers.StripRoundMarks(Strings.TryGetString(Dance, reason, out string translated) ? translated : reason) + "］";
            return Frame(Dance, key, "detail", detail);
        }

        private static string DanceMove(string color, string actor, string verb, string direction)
        {
            if (QuestText.IsChinese)
            {
                string shownActor = actor switch { "Player" => "你", "Opponent" => "对手", _ => actor };
                string shownDirection = direction?.ToUpperInvariant() switch
                {
                    "N" or "NE" or "E" or "SE" or "S" or "SW" or "W" or "NW" => "向" + XRL.Rules.Directions.GetExpandedDirection(direction),
                    "U" or "<" => "向上",
                    "D" or ">" => "向下",
                    _ => "",
                };
                return CharacterSheetText.Frame(Log + "LOC-004636", "Statement",
                    ("actor", shownActor), ("direction", shownDirection)) ?? string.Concat(color, actor, verb, direction);
            }
            return string.Concat(color, actor, verb, direction);
        }

        private static string Present(string original, IPart part, object context, int loc)
        {
            if (!QuestText.IsChinese)
                return original;
            return (loc switch
            {
                2684 => Frame(Log + "LOC-002684", "Inactive", "terminal", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true)),
                3003 => Frame(Log + "LOC-003003", "Your attack does not affect =objectName1=.", "objectName1",
                    CreatureNoticeText.VisibleName(part.ParentObject)),
                3126 when context is BeforeApplyDamageEvent damage => CharacterSheetText.Frame(Log + "LOC-003126", "PassedThrough",
                    ("attacker", CombatNoticeText.Actor(damage.Actor)), ("target", CombatNoticeText.Actor(damage.Object))),
                3151 => Frame(Log + "LOC-003151", "Pacified", "speaker", CombatNoticeText.Actor(The.Speaker)),
                4130 when context is GameObject target => CharacterSheetText.Frame(Log + "LOC-004130", "Failed",
                    ("item", CreatureNoticeText.VisibleName(part.ParentObject)), ("target", CreatureNoticeText.VisibleActor(target))),
                5643 when part is XRL.World.Parts.Mutation.PackRat packRat => Frame(Log + "LOC-005643", "Wait", "rounds",
                    packRat.DropCooldown.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                5880 => Frame(Log + "LOC-005880", "Offline", "owner", CreatureNoticeText.VisibleActor(part.ParentObject)),
                11176 => ClassicInterfaceText.Find(Log + "CudgelSlam", Slam),
                _ => null,
            }) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            foreach (var site in Sites.Where(site => site.Token == original.MetadataToken))
            {
                var matches = code.Select((op, index) => (op, index)).Where(pair => pair.op.LoadsConstant(site.Anchor)).ToArray();
                if (matches.Length != 1)
                    continue;
                int anchor = matches[0].index;
                int join = site.Loc == 11176 ? anchor : code.FindIndex(anchor + 1, Math.Min(35, code.Count - anchor - 1),
                    op => op.operand is MethodInfo method && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat));
                if (join < 0 || !PlaceNameGenerationPatch.Unlabelled(code[join + 1]))
                    continue;

                if (site.Loc == 4636)
                {
                    if (code[join].Calls(AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                        new[] { typeof(string), typeof(string), typeof(string), typeof(string) })))
                        code[join].operand = AccessTools.DeclaredMethod(typeof(PartNoticeDisplayPatch), nameof(DanceMove));
                }
                else if (site.Loc is 2479 or 2480 or 3004 or 3150 or 3387 or >= 4637 and <= 4640)
                {
                    if (((MethodInfo)code[join].operand).GetParameters().Length != 3)
                        continue;
                    var call = CodeInstruction.Call(typeof(PartNoticeDisplayPatch), nameof(Join));
                    code[join].opcode = OpCodes.Ldc_I4;
                    code[join].operand = site.Loc;
                    code.Insert(join + 1, call);
                }
                else
                {
                    var context = site.Loc switch
                    {
                        3126 => CodeInstruction.LoadArgument(1),
                        4130 => CodeInstruction.LoadLocal(0),
                        _ => new CodeInstruction(OpCodes.Ldnull),
                    };
                    code.InsertRange(join + 1, new[] { CodeInstruction.LoadArgument(0), context,
                        new CodeInstruction(OpCodes.Ldc_I4, site.Loc), CodeInstruction.Call(typeof(PartNoticeDisplayPatch), nameof(Present)) });
                }
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class PartInteractionDisplayPatch
    {
        private const string Log = CreatureNoticeText.Prefix;
        private static readonly (int Token, string Caller, string Anchor, int Loc, int? SubjectLocal, bool Popup)[] Sites =
        {
            (0x060093F3, "XRL.World.Parts.LoveTonicApplicator::FireEvent", " the love tonic with no effect.", 2685, 2, false),
            (0x06009916, "XRL.World.Parts.GelatenousPalmProperties::FireEvent", " lost in the goop!", 2909, 0, false),
            (0x06009A80, "XRL.World.Parts.EngulfingDescends::FireEvent", "You melt through the floor and descend with your meal.", 3066, null, true),
            (0x06009A80, "XRL.World.Parts.EngulfingDescends::FireEvent", "&y engulfing you melts through the floor! You fall to the level below.", 3067, null, true),
            (0x06009ADE, "XRL.World.Parts.FugueOnStep::Activate", " and vibrate through spacetime.", 3100, null, false),
            (0x06009ADE, "XRL.World.Parts.FugueOnStep::Activate", " through spacetime.", 3101, null, false),
            (0x06009D52, "XRL.World.Parts.SupplyableIntegratedHost::AttemptSupply", " no supplies.", 3253, null, true),
            (0x06009D52, "XRL.World.Parts.SupplyableIntegratedHost::AttemptSupply", "You have no supplies that ", 3254, null, true),
            (0x0600A357, "XRL.World.Parts.QuantumRippler::HandleEvent", " under the pressure of normality and", 3465, null, false),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Sites.Select(site => (site.Token, site.Caller)).Distinct()
                .Select(site => FixedNoticePatch.FindCaller(site.Token, site.Caller)).Where(method => method != null);

        private static string Present(string original, IPart part, GameObject subject, int loc)
        {
            if (!QuestText.IsChinese)
                return original;
            string scope = Log + "LOC-" + loc.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            return (loc switch
            {
                2685 => CharacterSheetText.Frame(scope, "NoEffect", ("target", CombatNoticeText.Actor(subject))),
                2909 => CharacterSheetText.Frame(scope, "Lost", ("item", CreatureNoticeText.VisibleName(subject))),
                3066 => ClassicInterfaceText.Find("QudL10n.LOC-003068", original),
                3067 => CharacterSheetText.Frame(Log + "EngulfingDescends", "Swallowed", ("engulfer", CombatNoticeText.Name(part.ParentObject))),
                3100 => CharacterSheetText.Frame(scope, "You step on =objectName1= and vibrate through spacetime.",
                    ("objectName1", CreatureNoticeText.VisibleName(part.ParentObject))),
                3101 => CharacterSheetText.Frame(scope, "Activated", ("actor", CombatNoticeText.Actor(subject)),
                    ("trap", CreatureNoticeText.VisibleName(part.ParentObject))),
                3253 => CharacterSheetText.Frame(scope, "NoNeed", ("device", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true))),
                3254 => CharacterSheetText.Frame(scope, "NoStock", ("device", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true))),
                3465 => CharacterSheetText.Frame(scope, "Imploded", ("item", CombatNoticeText.Name(part.ParentObject))),
                _ => null,
            }) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var log = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
            foreach (var site in Sites.Where(site => site.Token == original.MetadataToken).Reverse())
            {
                int anchor = code.FindIndex(op => op.LoadsConstant(site.Anchor));
                if (anchor < 0)
                    continue;
                var sink = site.Popup ? popup : log;
                int call = code.FindIndex(anchor + 1, Math.Min(48, code.Count - anchor - 1), op => op.Calls(sink));
                int message = call - (site.Popup ? 8 : 3);
                if (message < anchor || !PlaceNameGenerationPatch.Unlabelled(code[message + 1]))
                    continue;
                if (site.Loc == 3066 ? message != anchor : message == anchor || code[message].operand is not MethodInfo method
                    || method.DeclaringType != typeof(string) || method.Name != nameof(string.Concat))
                    continue;
                if (site.SubjectLocal is int local && original.GetMethodBody().LocalVariables[local].LocalType != typeof(GameObject))
                    continue;
                var subject = site.SubjectLocal is int index ? CodeInstruction.LoadLocal(index) : site.Loc == 3101
                    ? CodeInstruction.LoadArgument(1) : new CodeInstruction(OpCodes.Ldnull);
                code.InsertRange(message + 1, new[] { CodeInstruction.LoadArgument(0), subject,
                    new CodeInstruction(OpCodes.Ldc_I4, site.Loc), CodeInstruction.Call(typeof(PartInteractionDisplayPatch), nameof(Present)) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MentalShieldNoticePatch
    {
        private const string Raw = "Your mental attack does not affect =target=.";
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(MentalShield), nameof(MentalShield.HandleEvent), new[] { typeof(BeforeApplyDamageEvent) }),
            AccessTools.Method(typeof(MentalShield), nameof(MentalShield.HandleEvent), new[] { typeof(BeginMentalDefendEvent) }),
        };

        private static string Present(string original, MentalShield shield)
            => !QuestText.IsChinese ? original : CharacterSheetText.Frame(CreatureNoticeText.Prefix + "LOC-002574", Raw,
                ("target", CreatureNoticeText.ReactionName(shield.ParentObject))) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int prefix = code.FindIndex(op => op.LoadsConstant("Your mental attack does not affect "));
            for (int i = prefix + 1; prefix >= 0 && i < code.Count; i++)
                if (code[i].Calls(concat) && code[i - 1].LoadsConstant("."))
                {
                    code.InsertRange(i + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(MentalShieldNoticePatch), nameof(Present)) });
                    break;
                }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TrollBuddingNoticePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(TrollKing), nameof(TrollKing.CheckSpawn)),
            AccessTools.Method(typeof(TrollKing), nameof(TrollKing.StopBudding)),
        };

        private static string Present(string original, TrollKing effect, int branch)
        {
            if (!QuestText.IsChinese)
                return original;
            string scope = CreatureNoticeText.Prefix + "LOC-0030" + (8 + branch).ToString("00");
            string key = branch == 3 ? "The protuberance on =objectName1= shrinks." : "Statement";
            return CharacterSheetText.Frame(scope, key, ("troll", CreatureNoticeText.ReactionName(effect.ParentObject))) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var log = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var startConcat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var stopConcat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var sites = new List<(int Index, int Branch)>();
            for (int i = 0; i < code.Count; i++)
            {
                bool start = code[i].LoadsConstant("A grotesque protuberance swells from ");
                if (!start && !code[i].LoadsConstant("The protuberance on "))
                    continue;
                int end = code.FindIndex(i + 1, op => op.Calls(log));
                if (end < 3 || !code[end - 3].Calls(start ? startConcat : stopConcat))
                    continue;
                bool back = code.Skip(i + 1).Take(end - i - 1).Any(op => op.LoadsConstant("back"));
                sites.Add((end - 2, (start ? 0 : 2) + (back ? 0 : 1)));
            }
            foreach (var (index, branch) in sites.AsEnumerable().Reverse())
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldc_I4, branch),
                    CodeInstruction.Call(typeof(TrollBuddingNoticePatch), nameof(Present)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(ThiefBot), nameof(ThiefBot.FireEvent), new[] { typeof(Event) })]
    internal static class ThiefBotNoticePatch
    {
        private static string Attempt(string original, ThiefBot thief, bool phased)
            => !QuestText.IsChinese ? original : CharacterSheetText.Frame(CreatureNoticeText.Prefix + (phased ? "LOC-003005" : "LOC-003007"),
                phased ? "Phased" : "Dodged", ("actor", CreatureNoticeText.ReactionName(thief.ParentObject))) ?? original;

        private static string Stolen(string original, ThiefBot thief, GameObject owner, GameObject item)
            => !QuestText.IsChinese ? original : CharacterSheetText.Frame(CreatureNoticeText.Prefix + "LOC-003006", "Stolen",
                ("actor", CreatureNoticeText.ReactionName(thief.ParentObject)), ("owner", CreatureNoticeText.ReactionName(owner)),
                ("object", CreatureNoticeText.VisibleName(item))) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var concatTwo = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 2).ToArray());
            var concatThree = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 3).ToArray());
            var stringify = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var locals = original.GetMethodBody().LocalVariables;
            for (int i = code.Count - 2; i >= 0; i--)
            {
                bool phased = code[i].LoadsConstant(" pincers pass through you harmlessly.") && code[i + 1].Calls(concatTwo);
                if (phased || code[i].LoadsConstant(" pincers.") && code[i + 1].Calls(concatThree))
                    code.InsertRange(i + 2, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        new CodeInstruction(phased ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                        CodeInstruction.Call(typeof(ThiefBotNoticePatch), nameof(Attempt)) });
                else if (code[i].LoadsConstant("snag") && locals.Count > 1
                    && locals[0].LocalType == typeof(GameObject) && locals[1].LocalType == typeof(GameObject))
                {
                    int finish = code.FindIndex(i + 1, op => op.Calls(stringify));
                    if (finish > 0)
                        code.InsertRange(finish + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                            new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldloc_1),
                            CodeInstruction.Call(typeof(ThiefBotNoticePatch), nameof(Stolen)) });
                }
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MedassistNoticePatch
    {
        private const string CapacityScope = "QudL10n.LOC-014676";
        private const string NothingToLoad = "You have no tonics to load.";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(CyberneticsMedassistModule), nameof(CyberneticsMedassistModule.HandleEvent), new[] { typeof(InventoryActionEvent) }),
            AccessTools.Method(typeof(CyberneticsMedassistModule), nameof(CyberneticsMedassistModule.AttemptMedicalAssistance)),
        };

        private static string Present(string original, CyberneticsMedassistModule module, GameObject injector, string scope, string key)
        {
            if (!QuestText.IsChinese)
                return original;
            string tonic = injector == null ? "" : GeneratedBlueprintText.Name(injector.Blueprint,
                injector.GetDisplayName(WithoutTitles: true, Short: true, Reference: true, Single: true));
            return CharacterSheetText.Frame(CreatureNoticeText.Prefix + scope, key,
                ("module", CreatureNoticeText.ReactionName(module.ParentObject)), ("injector", tonic)) ?? original;
        }

        private static string Load(string original, CyberneticsMedassistModule module, GameObject item)
            => Present(original, module, item, "MedassistLoad", "Statement");
        private static string Eject(string original, CyberneticsMedassistModule module, GameObject item, int count)
            => Present(original, module, count == 1 ? item : null, "LOC-003292", count == 1 ? "One" : "Multiple");
        private static string Inject(string original, CyberneticsMedassistModule module, GameObject item)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(CreatureNoticeText.Prefix + "LOC-003293", "Statement",
                ("module", CreatureNoticeText.VisibleName(module.ParentObject)), ("injector", item.DisplayNameSingle)) : null)
                ?? original;

        private static string Capacity(string possessor, string verb, string suffix, CyberneticsMedassistModule module)
            => QuestText.IsChinese && Strings.TryGetString(CapacityScope, "=moduleName==moduleIs=" + suffix, out string frame)
                && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("module", module.ParentObject, Silent: true).ToString()
                : string.Concat(possessor, verb, suffix);

        private static string NoTonics(string source) => ClassicInterfaceText.Find(CapacityScope, source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody().LocalVariables;
            bool action = original.Name == nameof(CyberneticsMedassistModule.HandleEvent);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), action ? new[] { typeof(string[]) }
                : new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var sites = new List<(int Index, int Item, string Method)>();
            var edits = new List<(int Index, CodeInstruction[] Instructions)>();
            if (action)
            {
                var triple = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
                var fail = AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
                int[] bounds = Enumerable.Range(0, code.Count - 2).Where(i => (code[i].LoadsConstant(" full.") || code[i].LoadsConstant(" empty."))
                    && code[i + 1].Calls(triple) && code[i + 2].Calls(fail)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
                if (bounds.Length == 3 && bounds.Count(i => code[i].LoadsConstant(" full.")) == 2)
                {
                    foreach (int index in bounds)
                    {
                        code[index + 1].operand = AccessTools.DeclaredMethod(typeof(MedassistNoticePatch), nameof(Capacity));
                        edits.Add((index + 1, new[] { CodeInstruction.LoadArgument(0) }));
                    }
                }
                int noTonics = code.FindIndex(op => op.LoadsConstant(NothingToLoad));
                if (noTonics >= 0 && noTonics + 1 < code.Count && code[noTonics + 1].Calls(fail)
                    && PlaceNameGenerationPatch.Unlabelled(code[noTonics + 1]))
                    edits.Add((noTonics + 1, new[] { CodeInstruction.Call(typeof(MedassistNoticePatch), nameof(NoTonics)) }));
            }
            int firstLoad = -1;
            for (int i = 0; i < code.Count; i++)
            {
                int item;
                string render;
                if (action && code[i].LoadsConstant("You slot "))
                {
                    item = firstLoad < 0 ? 2 : 12;
                    firstLoad = i;
                    render = nameof(Load);
                }
                else if (action && code[i].LoadsConstant("You eject ") && locals.Count > 14 && locals[14].LocalType == typeof(int))
                {
                    item = 18;
                    render = nameof(Eject);
                }
                else if (!action && code[i].LoadsConstant(" you with "))
                {
                    item = 3;
                    render = nameof(Inject);
                }
                else
                    continue;
                int join = code.FindIndex(i + 1, op => op.Calls(concat));
                if (join > 0 && join - i < 60 && item < locals.Count && locals[item].LocalType == typeof(GameObject))
                    sites.Add((join + 1, item, render));
            }
            foreach (var (index, item, render) in sites)
            {
                var insert = new List<CodeInstruction> { new(OpCodes.Ldarg_0), new(OpCodes.Ldloc_S, (byte)item) };
                if (render == nameof(Eject))
                    insert.Add(new CodeInstruction(OpCodes.Ldloc_S, (byte)14));
                insert.Add(CodeInstruction.Call(typeof(MedassistNoticePatch), render));
                edits.Add((index, insert.ToArray()));
            }
            foreach (var (index, added) in edits.OrderByDescending(edit => edit.Index))
                code.InsertRange(index, added);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class CreatureNoticeFieldPatch
    {
        private const string Panel = CreatureNoticeText.Prefix;
        private static readonly (MethodInfo Method, (string Field, string Scope, int Reads)[] Fields)[] Targets = {
            (AccessTools.Method(typeof(Consumer), nameof(Consumer.Consume)), new[] { ("Message", Panel + "Consumer", 1) }),
            (AccessTools.Method(typeof(LootOnStep), nameof(LootOnStep.HandleEvent), new[] { typeof(ObjectEnteredCellEvent) }),
                new[] { ("SuccessMessage", Panel + "LootOnStep", 1), ("FailMessage", Panel + "LootOnStep", 1) }),
            (AccessTools.Method(typeof(MessageWhenFirstSeen), nameof(MessageWhenFirstSeen.Render)),
                new[] { ("Message", Panel + "Scene.FirstSeen", 1) }),
            (AccessTools.Method(typeof(Nest), nameof(Nest.TurnTick)),
                new[] { ("SpawnMessage", Panel + "Nest.SpawnMessage", 1), ("CollapseMessage", Panel + "Nest.CollapseMessage", 1) }),
            (AccessTools.Method(typeof(SpawnVessel), nameof(SpawnVessel.Spawn)), new[] { ("SpawnMessage", Panel + "Scene.SpawnVessel", 2) }),
            (AccessTools.Method(typeof(Explores), nameof(Explores.Explore)), new[] { ("ExploreMessage", Panel + "Explores", 1) }),
            (AccessTools.Method(typeof(Fetches), nameof(Fetches.HandleEvent), new[] { typeof(AIBoredEvent) }), new[] { ("SniffMessage", Panel + "Fetches", 1) }),
            (AccessTools.DeclaredMethod(typeof(ForceProjector), "AccessCheck"),
                new[] { ("PsychometryAccessMessage", Panel + "LOC-003450", 2), ("AccessFailureMessage", Panel + "LOC-003451", 2) }),
            (AccessTools.DeclaredMethod(typeof(Interactable), "DoInteract"), new[] { ("Message", Panel + "Scene.Interactable", 2) }),
            (Medication(typeof(HealMedication)), new[] { ("Message", "HealMedication Default Message", 1) }),
            (Medication(typeof(RegenMedication)), new[] { ("Message", "RegenMedication Default Message", 1) }),
            (Medication(typeof(StatBoostMedication)), new[] { ("Message", "StatBoostMedication Default Message", 1) }),
        };

        private static MethodInfo Medication(Type type)
            => AccessTools.DeclaredMethod(type, nameof(IPart.HandleEvent), new[] { typeof(InventoryActionEvent) });

        private static IEnumerable<MethodBase> TargetMethods() => Targets.Select(item => item.Method);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var target = Targets.Single(row => row.Method == original);
            var sites = new List<(int Index, string Scope)>();
            foreach (var (name, scope, expected) in target.Fields)
            {
                var field = AccessTools.Field(original.DeclaringType, name);
                int[] reads = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(field)).ToArray();
                if (reads.Length != expected || !PlaceNameGenerationPatch.Unlabelled(code[reads[^1] + 1]))
                    return code;
                sites.Add((reads[^1] + 1, scope));
            }
            foreach (var (index, scope) in sites.OrderByDescending(row => row.Index))
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldstr, scope),
                    CodeInstruction.Call(typeof(LiquidNoticeText), nameof(LiquidNoticeText.Lookup)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(ExtradimensionalLoot), nameof(ExtradimensionalLoot.FireEvent), new[] { typeof(Event) })]
    internal static class ExtradimensionalLootDisplayPatch
    {
        private static string Display(string original, ExtradimensionalLoot part, GameObject item)
        {
            if (!CreatureNoticeText.TryText("Materialized", "LOC-004604", out string frame))
                return original;
            return frame.StartReplace().SetArgument("actor", CreatureNoticeText.VisibleActor(part.ParentObject))
                .SetArgument("item", CreatureNoticeText.VisibleName(item)).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var add = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int[] sites = Enumerable.Range(5, code.Count - 5).Where(i => code[i].Calls(add)
                && code[i - 5].LoadsConstant(" in this dimension.") && code[i - 4].opcode == OpCodes.Stelem_Ref
                && code[i - 3].Calls(concat) && code[i - 2].opcode == OpCodes.Ldnull && code[i - 1].LoadsConstant(1)).ToArray();
            var locals = original.GetMethodBody().LocalVariables;
            if (sites.Length == 1 && locals.Count > 1 && locals[1].LocalType == typeof(GameObject)
                && PlaceNameGenerationPatch.Unlabelled(code[sites[0] - 2]))
                code.InsertRange(sites[0] - 2, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc_1),
                    CodeInstruction.Call(typeof(ExtradimensionalLootDisplayPatch), nameof(Display)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class EitherOrPetNoticePatch
    {
        private static readonly int[] ExplodeOffsets =
            { 0x77, 0xDB, 0x188, 0x23B, 0x36C, 0x45B, 0x48B, 0x5B8, 0x647, 0x67E, 0x6B5, 0x714 };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.trigger));
            yield return AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.explode));
        }

        internal static string Render(string original, PetEitherOr part, string site, object detail)
        {
            if (!CreatureNoticeText.TryText("Statement", site, out string template))
                return original;
            var message = template.StartReplace()
                .SetArgument("pet", NativeParameterReplacers.StripRoundMarks(part.ParentObject.DisplayNameOnly));
            switch (site)
            {
                case "LOC-004498" when detail is GameObject creature:
                    message.SetArgument("creature", CreatureNoticeText.VisibleName(creature));
                    break;
                case "LOC-004500" when detail is List<string> objects:
                    message.SetArgument("objects", NativeParameterReplacers.List(null,
                        objects.Select(NativeParameterReplacers.StripRoundMarks).ToArray()));
                    break;
                case "LOC-004501" when detail is GameObject puddle && puddle.LiquidVolume != null:
#pragma warning disable CS0618 // The archive uses the mixture name without its container or amount.
                    message.SetArgument("liquid", NativeParameterReplacers.StripRoundMarks(puddle.LiquidVolume.GetLiquidName()));
#pragma warning restore CS0618
                    break;
                case "LOC-004498":
                case "LOC-004500":
                case "LOC-004501":
                    return original;
            }
            return message.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            bool trigger = original.Name == nameof(PetEitherOr.trigger);
            int[] expected = trigger ? new[] { 0x17 } : ExplodeOffsets;
            var add = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var sites = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(add)).ToArray();
            if (!sites.Select(i => offsets[i]).SequenceEqual(expected)
                || sites.Any(i => code[i - 2].opcode != OpCodes.Ldnull || code[i - 1].opcode != OpCodes.Ldc_I4_1
                    || !PlaceNameGenerationPatch.Unlabelled(code[i - 2])))
                return code;
            for (int index = sites.Length - 1; index >= 0; index--)
            {
                int loc = trigger ? 4493 : 4494 + index;
                var detail = loc switch
                {
                    4498 => new CodeInstruction(OpCodes.Ldloc_S, (byte)7),
                    4500 => new CodeInstruction(OpCodes.Ldloc_S, (byte)8),
                    4501 => new CodeInstruction(OpCodes.Ldloc_S, (byte)12),
                    _ => new CodeInstruction(OpCodes.Ldnull),
                };
                code.InsertRange(sites[index] - 2, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldstr, $"LOC-{loc:000000}"),
                    detail, CodeInstruction.Call(typeof(EitherOrPetNoticePatch), nameof(Render))
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Preacher), nameof(Preacher.PreacherHomily), new[] { typeof(GameObject), typeof(bool) })]
    internal static class PreacherNoticePatch
    {
        private static string Frozen(string original) => CreatureNoticeText.Lookup(original, "Sermon");

        private static string Sermon(string prefix, string line, string postfix, Preacher preacher)
        {
            if (QuestText.IsChinese && preacher.Postfix is "'}}" or "”}}")
            {
                string key = preacher.Prefix switch
                {
                    "The preacher says, {{W|'" or "布道者说：{{W|“" => "Sermon",
                    "=subject.T= =verb:yell= {{W|'" => "Yell",
                    "=subject.T= =verb:say= {{W|'" => "Say",
                    _ => null,
                };
                if (key != null && CreatureNoticeText.TryText(key, "Sermon", out string frame))
                    return frame.StartReplace().SetArgument("speaker", preacher.ParentObject)
                        .SetArgument("line", NativeParameterReplacers.StripRoundMarks(line)).ToString();
            }
            return string.Concat(prefix, line, postfix);
        }

        private static string Particle(string prefix, string line, string postfix) =>
            CreatureNoticeText.TryText("Particle", "Sermon", out string frame)
                ? frame.StartReplace().SetArgument("line", NativeParameterReplacers.StripRoundMarks(line)).ToString()
                : string.Concat(prefix, line, postfix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            int frozen = Array.IndexOf(offsets, 0x43);
            int sermon = Array.IndexOf(offsets, 0x106);
            int particle = Array.IndexOf(offsets, 0x156);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            if (frozen < 1 || sermon < 0 || particle < 0
                || !code[frozen - 1].LoadsField(AccessTools.Field(typeof(Preacher), nameof(Preacher.Frozen)))
                || !code[sermon].Calls(concat) || !code[particle].Calls(concat)
                || !PlaceNameGenerationPatch.Unlabelled(code[frozen]) || !PlaceNameGenerationPatch.Unlabelled(code[sermon]))
                return code;
            code[particle].operand = AccessTools.Method(typeof(PreacherNoticePatch), nameof(Particle));
            code[sermon].operand = AccessTools.Method(typeof(PreacherNoticePatch), nameof(Sermon));
            code.Insert(sermon, new CodeInstruction(OpCodes.Ldarg_0));
            code.Insert(frozen, CodeInstruction.Call(typeof(PreacherNoticePatch), nameof(Frozen)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Garbage), nameof(Garbage.AttemptRifle))]
    internal static class ScavengingNoticePatch
    {
        private static readonly (int Insert, int Output, string Key, int FoundLocal)[] Sites =
        {
            (0x37B, 0x387, "Note", -1),
            (0x4C8, 0x4DA, "Found", 16),
            (0x5C2, 0x5D4, "Found", 17),
            (0x643, 0x64E, "Empty", -1),
            (0x6F2, 0x6F4, "Seen", -1),
            (0x751, 0x753, "Unseen", -1),
        };

        internal static string Render(string raw, GameObject actor, GameObject pile, Cell location, Cell from,
            GameObject found, IBaseJournalEntry note, string key)
        {
            if (key == "Note")
                key = note is JournalMapNote ? "LocationNote" : "OtherNote";
            if (!CreatureNoticeText.TryText(key, "Scavenging", out string template))
                return raw;
            string where = "";
            if (location != null && from != null && location != from)
            {
                string direction = from.GetDirectionFromCell(location);
                if (direction == "?")
                    where = "某处的";
                else if (ThreatNoticeText.Place(direction) is string place)
                    where = (actor.IsPlayer() ? "" : "自己") + place + "的";
            }
            var builder = template.StartReplace()
                .SetArgument("pile", CreatureNoticeText.VisibleName(pile, shortName: true))
                .SetArgument("where", where, Silent: true);
            if (key != "Unseen")
                builder.SetArgument("actor", CreatureNoticeText.VisibleActor(actor), Silent: true);
            if (found != null)
                builder.SetArgument("item", CreatureNoticeText.VisibleName(found, shortName: true));
            if (note != null)
                builder.SetArgument("note", NativeParameterReplacers.StripRoundMarks(JournalRecordText.Present(note)));
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            foreach (var (insert, output, key, _) in Sites)
            {
                int at = Array.IndexOf(offsets, insert);
                int sink = Array.IndexOf(offsets, output);
                if (at < 1 || sink <= at || !PlaceNameGenerationPatch.Unlabelled(code[at])
                    || code[sink].operand is not MethodInfo method || method.DeclaringType != typeof(IComponent<GameObject>)
                    || method.Name != (key is "Seen" or "Unseen" ? "AddPlayerMessage" : "EmitMessage"))
                    return code;
            }
            foreach (var (insert, _, key, foundLocal) in Sites.Reverse())
                code.InsertRange(Array.IndexOf(offsets, insert), new[] {
                    new CodeInstruction(OpCodes.Ldarg_1), CodeInstruction.LoadLocal(4), CodeInstruction.LoadLocal(3),
                    CodeInstruction.LoadLocal(5), foundLocal < 0 ? new CodeInstruction(OpCodes.Ldnull) : CodeInstruction.LoadLocal(foundLocal),
                    key == "Note" ? CodeInstruction.LoadLocal(12) : new CodeInstruction(OpCodes.Ldnull),
                    new CodeInstruction(OpCodes.Ldstr, key), CodeInstruction.Call(typeof(ScavengingNoticePatch), nameof(Render)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(SoupSludge), nameof(SoupSludge.CatalyzeMessage))]
    internal static class SludgeCatalyzeNoticePatch
    {
        private const string Ordinary = "The =liquidName= catalyzes =oldName= into =newReference=.";
        private const string Chronicle = "QudL10n.LOC-002985";

        private static bool TryChronicle(string key, out string frame)
        {
            frame = null;
            return QuestText.IsChinese && Strings.TryGetString(Chronicle, key, out frame) && !string.IsNullOrEmpty(frame);
        }

        private static string Witnessed(string prefix, string reference, string end, SoupSludge sludge)
        {
            string key = prefix.StartsWith("You ", StringComparison.Ordinal) ? "Text" : "Mural";
            return TryChronicle(key, out string frame)
                ? frame.StartReplace().Explicit().Cull(false).SetArgument("historyName", "=player.name:stripped=", Silent: true)
                    .SetArgument("components", sludge.ComponentLiquids.Count).ToString()
                : string.Concat(prefix, reference, end);
        }

        private static string Gospel(string[] parts, SoupSludge sludge, JournalMapNote landmark)
            => parts.Length == 11 && TryChronicle("Gospel", out string frame)
                ? frame.StartReplace().Explicit().Cull(false)
                    .SetArgument("historyName", "=player.name:stripped=")
                    .SetArgument("landmark", NativeParameterReplacers.StripRoundMarks(PlaceText.MapName(landmark)))
                    .SetArgument("quality", "<spice.elements." + parts[5] + ".quality.!random>")
                    .SetArgument("player", parts[7])
                    .SetArgument("components", sludge.ComponentLiquids.Count).ToString()
                : string.Concat(parts);

        private static string Catalyzed(string[] parts, SoupSludge sludge)
        {
            if (!QuestText.IsChinese || parts.Length != 7 || parts[2] != " catalyzes " || parts[4] != " into ")
                return string.Concat(parts);
            bool named = sludge.ParentObject.HasProperName;
            if (!Strings.TryGetString(named ? "QudL10n.RightPanelLog.LOC-002991" : "QudL10n.LOC-002985.ordinary",
                named ? "Catalyzed" : Ordinary, out string frame) || string.IsNullOrEmpty(frame))
                return string.Concat(parts);
            var message = frame.StartReplace();
            string liquid = CombatNoticeText.Reference(parts[1]);
            string previous = CombatNoticeText.Reference(parts[3]);
            if (named)
                return message.SetArgument("liquid", liquid, Silent: true).SetArgument("before", previous, Silent: true)
                    .SetArgument("components", sludge.ComponentLiquids.Count, Silent: true).ToString();
            return message.SetArgument("liquidName", liquid, Silent: true).SetArgument("oldName", previous, Silent: true)
                .SetArgument("newReference", CombatNoticeText.Reference(parts[5]), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int[] sites = { Array.IndexOf(offsets, 0x0181), Array.IndexOf(offsets, 0x01FE) };
            if (sites.Any(i => i < 0 || !code[i].Calls(concat) || !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            var display = AccessTools.Method(typeof(SludgeCatalyzeNoticePatch), nameof(Catalyzed));
            foreach (int i in sites.Reverse())
            {
                code[i].operand = display;
                code.Insert(i, new CodeInstruction(OpCodes.Ldarg_0));
            }
            // Capture the already evaluated stock arguments without drawing a second landmark or domain.
            int[] chronicle = { Array.IndexOf(offsets, 0x003B), Array.IndexOf(offsets, 0x006A), Array.IndexOf(offsets, 0x00FC) };
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int landmark = Array.IndexOf(offsets, 0x0085);
            if (landmark < 1 || !code[landmark - 1].Calls(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearestPlayer)))
                || !code[landmark].LoadsField(AccessTools.Field(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text)))
                || !PlaceNameGenerationPatch.Unlabelled(code[landmark])
                || chronicle.Any(i => i < 0 || !PlaceNameGenerationPatch.Unlabelled(code[i]))
                || !chronicle.Take(2).All(i => code[i].Calls(triple)) || !code[chronicle[2]].Calls(concat))
                return code;
            var note = generator.DeclareLocal(typeof(JournalMapNote));
            foreach (int i in chronicle.Reverse())
            {
                bool gospel = i == chronicle[2];
                code[i].operand = AccessTools.Method(typeof(SludgeCatalyzeNoticePatch), gospel ? nameof(Gospel) : nameof(Witnessed));
                if (gospel)
                    code.Insert(i, new CodeInstruction(OpCodes.Ldloc, note));
                code.Insert(i, new CodeInstruction(OpCodes.Ldarg_0));
                if (gospel)
                    code.InsertRange(landmark, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, note) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Fetches), nameof(Fetches.HandleEvent), new[] { typeof(AIBoredEvent) })]
    internal static class FetchItemNoticePatch
    {
        private static string Render(Fetches part, GameObject item)
        {
            if (CreatureNoticeText.TryText(part.FetchMessage, "Fetches", out string frame))
                return frame.StartReplace().SetSubject(part.ParentObject).SetObject(item).ToString();
            return GameText.VariableReplace(part.FetchMessage, part.ParentObject)
                + item.GetDisplayName(Short: true, WithIndefiniteArticle: true, SecondPerson: true) + "!";
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = AccessTools.Field(typeof(Fetches), nameof(Fetches.FetchMessage));
            var replace = AccessTools.Method(typeof(GameText), nameof(GameText.VariableReplace),
                new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
            var article = AccessTools.Method(typeof(GameObject), nameof(GameObject.an));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 29)
                .Where(i => code[i].LoadsField(field) && code[i + 5].Calls(replace) && code[i + 6].opcode == OpCodes.Ldloc_0
                    && code[i + 27].Calls(article) && code[i + 28].LoadsConstant("!") && code[i + 29].Calls(concat)
                    && code.Skip(i).Take(30).All(PlaceNameGenerationPatch.Unlabelled)).ToArray();
            if (sites.Length == 1)
            {
                int start = sites[0];
                code.RemoveRange(start, 30);
                code.InsertRange(start, new[] { new CodeInstruction(OpCodes.Ldloc_0),
                    CodeInstruction.Call(typeof(FetchItemNoticePatch), nameof(Render)) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Pettable), nameof(Pettable.Pet))]
    internal static class PetFailureNoticePatch
    {
        private static string Failure(string original) => CreatureNoticeText.Lookup(original, "PetFailure");

        private static string Shy(string subject, string tail, Pettable pet, GameObject actor)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(CreatureNoticeText.Prefix + "PetFailure", "Shy",
                ("pet", CombatNoticeText.Actor(pet.ParentObject)), ("actor", CombatNoticeText.Actor(actor))) : null)
                ?? string.Concat(subject, tail);

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var host = typeof(PetFailureNoticePatch);
            int shy = Array.IndexOf(offsets, 0x8d);
            int limb = Array.IndexOf(offsets, 0x41);
            int blocked = Array.IndexOf(offsets, 0x26);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            if (shy >= 0 && code[shy].Calls(concat) && PlaceNameGenerationPatch.Unlabelled(code[shy]))
            {
                code[shy] = CodeInstruction.Call(host, nameof(Shy));
                code.InsertRange(shy, new[] { CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1) });
            }
            if (limb >= 0 && code[limb].LoadsConstant("You lack the means to do that."))
                code.Insert(limb + 1, CodeInstruction.Call(host, nameof(Failure)));
            if (blocked > 0 && code[blocked].Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail)))
                && PlaceNameGenerationPatch.Unlabelled(code[blocked]))
                code.Insert(blocked, CodeInstruction.Call(host, nameof(Failure)));
            return code;
        }
    }

    [HarmonyPatch(typeof(PetGloaming), nameof(PetGloaming.FireEvent))]
    internal static class GloamingNoticePatch
    {
        private static string Frame(PetGloaming part, string loc, string key, params (string Name, string Value)[] arguments)
            => CharacterSheetText.Frame(CreatureNoticeText.Prefix + "LOC-" + loc, key,
                arguments.Append(("pet", CreatureNoticeText.VisibleActor(part.ParentObject))).ToArray());

        private static string Embodied(string[] parts, PetGloaming pet, GameObject embodied)
            => (QuestText.IsChinese ? Frame(pet, "004487", "Statement", ("embodied", CreatureNoticeText.VisibleName(embodied))) : null)
                ?? string.Concat(parts);

        private static string Secret(string[] parts, PetGloaming pet, IBaseJournalEntry note)
        {
            if (QuestText.IsChinese && note != null)
            {
                string text = note is JournalMapNote map ? PlaceText.MapName(map) : JournalRecordText.Present(note);
                if (Frame(pet, "004488", note is JournalMapNote ? "MapNote" : "OtherNote",
                    ("note", NativeParameterReplacers.StripRoundMarks(text))) is string translated)
                    return translated;
            }
            return string.Concat(parts);
        }

        private static string Gleam(string subject, string tail, PetGloaming pet)
            => (QuestText.IsChinese ? Frame(pet, tail == " gleaming." ? "004489" : "004490", "Statement") : null)
                ?? string.Concat(subject, tail);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var host = typeof(GloamingNoticePatch);
            var two = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var array = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            foreach (var (offset, original, adapter, local) in new[] {
                (0x32e, two, nameof(Gleam), -1), (0x294, two, nameof(Gleam), -1),
                (0x20e, array, nameof(Secret), 2), (0xe6, array, nameof(Embodied), 0),
            })
            {
                int index = Array.IndexOf(offsets, offset);
                if (index < 0 || !code[index].Calls(original) || !PlaceNameGenerationPatch.Unlabelled(code[index]))
                    continue;
                code[index] = CodeInstruction.Call(host, adapter);
                if (local >= 0)
                    code.Insert(index, CodeInstruction.LoadLocal(local));
                code.Insert(index, CodeInstruction.LoadArgument(0));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Brain), nameof(Brain.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class DemeanorDescriptionPatch
    {
        private const string Scope = "QudL10n.Character.Demeanor";
        private const string FightingPrefix = "\nFighting {{r|";

        private static string Label(string original) => ClassicInterfaceText.Find(Scope, original) ?? original;

        private static string Fighting(string prefix, string target, string tail)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "Fighting", ("target", CombatNoticeText.Reference(target))) : null)
                ?? string.Concat(prefix, target, tail);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var host = typeof(DemeanorDescriptionPatch);
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int target = code.FindIndex(op => op.LoadsConstant(FightingPrefix));
            int join = target < 0 ? -1 : code.FindIndex(target + 1, op => op.Calls(triple));
            if (join >= 0)
                code[join].operand = AccessTools.Method(host, nameof(Fighting));
            for (int i = code.Count - 1; i >= 0; i--)
            {
                if (code[i].operand is string label && code[i].opcode == OpCodes.Ldstr
                    && (label.StartsWith("\nBase demeanor: ", StringComparison.Ordinal)
                        || label.StartsWith("\nEngagement style: ", StringComparison.Ordinal)))
                    code.Insert(i + 1, CodeInstruction.Call(host, nameof(Label)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Pettable), nameof(Pettable.Pet))]
    internal static class PetResponseNoticePatch
    {
        private static string Response(string source) => CreatureNoticeText.Lookup(source, "Pet");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int response = code.FindIndex(op => op.LoadsConstant("PetResponse"));
            var contains = AccessTools.Method(typeof(string), nameof(string.Contains), new[] { typeof(string) });
            if (response < 0)
                return code;
            int[] sites = Enumerable.Range(response + 1, code.Count - response - 3)
                .Where(i => code[i].opcode == OpCodes.Ldloc_S && code[i - 1].opcode == OpCodes.Stloc_S
                    && code[i + 1].LoadsConstant("=") && code[i + 2].Calls(contains) && code[i].blocks.Count == 0).ToArray();
            if (sites.Length != 1)
                return code;
            int at = sites[0];
            var load = new CodeInstruction(code[at].opcode, code[at].operand).MoveLabelsFrom(code[at]);
            code.InsertRange(at, new[] { load, CodeInstruction.Call(typeof(PetResponseNoticePatch), nameof(Response)),
                new CodeInstruction(code[at - 1].opcode, code[at - 1].operand) });
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class PetResponseReplacers
    {
        [VariablePostProcessor(new[] { "reviewZhPetTarget" })]
        public static string Target(VariableContext context)
        {
            var invocation = context.Invocation;
            if (invocation.Subject is GameObject subject && ReferenceEquals(subject, invocation.Object))
                return "自己";
            return NativeParameterReplacers.StripRoundMarks(context.Value.ToString());
        }
    }

    [HarmonyPatch(typeof(Chat), nameof(Chat.PerformChat), new[] { typeof(GameObject), typeof(bool) })]
    internal static class ChatSpeechNoticePatch
    {
        internal static string Source(string text) => CreatureNoticeText.Lookup(text, "ChatSource");

        internal static string Line(Chat chat, string line, string frame)
        {
            if (!CreatureNoticeText.TryText(frame, "ChatLine", out string text))
                return null;
            return text.StartReplace().SetSubject(chat.ParentObject)
                .SetArgument("line", NativeParameterReplacers.StripRoundMarks(line), Silent: true).ToString();
        }

        private static string Speech(string subject, string prefix, string line, string suffix, Chat chat, bool singleLine)
            => Line(chat, line, singleLine && chat.ShowInShortDescription && chat.ParentObject.Brain == null ? "Inscription" : "Speech")
                ?? string.Concat(subject, prefix, line, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = AccessTools.Field(typeof(Chat), nameof(Chat.Says));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            int read = code.FindIndex(op => op.LoadsField(field));
            int[] lines = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(concat)
                && code[i - 3].LoadsConstant(", '{{|") && code[i - 1].LoadsConstant("}}'.")
                && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (read < 0 || !PlaceNameGenerationPatch.Unlabelled(code[read + 1]) || lines.Length != 2)
                return code;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                int index = lines[i];
                code[index].operand = AccessTools.Method(typeof(ChatSpeechNoticePatch), nameof(Speech));
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(i == 1 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0) });
            }
            code.Insert(read + 1, CodeInstruction.Call(typeof(ChatSpeechNoticePatch), nameof(Source)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Chat), nameof(Chat.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class ChatDescriptionNoticePatch
    {
        private static bool Describe(Chat chat, GetShortDescriptionEvent description)
        {
            if (!CreatureNoticeText.TryText("DetailInscription", "ChatLine", out _)
                || !CreatureNoticeText.TryText("DetailSpeech", "ChatLine", out _))
                return false;
            string text = GameText.VariableReplace(ChatSpeechNoticePatch.Source(chat.Says), chat.ParentObject);
            if (string.IsNullOrEmpty(text))
                return true;
            if (text[0] == '*')
            {
                description.Infix.Append('\n').Append(text.Substring(1));
                return true;
            }
            bool sequence = text[0] == '@';
            string[] lines = sequence ? text.Substring(1).Split('~')
                : new[] { text.Contains("~") ? text.Split('~').GetRandomElement() : text };
            foreach (string line in lines.Where(value => !string.IsNullOrEmpty(value)))
            {
                string display = line[0] == '[' ? line.Replace("[", "").Replace("]", "")
                    : line[0] == '［' && line[^1] == '］' ? line[1..^1]
                    : ChatSpeechNoticePatch.Line(chat, line, sequence ? "DetailSpeech" : "DetailInscription");
                description.Infix.Append('\n').Append(display);
                if (!sequence)
                    description.Infix.Append('\n');
            }
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var enabled = AccessTools.Field(typeof(Chat), nameof(Chat.ShowInShortDescription));
            if (code.Count > 4 && code[1].LoadsField(enabled) && code[2].opcode == OpCodes.Brfalse
                && PlaceNameGenerationPatch.Unlabelled(code[3]))
                code.InsertRange(3, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                    CodeInstruction.Call(typeof(ChatDescriptionNoticePatch), nameof(Describe)),
                    new CodeInstruction(OpCodes.Brtrue, code[2].operand) });
            return code;
        }
    }
}
