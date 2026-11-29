"""Replay the archived examples for the native parameter strings in the staged mod."""
import argparse
import csv
import ctypes
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
from tempfile import TemporaryDirectory
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
from catalogs.native_template_catalog import (COLLISION_NOTICES, REALITY_FAILURE, SHORT_CIRCUIT, STATIC_SUPPORT_CONTEXTS, THORN_NOTICES,
                                     SAVE_DEBUG_CONTEXTS, ZONE_ENTRY_NOTES, ZONE_ENTRY_TITLES, ZONE_NAME_CONTEXTS, source_index)
from catalogs.upstream_lookup_catalog import TEMPERATURE_REACHED
from catalogs.ability_status_catalog import SCOPE as STATUS_SCOPE
from catalogs.ability_lifecycle_catalog import SCOPE as ABILITY_SCOPE, TUTORIAL_APPENDIX
from catalogs.classic_interface_catalog import LOOK_PREFIX, OPTION_VALUE_PREFIX, POPUP_CONTROLS, TUTORIAL, SCOPES as CLASSIC_INTERFACE_SCOPES
from catalogs.remaining_notice_catalog import (ASTERISK_NAME, BERATE, CRYPT_WALL, CULT_ROLES, DANCE_CONVERSATION, DIALOGUE_TITLES, EXPLORATION_FEEDBACK,
                                      FUNGAL_LIMB_SCOPES, GODHED_STYLES, MERCHANT_DIALOGUE, OPPORTUNE_ATTACKS, REGIONAL_CREATURE,
                                      REPUTATION_DESCRIPTION, REPUTATION_REASON_DISPLAY, RING_GATE, SHRINE_LIQUID, SHRINE_LIQUID_NEEDS,
                                      THAH_COMMENTARY, TOMB_GREETING,
                                      TOMB_PILGRIM_NAME, TRAVEL_ENCOUNTER, VILLAGE_INTRODUCTIONS)
from catalogs.remaining_notice_catalog import (ASCENSION_CABLE_FAILURES, ASCENSION_PARTY, ASCENSION_STORY,
                                      CAMPFIRE_MEAL, CLONE_NAME, DISGUISE, EQUIP_DROP_ERROR, GOLEM_COMPLETION_RAW,
                                      GOLEM_DESCRIPTION, GRAFT_DETAILS, IDENTIFICATION, INVENTORY_ABILITY, MUTATION_RULE,
                                      BAETYL_OFFER, CHERUB_DESC, CHERUB_NAME, CLOCKWORK_SCOPE, CONFIGURED_COMBAT_SCOPES, DESCRIPTION_WITH_CLAUSE, DEVICE_MENU,
                                      ELECTRICAL_SUPPLY_TITLE, EXPANDED_SLOTS, INFLUENCE_FAILURE, INVALID_OBJECT, LIQUID_SURFACE,
                                      LOAD_ERROR_SUMMARY, MINE_INTERACTION, MINER_NAME, STATUE_NAME, STRIDE_EXTRUSION, WALL_SNAPSHOT,
                                      NECTAR_SCOPE, NIGHT_VISION_SCOPE, PART_INTERACTIONS, QUEST_STEP_ERROR,
                                      REACTION_SCOPES, REGENERATION, SAVE_MISSING, UBERNOSTRUM, WATER_RITUAL_CURSE,
                                      SURVIVAL_DISPLAY, TRAINING_BOOK, TRANSMUTATION_FRAMES, WISH_DIAGNOSTIC_STATEMENTS,
                                      FACTORY_STATISTIC_SCOPES, WORLD_REPORT_SCOPES, BRAIN_DIAGNOSTIC_SCOPES, WARM_EFFECT_WISH_SCOPES,
                                      FINAL_WISH_SCOPES)
from catalogs.player_turn_catalog import LITERALS as PLAYER_TURN_SCOPES, MOVEMENT as TURN_MOVEMENT, SEED as TURN_SEED
from catalogs.mutation_catalog import MUTATION_WORKFLOW_SCOPES
from catalogs.chargen_catalog import CHARACTER_SHEET_SCOPES, LEGACY_PRONOUN_SCOPES
from catalogs.chronicle_spice_catalog import SCOPE as ANNAL_SCOPE, STORY_SITES
from catalogs.journal_note_catalog import ABANDON_HOPE_ENTRY, BUDDED_CLONE_ENTRY, BUDDED_CLONE_GOSPEL
from catalogs.upstream_lookup_catalog import (
    BATTLE_ITEM_NAME, BLOODY_BATTLE_TOMB, TAVERN_ITEM_NAME, DIMENSION_IDENTITIES, DIMENSION_SCOPE, FORGE_INSCRIPTIONS, GLASS_SCOPE,
    FAKED_DEATH_ENTROPY, FAKED_DEATH_PACT, FAKED_DEATH_RETURN, FAKED_DEATH_TOMB,
    GOSSIP_FRAME, HISTORIC_EXAMPLES, HISTORY_LEAF_OUTPUTS, MARRIAGE_BLESSING,
    REGION_IDOL_SCOPE, REGION_NAME_SCOPE,
    MOVE_CONTEXTS, RECOILER_REVIEWED, RECIPE_INGREDIENT_SCOPE, RECIPE_SCOPE, TEMPLATE,
    RECIPE_FORGET, RECIPE_LESSON, RECIPE_OFFER,
    replay_expected,
)
from catalogs.map_secret_catalog import COMPOSED_IDS, EXISTING_FIXED, audited_labels
from catalogs.missile_catalog import TARGETING
from catalogs.place_catalog import (
    CYBERNETICS_SCOPE, JOPPA_LANDMARK, JOURNAL_LANDMARK_DIRECTIONS, LANDMARK, LANDMARK_DIRECTIONS, REGION_DISCOVERY,
    RELIC_DISCOVERY, RELIC_RECORDS, RELIC_RECOVERY, SIGNPOST,
    TERMINAL_POWER_SCOPES, TERMINAL_SCOPE, VISIT_SCOPE,
)
from catalogs.status_notice_catalog import (
    ACTIVE_PART_NAMES, CHARGE_DAMAGE, CHARGE_FAILURES, CIRCULATORY_DAMAGE, FORCED_PHASE_DAMAGE, JUKE_FAILURES, LIFE_DRAIN_FEEDBACK,
    CELL_SUPPLY_TITLE, CHARGE_TAG, EQUIPMENT_POWER, EXPERIENCE_MEAL, MODERN_BASE_VALUE, POWER_CELL_SLAG, POWER_TRANSMISSION,
    RAPID_ADVANCEMENT, SATELLITE, SAVED_SAP, STAT_BOOST_LABEL, TURRET_CHIRP,
    REPUTATION_CHANGE, REPUTATION_PROMOTION, REPUTATION_SHRINES,
    DAMAGE_COLD, DAMAGE_DEFAULT, DAMAGE_IMPALEMENT, DAMAGE_SHRAPNEL, FLYWHEEL_BREAKAGE, HOOKED_BREAK, IMPALER, LATCH_DETAILS, MARK as STATUS_MARK, MEAL, SPOT,
    CRACKED_NOTICE, CRIPPLE_NOTICE, EFFECT_PANEL_SCOPE, ENGULFMENT, MELEE_GUARD, MELEE_HIT, MELEE_INTERRUPT, MELEE_OUTCOME, STATUS_FEEDBACK,
    KICKBACK, REALITY_CONTEST, TRAP_CAUSE, TWO_HEADED,
    STUCK_DETAILS, STUCK_FALLBACK, STUCK_MOVE, STUCK_NAMED, STUCK_PARTICLE, STUCK_STATE,
    AUTO_EQUIP, BROKEN_EQUIP, BROKEN_PARTICLE, COMPANION, COMPANION_ABILITY, COMPANION_ABILITY_LOGS, COMPANION_DIRECTION, COMPANION_FOLLOW,
    APPLICATION_FRAMES, DEVICE_FEEDBACK, EQUIPMENT_EXAMINE, EQUIPMENT_STAT, LOADOUT_NAME, RECOILER_LOCATION,
    RENAME, RENAME_ACHIEVEMENT, RENAME_RESULT, UNEQUIP,
    CONTAINMENT_FEEDBACK, LONG_BLADES, MELEE_ABILITY, CUDGEL_FOLLOWUP, GENOME_OUTCOME, POWER_ACTION,
    STASIS_DEFLECTION, STASIS_ENTANGLER, WINDUP,
)
from catalogs.cookbook_catalog import (CLUES as TITLE_CLUES, FOCAL, INCANTATION_MODIFIER, INGREDIENT_DESCRIPTION,
                              INGREDIENT_SERVINGS, INGREDIENT_STACK, READING as MARKOV_READING, SCOPE as TITLE_SCOPE, SPEECH)
from catalogs.journal_note_catalog import (CHAVVAH, CLASSIC_DISPLAYS as CLASSIC_JOURNAL_DISPLAYS, EPITAPH_BINDINGS, EPITAPH_TEXT, PAX_LIMB_STORIES,
                                  FINALIZE_ENTRY, QUEST_NARRATIVE, SPREAD_NOTICE, SPREAD_STEPS, SPREAD_STORY,
                                  PLACE_NAME_RECORDS,
                                  REVEAL as OBSERVATION_REVEAL, SHARE as MAP_SHARE)
from catalogs.liquid_notice_catalog import (DRINK, DROP, FLUX_POUR, FLUX_TRAVEL, FLUX_WARNING, FRENZY, GLITCH, GLITCH_BODY, GLITCH_LIQUIDS,
                                   LIQUID_DAMAGE, PELLET, SLIP, SOUP, SOURCE_ALIASES, SUNSLAG, SUNSLAG_JOURNAL, TONGUE)
from catalogs.reward_and_speech_catalog import (
    CALL_TO_ARMS, CANNOT_GIVE_ITEM, CONVERSATION_FAILURE, COUNCIL, COUNCIL_MENU, DYNAMIC_QUEST,
    JOPPA_PARTICLE, JOPPA_YELL, LIBRARY, MISSING_ITEM,
    PRONOUN_EXCHANGE, PSYCHE, RECEIVE_ITEM, RESHEPH_APPOINTMENT, REWARD, TAKEN_ITEM,
    WATER_RITUAL_FAILURE, WATER_RITUAL_SCOPES, WRAPPER,
)
from catalogs.village_coda_catalog import (CODA_BOOK_SCOPES, ENDING, DISCOVERY, GENERATED_SPEECH, INSCRIPTION_SCOPES, STORY_PROMPTS,
                                  VILLAGE_BOOK_SCOPES, VILLAGE_TATTOO, VILLAGE_TRADE_SPEECH, STRUCTURES as CODA_STRUCTURES)
from catalogs.end_game_catalog import CONFIRM, CULT, LEADERBOARD, SAVE_RESULT, SAVED_RUN, SCORE_TITLE, SCOREBOARD
from catalogs.creature_notice_catalog import ARCHIVED_INTERACTIONS, BELCH, RUNTIME_FIELDS, TEMPERATURES
from catalogs.remaining_notice_catalog import (ADJUNCT, BAETYL_FRAMES, BLACK_MOTE_MESSAGES, CATEGORY_FRAME, CONK, CONSUMED, DEPLOYMENT_NAME_SCOPES, DISASSEMBLY, DISASSEMBLY_ENTRY, DISCHARGE, DISK_DISPLAY, END_LOOKUPS, FOOD_SCOPE, ITEM_NAMING, POWER_DEVICE, POWER_FAILURE, POWER_SWITCH, PROCESSING, RECHARGE, RECOVERY_BLEED_ACTIONS, RECOVERY_NARRATIVE, RECOVERY_SCOPE, RELIC_NAMES, RITUAL, THROWN_IMPACT, TONIC_TARGET, TONIC_USE,
                                      TINKERING, TRADE_CATEGORY_UI, TRADE_DROP_REFUSAL, TRADE_SETTLEMENT, VENDOR_ACTIONS, VENDOR_RECHARGE,
                                      BODY_PRESENTATION, CODA_SHRINE, DEPLOYMENT, DEPLOYMENT_LABEL, FIELD_PICKER,
                                      GENDER_PROMPT, ITEM_RULES, PRONOUN_PROMPTS,
                                      QUEST_ACTION, QUEST_ACTION_COMPLETED, QUEST_ACTION_DISPLAY, QUEST_COMPLETED_WRAPPERS,
                                      QUEST_INTERACTION, TINKER_ACTIONS, TINKER_SNAPSHOT,
                                      VENDOR_REPAIR_IDENTIFY, VENDOR_TITLE, VILLAGE_WALL)
from catalogs.movement_notice_catalog import DROP_OFF_NOTICE, FLEE_NOTICE, MOVEMENT_SCOPES
from catalogs.enclosure_catalog import ENCLOSURE_SCOPES
from catalogs.damage_death_catalog import RUNTIME as DAMAGE_DEATH
from catalogs.special_death_catalog import (ARCHIVED_DAMAGE_CAUSES, ARCHIVED_DAMAGE_VARIANTS, COLLISION, DAMAGE, DAMAGE_FRAMES,
                                  EXPLOSION_DEATH, GAS_NOUNS, QUILL_DAMAGE, QUILL_FRAGMENT_CONTEXT, REALITY_INTERDICT_KEYS,
                                  ROCKS, WAVEFORM, SCOPE as SPECIAL_DEATH)
from catalogs.native_template_catalog import (BANNER_DESCRIPTION, BASILISK_DESCRIPTION, DESCRIPTION_SCOPE, INSPECT_EFFECT, INSPECT_GENDER, INSPECT_LISTS,
                                     REGEN_STATUS, REGEN_TANK, SENTIENT_FEELING, SENTIENT_PREFERENCES,
                                     IMPLANT_DYNAMIC, IMPLANT_RULES, IMPLANT_SOCIAL, IMPLANT_SOFTWARE, ITEM_DECORATIONS)
from catalogs.liquid_notice_catalog import LIQUID_PRESENTATION, PRESERVE_ITEM, SEVERED_LIMB, CONTAINER_PROMPTS


def stock_tools(game):
    directory = game / "LocalizationResearch/LocalizationResearch/TemplateGeneration/TemplatePatch-2.0.212.32"
    sys.path.insert(0, str(directory))
    import build_patch
    from verify_runtime import native_run
    return build_patch, native_run


def probe_source(review):
    source = (review / "RenderingAuditProbe.cs").read_text(encoding="utf-8-sig")
    # Those readers call methods added by the replacement DLL. The selected native cases use the stock readers.
    for method in ("DamageDisplay", "RenderMarkovLine"):
        source = re.sub(r"(    static string " + method + r"\(.*?\))\n    \{.*?\n    \}",
                        r"\1 => throw new NotSupportedException();", source, count=1, flags=re.S)
    for first, following in (("isner-clue", "name-spice"), ("death-journal", "modifier-description")):
        first_case = '            case "' + first + '":'
        start = source.index(first_case)
        end = source.index('            case "' + following + '":', start)
        source = source[:start] + first_case + " throw new NotSupportedException();\n" + source[end:]
    start = source.index("                return new XRL.World.Effects.Stuck\n")
    end = source.index("            case JTokenType.Object", start)
    source = source[:start] + "                throw new NotSupportedException();\n" + source[end:]

    source = "using HarmonyLib;\nusing HallelujahJeff.QudZhWorkshopProbe;\n" + source
    source = source.replace("var files = new List<DataFile>();", """LanguageLoader.Initialized = true;
            var harmony = new Harmony("hallelujahjeff.qud.zh.parameter.replay");
            harmony.CreateClassProcessor(typeof(ScopedStringLoadPatch)).Patch();
            harmony.CreateClassProcessor(typeof(ScopedStringNodePatch)).Patch();
            var liquidList = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.LiquidEitherListPatch");
            if (liquidList != null)
                harmony.CreateClassProcessor(liquidList).Patch();
            ModManager.ActiveModules.AddRange(Assembly.GetExecutingAssembly().GetModules());
            var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
            mod.ID = ScopedStringLoadPatch.ModId;
            mod.Path = Path.GetDirectoryName(args[args.Length - 1]);
            mod.Files = new XRL.Collections.Rack<ModFile>();
            string spicePath = Path.Combine(mod.Path, "historyspice.qudzh.json");
            if (File.Exists(spicePath))
            {
                var file = (ModFile)FormatterServices.GetUninitializedObject(typeof(ModFile));
                file.Mod = mod;
                file.Name = Path.GetFileName(spicePath);
                file.OriginalName = spicePath;
                file.Type = ModFileType.JSON;
                mod.Files.Add(file);
                ModManager.ActiveMods.Add(mod);
            }
            var files = new List<DataFile>();""")
    source = source.replace("files.Add(new DataFile { Path = path });",
                            "files.Add(new DataFile { Path = path, Mod = i == args.Length - 1"
                            " || Path.GetFileName(args[i]).StartsWith(\"QudZhBase.\", StringComparison.Ordinal) ? mod : null });")
    source = source.replace("XRLCore.DataPath = Path.GetDirectoryName(args[constantsIndex]);",
                            "XRLCore.DataPath = Path.GetDirectoryName(args[constantsIndex]);\n"
                            "            XRLCore.LocalPath = Path.GetDirectoryName(args[0]);")
    end = source.index("    public static int Main(")
    source = source[:end] + """    static string StockTutorialKeyDisplay(JObject item, JObject input)
    {
        var oldManager = ControlManager.instance;
        var oldDevice = ControlManager._activeControllerType;
        var oldBindings = CommandBindingManager.CommandBindings;
        bool oldUi = Options.ModernUI;
        var controller = (ControlManager)FormatterServices.GetUninitializedObject(typeof(ControlManager));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(controller, new IntPtr(1));
        var keys = ControlManager.keyboardCommandInputsWithoutGlyphs;
        var warned = (HashSet<string>)AccessTools.Field(typeof(Strings), "AlreadyWarned").GetValue(null);
        const string missing = "Missing or empty result for commandKey CmdAbilities.";
        bool addedWarning = warned.Add(missing);
        try
        {
            ControlManager.instance = controller;
            ControlManager._activeControllerType = ControlManager.InputDeviceType.Keyboard;
            CommandBindingManager.CommandBindings = null;
            Options.ModernUI = false;
            keys.Clear();
            foreach (var binding in ((JObject)input["keys"]).Properties())
                keys.Add(binding.Name, (string)binding.Value);
            var builder = Strings._T((string)item["context"], (string)item["id"]);
            var adapterType = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.AbilityGainedPatch");
            var append = adapterType == null ? null : AccessTools.Method(adapterType, "AppendTutorial");
            if (append == null)
                return builder.ToString();
            using var text = XRL.World.Text.TextBuilder.Get();
            append.Invoke(null, new object[] { builder, text, "\\n" });
            return text.ToString();
        }
        finally
        {
            keys.Clear();
            ControlManager.instance = oldManager;
            ControlManager._activeControllerType = oldDevice;
            CommandBindingManager.CommandBindings = oldBindings;
            Options.ModernUI = oldUi;
            if (addedWarning)
                warned.Remove(missing);
        }
    }

""" + source[end:]
    return source.replace('            case "seeded-text":', '''            case "stock-lookup-text":
                return Strings._S((string)item["context"], (string)item["id"]);
            case "stock-tutorial-key":
                return StockTutorialKeyDisplay(item, input);
            case "stock-string-frame":
                var stockFrame = Strings._T((string)item["context"], (string)item["id"]);
                foreach (var part in input.Properties())
                    if (part.Value.Type == JTokenType.Integer)
                        stockFrame.SetArgument(part.Name, (int)part.Value);
                    else if (part.Value.Type == JTokenType.Boolean)
                        stockFrame.SetArgument(part.Name, (bool)part.Value);
                    else
                        stockFrame.SetArgument(part.Name, (string)part.Value);
                return stockFrame.ToString();
            case "seeded-text":''')


def run_child(game, exe, cases, statistics, catalog):
    build, native_run = stock_tools(game)
    base = game / "CoQ_Data/StreamingAssets/Base"
    bundled = catalog.with_name("QudZhBase.Strings.zh.xml")
    workshop = game.parents[1] / "workshop/content/333640/3826962344"
    string_tables = [bundled] if bundled.is_file() else sorted(workshop.glob("Strings*.xml"))
    pointer = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)
    marker = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint16, ctypes.c_uint32)
    offset = ctypes.CFUNCTYPE(ctypes.c_int32)
    return native_run(exe, [cases, "--preview", base / "TextConstants.xml", base, statistics,
                            *string_tables, catalog],
                      stage=build.STOCK_BACKUP.parent, internal_calls={
                          "UnityEngine.AnimationCurve::Internal_Create_Injected": pointer(lambda *args: None),
                          "UnityEngine.AnimationCurve::Internal_Destroy": pointer(lambda *args: None),
                          "UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject": offset(lambda: 0),
                          "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility::CreateMarker_Injected":
                              marker(lambda *args: None),
                      })


def release_frame_examples(release, fields):
    keys = ({(RECIPE_FORGET, "ForgetRecipe"), (RECIPE_LESSON, "Learned"), (RECIPE_LESSON, "Shared"), (TRAP_CAUSE, "Trap")}
            | {key for key in fields if key[0] in {DAMAGE_COLD, DAMAGE_DEFAULT, LIQUID_DAMAGE}}) & fields.keys()
    keys |= ({(DROP, "Drop"), (PELLET, "Convert")} | DAMAGE_FRAMES | GAS_NOUNS | REALITY_INTERDICT_KEYS) & fields.keys()
    subject_frames = {key for key in fields if key[0] == SLIP or (key[0] == DRINK and "=subject.itself=" in key[1])}
    keys |= subject_frames | {key for key in fields if key[0] in {KICKBACK, SUNSLAG}
                             or (key[0] == DRINK and "=boost=" in key[1] and key not in SOURCE_ALIASES)}
    motion_scope = "QudL10n.RightPanelLog.ProjectilePassBy"
    keys |= {key for key in fields if key[0] == motion_scope or key[1] == "Projectile pass-by"}
    if not keys:
        return []
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    source = (release / "round2-render-cases.xml").read_bytes()
    if hashlib.sha256(source).hexdigest() != receipt["round2_render_fixture_sha256"]:
        raise ValueError("The archived frame fixtures do not match the release verification.")
    cases = []
    for case in ET.fromstring(source).iter("case"):
        key = case.get("context"), case.get("id")
        if key not in keys:
            continue
        args = list(case.iter("arg"))
        if key in subject_frames:
            arg, = args
            if arg.get("name") != "subject" or arg.get("kind") not in {"subject", "player_subject"}:
                raise ValueError(f"Unexpected archived liquid notice subject: {key}")
            cases.append({"name": f"Archived liquid notice subject {len(cases)}", "context": key[0], "id": key[1],
                          "arguments": {"subject": {"type": "game-object", "name": arg.text or "旅者",
                                                    "player": arg.get("kind") == "player_subject"}},
                          "expected": case.get("expected"), "suffix": STATUS_MARK})
            continue
        substitutions = {}
        if key[0] == SUNSLAG:
            substitutions = {arg.get("name"): arg.text for arg in args if arg.get("kind") == "replace"}
            args = [arg for arg in args if arg.get("kind") != "replace"]
            if len(substitutions) != 3 or any(arg.text not in substitutions for arg in args):
                raise ValueError(f"Unexpected archived Sun Slag gospel slots: {key}")
        if any(arg.get("kind") not in {"string", "number"} for arg in args):
            raise ValueError(f"Unexpected archived frame fixture: {key}")
        arguments = {arg.get("name"): int(arg.text) if arg.get("kind") == "number" else substitutions.get(arg.text, arg.text or "")
                     for arg in args}
        expected = case.get("expected")
        if key == (KICKBACK, "Through"):
            expected = expected.replace("却直接穿了过去", "这一脚却穿了过去")
        sample = {"name": f"Archived frame {len(cases)}", "context": key[0], "id": key[1],
                  "reader": "stock-string-frame", "arguments": arguments,
                  "expected": expected, "suffix": "" if key[0] == motion_scope or key in GAS_NOUNS else STATUS_MARK}
        cases.append(sample)
        for (scope, alias), native in SOURCE_ALIASES.items():
            if native == key and (scope, alias) in fields:
                cases.append(dict(sample, name=f"Configured frame {len(cases)}", context=scope, id=alias))
        if key[0] == DAMAGE_DEFAULT:
            for context, cause in ((DAMAGE_IMPALEMENT, "穿刺"), (DAMAGE_SHRAPNEL, "破片")):
                if (context, key[1]) in fields:
                    cases.append(dict(sample, name=f"Derived damage frame {len(cases)}", context=context,
                                      expected=sample["expected"].replace("攻击", cause)))
    expected = (keys | {key for key in fields if key[0] in {DAMAGE_IMPALEMENT, DAMAGE_SHRAPNEL}}
                | {alias for alias, key in SOURCE_ALIASES.items() if key in keys and alias in fields})
    if {(case["context"], case["id"]) for case in cases} != expected:
        raise ValueError("The verified archive is missing a frame example.")
    return cases


def village_completion_expected(case):
    arguments = case["arguments"].get("bindings", case["arguments"])
    verb = arguments["verb"]
    canonical = {"放上东西": "put something on", "放入物品": "put something in", "祈祷于": "pray at",
                 "睡到自然醒": "sleep in"}.get(verb, verb)
    kind = case["context"].removeprefix(QUEST_INTERACTION)
    if kind == "muralText":
        prefix = arguments["playerName"] + "在探索未知之地时，"
        target = "传说中的机关" + arguments["itemName"]
    else:
        prefix = "你" if kind == "accomplishment" else "我已经"
        target = arguments["item"]["name"]
        if kind == "complete option":
            target = re.sub(r"\{\{[^|{}]+\|([^{}]*)\}\}", r"\1", target)
    return prefix + QUEST_ACTION_COMPLETED[canonical].replace("=target=", target) + "。"


def verify(game, merged, review, audit, out, payload):
    build, _ = stock_tools(game)
    catalog = payload / "Strings.Quests.zh.xml"
    strings = list(ET.parse(catalog).getroot().iter("string"))
    fields = {(node.get("Context") or "", node.get("ID")): node.get("Value", node.text or "")
              for node in strings if node.get("QudL10nScoped") == "true"}
    archive_cases = [case for path in sorted((review / "render-audit").glob("cases-*.json"))
                     for case in json.loads(path.read_text(encoding="utf-8-sig"))]
    runtime_only = FOCAL | HOOKED_BREAK | SOUP | {TITLE_CLUES, TITLE_SCOPE, OBSERVATION_REVEAL, IMPALER, LATCH_DETAILS,
                                                GLITCH, FRENZY, SUNSLAG_JOURNAL, REWARD, WRAPPER, ENDING, DISCOVERY, RECEIVE_ITEM, CULT, CONFIRM,
                                                *SAVE_RESULT, CONSUMED, SPECIAL_DEATH, PSYCHE, DESCRIPTION_SCOPE,
                                                MELEE_HIT, MELEE_INTERRUPT, MELEE_OUTCOME, MELEE_GUARD, STATUS_FEEDBACK,
                                                CRACKED_NOTICE, CRIPPLE_NOTICE, ENGULFMENT, TINKERING, VISIT_SCOPE} | RUNTIME_FIELDS | TEMPERATURES.keys() | RITUAL | DAMAGE_DEATH
    # The tinkering probe runs the original action methods, including the output assembled from nested fragments.
    runtime_only.update(RECHARGE | {DISASSEMBLY_ENTRY, "QudL10n.ItemEquipment.Crafting.Disarm"} | {context for context, _ in fields
                                    if context == DISASSEMBLY or context.startswith(DISASSEMBLY + " ")})
    runtime_only.update({VENDOR_ACTIONS, VENDOR_TITLE[0]} | {context for context, _ in VENDOR_RECHARGE})
    runtime_only.update(context for context, _ in VENDOR_REPAIR_IDENTIFY)
    runtime_only.update(context for context, _ in TRADE_SETTLEMENT)
    runtime_only.add(TRADE_DROP_REFUSAL[0])
    runtime_only.update(context for context, _ in TRADE_CATEGORY_UI)
    runtime_only.update({CODA_SHRINE, QUEST_ACTION_DISPLAY})
    runtime_only.update({CONK, ITEM_NAMING, RELIC_NAMES})
    runtime_only.update(ZONE_ENTRY_TITLES | ZONE_NAME_CONTEXTS | {ZONE_ENTRY_NOTES, TARGETING})
    runtime_only.update(DEPLOYMENT_NAME_SCOPES)
    runtime_only.update(FOOD_SCOPE)
    runtime_only.update(RECOVERY_SCOPE)
    runtime_only.update({CHARGE_DAMAGE, CHARGE_FAILURES, CIRCULATORY_DAMAGE, JUKE_FAILURES})
    runtime_only.update(scope for scope, _ in LIFE_DRAIN_FEEDBACK)
    runtime_only.update(scope for scope, _ in PART_INTERACTIONS)
    runtime_only.update(CONFIGURED_COMBAT_SCOPES)
    runtime_only.update(BELCH | {NECTAR_SCOPE, NIGHT_VISION_SCOPE, CLOCKWORK_SCOPE, WATER_RITUAL_CURSE, REGENERATION, UBERNOSTRUM})
    runtime_only.update((BAETYL_OFFER, LOAD_ERROR_SUMMARY[0], QUEST_STEP_ERROR))
    runtime_only.update({ELECTRICAL_SUPPLY_TITLE[0], EXPANDED_SLOTS})
    runtime_only.update({MINER_NAME, STATUE_NAME, STATUE_NAME + ".SubjectDetail.Unimax"})
    runtime_only.add(CHERUB_NAME)
    runtime_only.update(context for context, _ in fields if context.startswith(CHERUB_DESC))
    runtime_only.update({LIQUID_SURFACE + "StainFormat", STRIDE_EXTRUSION[0]})
    runtime_only.update(context for context, _ in fields if context.startswith(WALL_SNAPSHOT + "Description."))
    runtime_only.update({"QudL10n.RightPanelLog.LOC-003450", "QudL10n.RightPanelLog.Scene.Interactable"})
    runtime_only.add("FabricateFromSelf Ability DisplayName")
    runtime_only.update(IDENTIFICATION)
    runtime_only.add(SAVE_MISSING)
    runtime_only.update({POPUP_CONTROLS, TUTORIAL})
    runtime_only.update({JOPPA_PARTICLE, JOPPA_YELL[0]})
    runtime_only.update(context for context, _ in fields if context.startswith(CALL_TO_ARMS))
    runtime_only.update(MERCHANT_DIALOGUE | {ASTERISK_NAME, CULT_ROLES, DIALOGUE_TITLES, REPUTATION_DESCRIPTION,
                                             REPUTATION_REASON_DISPLAY, THAH_COMMENTARY, VILLAGE_INTRODUCTIONS})
    runtime_only.update(GODHED_STYLES | {DANCE_CONVERSATION[0], TOMB_GREETING[0], TOMB_PILGRIM_NAME})
    runtime_only.update(FUNGAL_LIMB_SCOPES | {BERATE, CRYPT_WALL, OPPORTUNE_ATTACKS, TRAVEL_ENCOUNTER})
    runtime_only.update({EXPLORATION_FEEDBACK, RING_GATE, SHRINE_LIQUID})
    runtime_only.update({"QudL10n.QuestJournal.Reclamation", "QudL10n.QuestJournal.RewardChoice"})
    runtime_only.update({"QudL10n.CombatDamage.MissingLimbs", "QudL10n.CombatDamage.SeveredLimb"})
    runtime_only.update({"QudL10n.HistoricalText.SultanSurface", "QudL10n.LOC-011637", "QudL10n.HistoricalText.EskhindSonnet",
                         "HistoricEvent NewGovernment founderName", "HistoricEntity BecomesKnownFor historic item name",
                         "HistoricEntity BecomesKnownFor item refname for spice"})
    runtime_only.update(context for context, _ in fields if context.startswith("EskhindSonnetBook Verse "))
    runtime_only.update({"QudL10n.Results.CheckpointRetire", "QudL10n.DebugTools.WorkshopUploader"})
    runtime_only.update({"QudL10n.DebugTools.WishDispatch", "QudL10n.RightPanelLog.Wish.Report"})
    runtime_only.update({"QudL10n.RightPanelLog.Wish", "QudL10n.RightPanelLog.Wish.Worship"})
    runtime_only.update(f"QudL10n.RightPanelLog.LOC-{loc:06d}" for loc in WISH_DIAGNOSTIC_STATEMENTS)
    runtime_only.update({"QudL10n.RightPanelLog.LOC-006642", "QudL10n.RightPanelLog.LOC-006643"})
    runtime_only.update({"QudL10n.DebugTools.Population", "QudL10n.DebugTools.BlueprintFinder",
                         "QudL10n.RightPanelLog.LOC-000472", "QudL10n.RightPanelLog.LOC-000473",
                         "QudL10n.RightPanelLog.CallToArms.WarningName"})
    runtime_only.add("QudL10n.RightPanelLog.AudioDiagnostics")
    runtime_only.update(FACTORY_STATISTIC_SCOPES)
    runtime_only.update(WORLD_REPORT_SCOPES)
    runtime_only.update(BRAIN_DIAGNOSTIC_SCOPES | WARM_EFFECT_WISH_SCOPES)
    runtime_only.update(FINAL_WISH_SCOPES)
    runtime_only.update({"QudL10n.DebugTools.Touch", "QudL10n.DebugTools.DeferredDisplay"})
    runtime_only.update({"QudL10n.DebugTools.Performance", "QudL10n.DebugTools.Reports"})
    runtime_only.update(context for context, _ in fields if context.startswith(REGIONAL_CREATURE))
    runtime_only.update(context for context, _ in fields if context.startswith(LOOK_PREFIX))
    runtime_only.update({ACTIVE_PART_NAMES, ACTIVE_PART_NAMES + ".ButcheryTool"})
    runtime_only.update({EQUIPMENT_POWER, POWER_CELL_SLAG[0], CELL_SUPPLY_TITLE[0], CHARGE_TAG, POWER_TRANSMISSION, TURRET_CHIRP[0]})
    runtime_only.update({SATELLITE, SAVED_SAP})
    runtime_only.update({RAPID_ADVANCEMENT, EXPERIENCE_MEAL[0], MODERN_BASE_VALUE, STAT_BOOST_LABEL})
    runtime_only.update(SURVIVAL_DISPLAY)
    runtime_only.add(CLONE_NAME)
    runtime_only.update({CAMPFIRE_MEAL, EQUIP_DROP_ERROR, INVENTORY_ABILITY[0]})
    runtime_only.update({TRAINING_BOOK, "QudL10n.RightPanelLog.LOC-002802"})
    runtime_only.update(ASCENSION_CABLE_FAILURES | {ASCENSION_STORY, ASCENSION_PARTY})
    runtime_only.update({FLUX_POUR, FLUX_TRAVEL, FLUX_WARNING})
    runtime_only.update({JOPPA_LANDMARK, LANDMARK, *SIGNPOST})
    runtime_only.update(context for context, _ in fields if context.startswith(LANDMARK_DIRECTIONS))
    runtime_only.update({POWER_SWITCH, POWER_DEVICE, POWER_FAILURE, PROCESSING, THROWN_IMPACT, TONIC_TARGET, TONIC_USE})
    runtime_only.update({"QudL10n.RightPanelLog.LightManipulation", "QudL10n.ItemEquipment.Interaction.Lathe"})
    runtime_only.add("QudL10n.RightPanelLog.LOC-002157")
    # These frames run through the stock structure generators with actual object and spice arguments.
    runtime_only.add(CODA_STRUCTURES)
    runtime_only.update(VILLAGE_TRADE_SPEECH | {GENERATED_SPEECH})
    runtime_only.update(VILLAGE_BOOK_SCOPES | CODA_BOOK_SCOPES | INSCRIPTION_SCOPES | {VILLAGE_TATTOO})
    # These templates run through the native Look and implant events with their original typed arguments.
    runtime_only.update({INSPECT_EFFECT, INSPECT_GENDER, IMPLANT_RULES, IMPLANT_DYNAMIC, IMPLANT_SOCIAL, *INSPECT_LISTS})
    runtime_only.update(IMPLANT_SOFTWARE)
    runtime_only.update(kind + " Postfix" for kind in ITEM_DECORATIONS)
    # The dialogue probe runs the stock renderer and compares random draws and voice insertions.
    runtime_only.update(SPEECH)
    runtime_only.update({COUNCIL, COUNCIL_MENU, LIBRARY, WATER_RITUAL_FAILURE} | WATER_RITUAL_SCOPES)
    runtime_only.update(context for context, _ in fields
                        if context.startswith((DYNAMIC_QUEST, CONVERSATION_FAILURE, PRONOUN_EXCHANGE)))
    runtime_only.update(context for context, _ in fields if context.startswith("QudL10n.Results.Achievement."))
    runtime_only.update(TERMINAL_POWER_SCOPES | {TERMINAL_SCOPE, CYBERNETICS_SCOPE})
    runtime_only.update({"QudL10n.RightPanelLog.LOC-003284", "QudL10n.LOC-007786"})
    runtime_only.update(LEGACY_PRONOUN_SCOPES)
    runtime_only.update(CHARACTER_SHEET_SCOPES)
    runtime_only.update(MUTATION_WORKFLOW_SCOPES)
    runtime_only.update(ENCLOSURE_SCOPES)
    runtime_only.update(MOVEMENT_SCOPES)
    # AbilitySetup supplies the source names to the original registered abilities in the flight probe.
    runtime_only.add("QudL10n.LOC-008571")
    runtime_only.update(scope for scope, _ in STASIS_DEFLECTION)
    runtime_only.update({SENTIENT_FEELING, SENTIENT_PREFERENCES})
    runtime_only.update({REGEN_TANK, REGEN_STATUS, BANNER_DESCRIPTION, BASILISK_DESCRIPTION})
    runtime_only.update({*PLAYER_TURN_SCOPES, TURN_MOVEMENT, TURN_SEED, *CLASSIC_INTERFACE_SCOPES})
    runtime_only.update({"QudL10n.LOC-006733", "QudL10n.RightPanelLog.LOC-006220"})
    runtime_only.update(CLASSIC_JOURNAL_DISPLAYS)
    runtime_only.update(EPITAPH_TEXT | EPITAPH_BINDINGS | {"Tombstone Engraving", "Tombstone (part2)", "EaterCryptPlaque engraving"})
    runtime_only.add("IPlaquePart Inscription")
    runtime_only.add(FINALIZE_ENTRY)
    runtime_only.update({SPREAD_NOTICE, SPREAD_STEPS, SPREAD_STORY})
    runtime_only.update(context for context, _ in fields if context.startswith(QUEST_NARRATIVE))
    runtime_only.update(context for context, _ in fields if context.startswith("Tombstone (part3) "))
    runtime_only.add(PLACE_NAME_RECORDS)
    runtime_only.update(REGION_DISCOVERY)
    runtime_only.add(RELIC_RECOVERY)
    runtime_only.update({CUDGEL_FOLLOWUP, GENOME_OUTCOME})
    runtime_only.update({"QudL10n.QuestJournal.GolemArmament", "ModDisplacer Description", GOLEM_DESCRIPTION, DISGUISE})
    runtime_only.update({LEADERBOARD, SAVED_RUN, SCOREBOARD})
    runtime_only.update(REACTION_SCOPES | GLITCH_LIQUIDS)
    runtime_only.update(context for context, _ in fields if context.startswith(OPTION_VALUE_PREFIX))
    runtime_only.add(INCANTATION_MODIFIER)
    runtime_only.update({INGREDIENT_DESCRIPTION, INGREDIENT_SERVINGS, INGREDIENT_STACK})
    runtime_only.update({REPUTATION_CHANGE, REPUTATION_PROMOTION, *REPUTATION_SHRINES})
    runtime_only.update({COLLISION, COMPANION, EXPLOSION_DEATH, QUILL_DAMAGE, QUILL_FRAGMENT_CONTEXT, RECIPE_INGREDIENT_SCOPE, "QudL10n.LOC-004366"})
    runtime_only.update({COMPANION_ABILITY, COMPANION_DIRECTION, COMPANION_FOLLOW, *COMPANION_ABILITY_LOGS})
    runtime_only.update({AUTO_EQUIP, DEVICE_FEEDBACK, UNEQUIP})
    runtime_only.update(APPLICATION_FRAMES)
    runtime_only.update({EQUIPMENT_STAT, EQUIPMENT_STAT + " - Activated", RECOILER_LOCATION, *EQUIPMENT_EXAMINE})
    runtime_only.update({RENAME, RENAME_RESULT, RENAME_ACHIEVEMENT[0], "GameObject Rename Prompt"})
    runtime_only.update(context for context, _ in fields if context.startswith(LOADOUT_NAME))
    typed_runtime = {key for key, text in fields.items()
                     if (key[0].startswith(("EquipmentLoadoutSystem ", "EquipmentLoadoutManager "))
                         or key[0] == "Manage Equipment Set Header")
                     and (text.endswith(STATUS_MARK) or key[0].endswith(" default name"))}
    typed_runtime.update((DEVICE_MENU, key) for key in ("DeployInfrastructure", "RecallVehicle", "RepairVehicle"))
    typed_runtime.update((MINE_INTERACTION, key) for key in ("ReachInteraction", "PhaseInteraction"))
    runtime_only.update({INFLUENCE_FAILURE, INVALID_OBJECT, DESCRIPTION_WITH_CLAUSE})
    typed_runtime.add(("QudL10n.RightPanelLog.DanceRitual", "RitualChoice"))
    typed_runtime.update((FLEE_NOTICE, DROP_OFF_NOTICE))
    # The native Physics probe exercises these frames through the actual message outlet.
    typed_runtime.update((DAMAGE, f"{cause}.{shape}")
                         for cause in ARCHIVED_DAMAGE_CAUSES for shape in ARCHIVED_DAMAGE_VARIANTS)
    runtime_only.add(FLYWHEEL_BREAKAGE)
    runtime_only.update(GLITCH_BODY)
    runtime_only.update(ARCHIVED_INTERACTIONS)
    runtime_only.update(PAX_LIMB_STORIES)
    runtime_only.update(FORGE_INSCRIPTIONS)
    # The original BornAsHeir probe pairs the year and miracle name draws with English.
    runtime_only.add("HistoricEvent BornAsHeir tombInscription")
    # The actual BloodyBattle probe pairs the two final spice choices with the stock sequence.
    runtime_only.add(BLOODY_BATTLE_TOMB)
    # The original FakedDeath generator verifies the ordered escape-place choices and gameplay search.
    runtime_only.add(FAKED_DEATH_TOMB)
    runtime_only.update({REGION_IDOL_SCOPE, REGION_NAME_SCOPE})
    runtime_only.add("HistoricEvent ForgeItem gospel appendix")
    fixtures = [case for case in archive_cases if (case["context"], case["id"]) in fields
                and case["context"] not in runtime_only and (case["context"], case["id"]) not in typed_runtime]
    for index, case in enumerate(fixtures):
        if case["context"] in SAVE_DEBUG_CONTEXTS and "|reviewZhSaveCause|" in fields[case["context"], case["id"]]:
            expected = case["expected"].replace("对抗Poison", "对抗毒素").replace("对抗Stun", "对抗眩晕")
            fixtures[index] = case = dict(case, expected=expected)
        if case["context"] == TONGUE:
            # The archived generic rendering subjects have no Body, so the stock slot falls back to "body".
            fixtures[index] = case = dict(case, expected=case["expected"].replace("的脸上长出了", "的躯干长出了"))
        if (case["context"], case["id"]) == ("LatchesOn WeaponHit Grab", "=subject.Does:latch= onto =object.the.name=!"):
            fixtures[index] = case = dict(case, expected=case["expected"].replace("咬住了", "牢牢扣住了", 1), suffix=STATUS_MARK)
        if case["context"] == "QudL10n Journal Dynamic Ruler Tab":
            fixtures[index] = case = dict(case, expected=case["expected"].replace("雷谢弗史", "雷谢夫史", 1), suffix=STATUS_MARK)
        if case["context"] == "QudL10n.LOC-008168":
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] == "QudL10n.LOC-003478":
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] == "QudNativeReview TreatAsSolid Message":
            expected = case["expected"].replace("寻常法则", "常态").replace("黑暗吞没", "黑暗吞噬")
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == ("", GOLEM_COMPLETION_RAW):
            fixtures[index] = case = dict(case, expected=case["expected"].replace("攀登尖塔。", "攀登纺锤。"), suffix=STATUS_MARK)
        if case["context"] in {"ModDisguise Mod DisplayName", "ModDisguise Instance Description Part1",
                               "ModDisguise Instance Description Reputation Lines"}:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] in {"Core GameEnd Level", "HighScoresRow - Top Line", "HighScoreScreen FetchLoaderboard ErrorWithStacktrace",
                               "HighScoresScreen HandleDelete AreYouSure"}:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == ("Run Duration Left", "=duration= =duration.pluralize:round= left."):
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == ("QudL10n.LOC-007646", "nose=lossNoun="):
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == ("", SCORE_TITLE):
            label, separator, tail = case["expected"].partition("（")
            label += "排行"
            fixtures[index] = case = dict(case, arguments=dict(case["arguments"], leaderboard=label),
                                          expected=label + separator + tail, suffix=STATUS_MARK)
        if case["context"] == RESHEPH_APPOINTMENT:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] == "Elec Gen DrinkCharge Unretained":
            fixtures[index] = case = dict(case, expected=case["expected"].replace("能量，却似乎", "电能，却"), suffix=STATUS_MARK)
        if (case["context"], case["id"]) == ("", "=subject.An= =subject.verb#ArriveVerb= =subject.to.the.direction=."):
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (BAETYL_FRAMES.get(case["context"]) == case["id"] or any(
            case["context"] == f"QudNativeReview {part} Message" and case["id"] in frames[:2]
            for part, frames in BLACK_MOTE_MESSAGES.items()
        )):
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] in {GOSSIP_FRAME, TEMPERATURE_REACHED, "ZoneManager StrataText"} or case["context"] in HISTORY_LEAF_OUTPUTS:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] == "HistoricEvent CapturedByBandits tombInscription":
            # The native escape frame draws the activity before the people it takes place among.
            expected = case["expected"].replace("在庶民中劳动", "在大众中居住").replace("在庶民中做工", "在百姓中居住")
            fixtures[index] = case = dict(case, expected=expected)
        if case["context"] == "HistoricEvent ChariotDrivesOffCliff Gospel":
            # The stock frame draws the travel phrase before the preposition.
            fixtures[index] = case = dict(case, expected=case["expected"].replace("在盐境跋涉途中", "绕行盐境远征时"))
        if case["context"] in TRANSMUTATION_FRAMES | {GRAFT_DETAILS, MUTATION_RULE}:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] in STORY_PROMPTS:
            expected = case["expected"]
            if case["context"].endswith("conversation prompt"):
                expected = expected.replace("的事……", "……")
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if case["context"].startswith((REALITY_FAILURE, SHORT_CIRCUIT)):
            fixtures[index] = case = dict(case, expected=case["expected"].replace("迸出四溅的火花", "突然火花四溅"), suffix=STATUS_MARK)
        if case["context"] in COLLISION_NOTICES:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] in THORN_NOTICES:
            expected = re.sub(r" (?=\d+ 点伤害)|(?<=\d) (?=点伤害)", "", case["expected"])
            expected = expected.replace("quills", "棘刺").replace("羽刺", "棘刺")
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if (case["context"], case["id"]) in DISK_DISPLAY:
            expected = case["expected"]
            if case["context"] == "QudL10n.LOC-007862":
                expected = expected.replace("}} ", "}}", 1)
            elif case["context"] == "DataDisk InventoryActionEvent MissingRequiredBits":
                expected = expected.replace("没有元件", "没有工匠元件")
            elif case["context"] == "DataDisk InventoryActionEvent YouLearnMod":
                expected = expected.replace("你掌握了", "你学会了「", 1).replace("}}改装。", "}}」改装。")
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if (case["context"], case["id"]) in TINKER_ACTIONS and case["context"] != TINKER_SNAPSHOT:
            context, expected = case["context"], case["expected"]
            if context == "Tinkering YouModXToBeY":
                expected = expected.replace("，现在它是", "（", 1).removesuffix("。") + "）。"
            elif context == "Tinkering Don'tHaveRequiredSkill":
                expected = expected.replace("你还没学会所需的技能「", "你缺少所需技能：", 1).replace("」！", "！")
            elif context == "Tinkering MissingIngredient":
                expected = expected.replace("以下材料", "所需材料", 1).removesuffix("！") + "。"
            elif context == "DataDisk You tinker up...":
                expected = expected.replace("造出了", "制造了", 1)
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if case["context"] in BODY_PRESENTATION | {PRONOUN_PROMPTS, "Faction Rank Text", "Faction Secret Description (extras)"} \
                or (case["context"], case["id"]) == GENDER_PROMPT:
            if case["expected"]:
                fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"].startswith(QUEST_INTERACTION) and case["context"] != QUEST_INTERACTION + "gospelText":
            expected = village_completion_expected(case) if case["context"].removeprefix(QUEST_INTERACTION) in QUEST_COMPLETED_WRAPPERS else case["expected"]
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if case["context"] in ITEM_RULES:
            expected = case["expected"].replace("热伤害", "高温伤害") if case["context"].startswith("AttackerElementalDamage ") else case["expected"]
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if case["context"] in {BROKEN_EQUIP, BROKEN_PARTICLE, REALITY_CONTEST}:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"].startswith(VILLAGE_WALL):
            expected = case["expected"]
            if case["context"] == VILLAGE_WALL + "bone display name animal":
                expected = expected.removeprefix("压实的") + "压成的墙"
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if case["context"] in {STUCK_STATE, STUCK_MOVE, STUCK_FALLBACK, STUCK_PARTICLE}:
            expected = case["expected"].replace("擒住", "抓住") if case["context"] == STUCK_PARTICLE else case["expected"]
            fixtures[index] = case = dict(case, expected=expected, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == (STUCK_DETAILS, STUCK_NAMED):
            arguments = dict(case["arguments"])
            arguments["name"] = arguments.pop("dependency")["name"]
            arguments["preposition"] = "in"
            fixtures[index] = case = dict(case, arguments=arguments,
                                          expected=case["expected"].replace("（在", "（").replace("中）", "里）"))
        if case["context"].startswith((FIELD_PICKER, DEPLOYMENT)) and case["context"] != DEPLOYMENT_LABEL:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == ("QudL10n.LOC-005583", "Deploy =weaponName="):
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (case["context"], case["id"]) == SHRINE_LIQUID_NEEDS:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"].startswith(ADJUNCT) or case["context"] in END_LOOKUPS - {CATEGORY_FRAME}:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if (case["context"].lower().startswith(LIQUID_PRESENTATION) or case["context"].startswith(PRESERVE_ITEM)
                or case["context"] in CONTAINER_PROMPTS | {SEVERED_LIMB}
                or case["context"].startswith(DISCHARGE) and case["context"] != DISCHARGE + "PassesThrough"):
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] in MARKOV_READING | RECOILER_REVIEWED.keys() | {SPOT, TWO_HEADED, MEAL, CHAVVAH, MAP_SHARE, RECIPE_OFFER, PELLET, TONGUE}:
            fixtures[index] = case = dict(case, suffix=STATUS_MARK)
        if case["context"] == SPOT and case["arguments"]["action"] == "explore":
            case["arguments"] = dict(case["arguments"], action="?")
            case["expected"] = case["expected"].removesuffix("移动。") + "探索。"
    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    release = Path(manifest["reference_release"])
    fixtures.extend(release_frame_examples(release, fields))
    for kind, name in (("Compact", "{{G|幸运}}苇民会之"), ("Epithet", "{{G|幸运}}，苇民会的")):
        key = BATTLE_ITEM_NAME, kind
        if key not in fields:
            continue
        for liberate, noun in ((True, "恩泽"), (False, "灾厄")):
            fixtures.append({"name": f"Battle item name / {kind} / {liberate}", "context": key[0], "id": key[1],
                             "reader": "stock-string-frame", "arguments": {
                                 "root": "{{G|幸运}}", "faction": "苇民会", "liberate": liberate,
                             }, "expected": name + noun})
    if (FAKED_DEATH_RETURN, "=emerged= from the =place=") in fields:
        fixtures.append({"name": "Faked death return", "context": FAKED_DEATH_RETURN,
                         "id": "=emerged= from the =place=", "reader": "stock-string-frame",
                         "arguments": {"emerged": "跃出", "place": "九天密库"}, "expected": "从九天密库中跃出"})
    if (FAKED_DEATH_ENTROPY, "ntropic") in fields:
        fixtures.append({"name": "Faked death pact search", "context": FAKED_DEATH_ENTROPY,
                         "id": "ntropic", "reader": "stock-lookup-text", "arguments": {}, "expected": FAKED_DEATH_PACT})
    if (MARRIAGE_BLESSING, "The =couple= are =blessing=") in fields:
        fixtures.append({"name": "Marriage blessing", "context": MARRIAGE_BLESSING,
                         "id": "The =couple= are =blessing=", "reader": "stock-string-frame",
                         "arguments": {"couple": "订婚", "blessing": "受尊崇"}, "expected": "愿天下订婚的人都受尊崇"})
    if (TAVERN_ITEM_NAME, "Present") in fields:
        fixtures.append({"name": "Tavern relic name", "context": TAVERN_ITEM_NAME, "id": "Present",
                         "reader": "stock-string-frame", "arguments": {
                             "root": "{{G|幸运}}", "sultan": "霜叶", "boon": "恩泽",
                         }, "expected": "{{G|幸运}}霜叶之恩泽"})
    handoff_examples = (
        (MISSING_ITEM, {"holder": "你", "item": "an {{W|盐背兽印记}}"}, "你没有{{W|盐背兽印记}}。"),
        (MISSING_ITEM, {"holder": "the {{G|村庄商人}}", "item": "一块青铜锭"}, "{{G|村庄商人}}没有一块青铜锭。"),
        (CANNOT_GIVE_ITEM, {"item": "the {{G|彩色圣歌}}"}, "你无法交出{{G|彩色圣歌}}！"),
        (TAKEN_ITEM, {"recipient": "你", "item": "{{W|盐背兽印记}} ×2"}, "你拿走了{{W|盐背兽印记}} ×2。"),
        (TAKEN_ITEM, {"recipient": "{{G|村庄商人}}", "item": "{{W|盐背兽印记}}"}, "{{G|村庄商人}}拿走了{{W|盐背兽印记}}。"),
    )
    for (context, key), arguments, expected in handoff_examples:
        if (context, key) in fields:
            fixtures.append({"name": f"Conversation handoff / {key} / {expected}", "context": context, "id": key,
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
    log_scope = "QudL10n.RightPanelLog."
    part_examples = (
        ("QudL10n.QuestJournal.Eating", "Meal", {"food": "an {{G|长生果}}"}, "你吃了{{G|长生果}}。"),
        ("QudL10n.QuestJournal.MutationInfection", "Mutation", {"mutation": "传送"}, "幼虫完成了发育，你获得了「传送」变异。"),
        (log_scope + "LOC-002479", "Mutation", {"mutation": "{{G|多足}}"}, "你获得了{{G|多足}}！"),
        (log_scope + "LOC-003003", "Your attack does not affect =objectName1=.", {"objectName1": "{{M|白板族}}"},
         "你的攻击对{{M|白板族}}无效。"),
        (log_scope + "LOC-003004", "Adaptation", {"attribute": "电击"}, "白板族已适应电击类伤害。"),
        (log_scope + "LOC-003126", "PassedThrough", {"attacker": "你", "target": "{{M|全息影像}}"},
         "你的攻击穿过了{{M|全息影像}}，未造成伤害。"),
        (log_scope + "LOC-003126", "PassedThrough", {"attacker": "{{Y|旅伴}}", "target": "你"},
         "{{Y|旅伴}}的攻击穿过了你，未造成伤害。"),
        (log_scope + "LOC-003147", "Other", {"term": "附肢"}, "你没有可快速提升的生理附肢！"),
        (log_scope + "LOC-003150", "Absorbed", {"name": "涅法尔"},
         "一团与涅法尔同调的光向外辐散。\n\n你感觉它在别处被吸收了。"),
        (log_scope + "LOC-003151", "Pacified", {"speaker": "{{Y|涅法尔}}"},
         "{{Y|涅法尔}}平静下来，垂下身子，散出一束和弦般的光。"),
        (log_scope + "LOC-004130", "Failed", {"item": "{{G|药剂}}", "target": "你"}, "{{G|药剂}}没能穿透你的护甲，损毁了。"),
        (log_scope + "LOC-004636", "Statement", {"actor": "你", "direction": "向东北"}, "&K你向东北迈了一步。"),
        (log_scope + "LOC-004636", "Statement", {"actor": "对手", "direction": ""}, "&K对手迈了一步。"),
        (log_scope + "CudgelBludgeon", "Reel", {"target": "你", "source": "{{G|锤手}}"}, "你被{{G|锤手}}的钝击震得踉跄。"),
        (log_scope + "CudgelBludgeon", "Reel", {"target": "{{R|沙卫}}", "source": "自己"}, "{{R|沙卫}}被自己的钝击震得踉跄。"),
        (log_scope + "LOC-005643", "Wait", {"rounds": "1"}, "你还要等1回合，才能下定决心丢掉东西！"),
        (log_scope + "LOC-005643", "Wait", {"rounds": "10"}, "你还要等10回合，才能下定决心丢掉东西！"),
        (log_scope + "LOC-005880", "Offline", {"owner": "{{Y|除碳者}}"}, "{{Y|除碳者}}的分子炮停止运转了。"),
        (log_scope + "DanceRitual", "StepRight", {"detail": "［舞步吻合］"}, "&G这一步跳对了！［舞步吻合］"),
        (log_scope + "DanceRitual", "StepWrong", {"detail": "［舞步不吻合］"}, "&R这一步跳错了！［舞步不吻合］"),
        (log_scope + "DanceRitual", "DanceFailed", {"detail": "［你提前离场了］"}, "舞蹈以失败告终！［你提前离场了］"),
        (log_scope + "DanceRitual", "DanceSucceeded", {"detail": ""}, "舞蹈顺利结束！"),
    )
    for context, key, arguments, expected in part_examples:
        if (context, key) in fields:
            fixtures.append({"name": f"Part notice / {context} / {key} / {expected}", "context": context,
                             "id": key, "reader": "stock-string-frame", "arguments": arguments,
                             "expected": expected, "suffix": STATUS_MARK})
    ascent = "QudL10n.LOC-013704"
    entomb = ("The sealing mechanisms inside this sarcophagus will certainly kill you if you close =reflexive= "
              "inside. Are you sure you want to enter the sarcophagus?\n\nType 'ENTOMB' to confirm.")
    journey_examples = [
        (ascent, "=location=, =noteText=", {"location": "抵达地点", "noteText": "{{Y|盐湖}}"}, "抵达地点，{{Y|盐湖}}"),
        (log_scope + "LOC-000471", "Statement", {"table": "Junk 1", "contact": "support@freeholdgames.com"},
         "生成表「Junk 1」时出错。\n\n请将此错误报告至 support@freeholdgames.com。"),
        (log_scope + "LOC-001123", "Error", {"detail": "{{R|JoppaWorld.10.3.1.1.10}}"}, "区域构建失败。{{R|JoppaWorld.10.3.1.1.10}}"),
        ("QudL10n.LOC-003478", entomb, {"reflexive": "yourself"},
         "如果把自己封在石棺里，棺内的密封机构必定会让你丧命。确定要进入石棺？\n\n输入「ENTOMB」以确认。"),
        ("QudL10n.LOC-003478", entomb, {"reflexive": "yourselves"},
         "如果把自己封在石棺里，棺内的密封机构必定会让你丧命。确定要进入石棺？\n\n输入「ENTOMB」以确认。"),
        ("QudL10n.QuestJournal.DeepDream", "Woke", {"identity": "洞穴蜘蛛「{{Y|梦旅者}}」"}, "你从漫长而逼真的梦中醒来，又过起了洞穴蜘蛛「{{Y|梦旅者}}」的生活。"),
        (log_scope + "LOC-002684", "Inactive", {"terminal": "{{G|主机终端}}"}, "{{G|主机终端}}没有反应。"),
        ("QudL10n.ItemEquipment.GeneratedName.Miner", "Ability", {"mark": "II", "payload": "{{C|冷冻}}"},
         "布设地雷［II 型{{C|冷冻}}］"),
    ]
    for code, direction in (("N", "北"), ("NE", "东北"), ("E", "东"), ("SE", "东南"), ("S", "南"),
                            ("SW", "西南"), ("W", "西"), ("NW", "西北"), ("C", "中央")):
        journey_examples.append((ascent, f"=location= ({code})", {"location": "{{G|盐湖}}"}, f"{{{{G|盐湖}}}}（{direction}）"))
    for key, direction, distance in (("North", "北", 1), ("East", "东", 2), ("South", "南", 4), ("West", "西", 8)):
        journey_examples.append((JOURNAL_LANDMARK_DIRECTIONS, key, {"distance": str(distance)}, f"以{direction} {distance} 帕拉桑"))
    journey_examples.extend((
        (JOURNAL_LANDMARK_DIRECTIONS, "Depth", {"distance": "3"}, "，地下 3 层"),
        (JOURNAL_LANDMARK_DIRECTIONS, "Near", {"landmark": "{{Y|红岩}}", "depth": ""}, "{{Y|红岩}}附近"),
        (JOURNAL_LANDMARK_DIRECTIONS, "Near", {"landmark": "", "depth": "，地下 2 层"}, "附近，地下 2 层"),
        (JOURNAL_LANDMARK_DIRECTIONS, "Single", {"landmark": "乔帕", "first": "以北 1 帕拉桑", "depth": ""}, "乔帕以北 1 帕拉桑"),
        (JOURNAL_LANDMARK_DIRECTIONS, "Both", {"landmark": "红岩", "first": "以西 1 帕拉桑", "second": "以北 1 帕拉桑", "depth": "，地下 3 层"},
         "红岩以西 1 帕拉桑、以北 1 帕拉桑，地下 3 层"),
    ))
    for context, key, arguments, expected in journey_examples:
        if (context, key) in fields:
            fixtures.append({"name": f"Journey / {key} / {arguments}", "context": context, "id": key,
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
    equipment_examples = (
        (log_scope + "LOC-003098", "Discharge", {"amount": 1, "liquid": "{{G|黏胶}}"}, "1 特拉姆{{G|黏胶}}喷了你一身。"),
        (log_scope + "LOC-003099", "Discharge", {"amount": 3, "liquid": "{{G|黏胶}}", "target": "{{Y|旅伴}}"}, "3 特拉姆{{G|黏胶}}喷了{{Y|旅伴}}一身。"),
        (log_scope + "LOC-003272", "Player", {"device": "灭火义体", "amount": 1, "liquid": "{{G|黏胶}}"}, "你的灭火义体喷出了 1 特拉姆{{G|黏胶}}，溅了你一身。"),
        (log_scope + "LOC-003273", "Observer", {"target": "旅伴", "device": "灭火义体", "amount": 4, "liquid": "{{G|黏胶}}"},
         "旅伴的灭火义体喷出了 4 特拉姆{{G|黏胶}}，溅了旅伴一身。"),
        (log_scope + "LOC-014356", "InPath", {"actor": "{{Y|观察者}}", "beam": "石化光束"}, "你正挡在{{Y|观察者}}发出的石化光束前方"),
        (log_scope + "LOC-014357", "InPath", {"actor": "{{Y|观察者}}", "beam": "双虹膜射束"}, "你正挡在{{Y|观察者}}发出的双虹膜射束前方"),
    )
    for context, key, arguments, expected in equipment_examples:
        if (context, key) in fields:
            fixtures.append({"name": f"Equipment notice / {context} / {key}", "context": context, "id": key,
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
    sources = log_scope + "DamageSources"
    source_examples = [(sources, key, {"owner": "{{Y|敌人}}的", "item": "{{G|齿轮}}"}, expected)
                       for key, expected in (
                           ("Spores", "{{Y|敌人}}的孢子"), ("Adrenal", "肾上腺压力"),
                           ("Projectile", "{{Y|敌人}}的投射物"), ("Disintegration", "{{Y|敌人}}的崩解"),
                           ("Concussion", "{{Y|敌人}}的震慑冲击"), ("PsychicTrauma", "{{Y|敌人}}的精神攻击累积的创伤"),
                           ("Contents", "{{G|齿轮}}"), ("Elemental", "{{Y|敌人}}的{{G|齿轮}}"),
                       )]
    source_examples.extend((
        (sources, "Fragment", {"cause": "{{G|齿轮}}"}, "，源于{{G|齿轮}}。"),
        (sources, "Positive", {"target": "你", "cause": "孢子", "amount": 1, "damageType": "{{icy|cold damage}}"},
         "你因孢子受到1点{{icy|寒冷伤害}}。"),
        (sources, "Zero", {"target": "{{Y|旅伴}}", "cause": "自己的震慑冲击"}, "{{Y|旅伴}}没有因自己的震慑冲击受到伤害。"),
        (log_scope + "LegacyDamage.Generic", "Positive", {"target": "你", "amount": 4, "type": "{{icy|cold damage}}", "detail": "，击中头部。"},
         "你受到4点{{icy|寒冷伤害}}，击中头部。"),
        (log_scope + "LegacyDamage.Generic", "Zero", {"target": "{{Y|旅伴}}", "detail": "。"}, "{{Y|旅伴}}没有受到伤害。"),
    ))
    for actor, label, cause in (("{{Y|旅伴}}", "Named", "遭{{G|载具}}碾压"), ("你", "Unknown", "遭到碾压")):
        scope = log_scope + "LOC-013313"
        arguments = {"target": actor, "source": "{{G|载具}}", "amount": 4, "damageType": "damage"}
        source_examples.extend((
            (scope, "Fragment." + label, arguments, "遭到{{G|载具}}碾压。" if label == "Named" else "遭到碾压。"),
            (scope, "Positive." + label, arguments, actor + "因" + cause + "受到4点伤害。"),
            (scope, "Zero." + label, arguments, actor + "因" + cause + "没有受到伤害。"),
        ))
    for context, key, arguments, expected in source_examples:
        if (context, key) in fields:
            fixtures.append({"name": f"Damage source / {context} / {key}", "context": context, "id": key,
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
    slam = log_scope + "SlamImpact"
    fabrication = log_scope + "FabricationAction"
    impact_examples = (
        (slam, "Direct", {"owner": "自己的"}, "自己的猛击"),
        (slam, "Wall", {"walls": "{{W|2}}"}, "撞上{{W|2}}堵墙"),
        (slam, "Wall", {"walls": "{{r|5}}"}, "撞上{{r|5}}堵墙"),
        (slam, "Weapon", {"weapon": "{{W|钨锤}}"}, "用{{W|钨锤}}"),
        (slam, "Death", {"victim": "你", "attacker": "{{Y|守卫}}", "weapon": ""}, "你被{{Y|守卫}}猛击致死。"),
        (slam, "Death.Wall", {"victim": "{{M|旅伴}}", "attacker": "你", "weapon": "用{{W|钨锤}}", "walls": 5},
         "{{M|旅伴}}被你用{{W|钨锤}}打得撞上5堵墙，因而丧命。"),
        (fabrication, "Excavated", {"actor": "你", "amount": 1, "item": "{{G|石块}}"}, "你从身上挖出1件{{G|石块}}。"),
        (fabrication, "Fabricated", {"actor": "你", "amount": 2, "item": "{{G|石块}}"}, "你用自身的材料制造出2件{{G|石块}}。"),
        (fabrication, "Excavated.Material", {"actor": "{{Y|旅伴}}", "amount": 1, "item": "石块", "source": "残骸与碎屑"},
         "{{Y|旅伴}}从残骸与碎屑中挖出1件石块。"),
        (fabrication, "Fabricated.Material", {"actor": "{{Y|旅伴}}", "amount": 3, "item": "弹药", "source": "残骸与碎屑"},
         "{{Y|旅伴}}用残骸与碎屑制造出3件弹药。"),
        (fabrication, "Damage", {"source": "自身"}, "将自身用作原料"),
        (fabrication, "Damage", {"source": "残骸与碎屑"}, "将残骸与碎屑用作原料"),
    )
    for context, key, arguments, expected in impact_examples:
        if (context, key) in fields:
            fixtures.append({"name": f"Impact / {context} / {key} / {arguments}", "context": context, "id": key,
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
    tested = {(case["context"], case["id"]) for case in fixtures}
    completed_actions = QUEST_ACTION + ".Completed"
    for action, frame in QUEST_ACTION_COMPLETED.items():
        key = (completed_actions, action)
        if key not in fields:
            continue
        for name in ("木柜", "{{Y|彩绘石匣}}"):
            fixtures.append({"name": f"Completed village quest / {action} / {name}", "context": key[0], "id": key[1],
                             "reader": "stock-string-frame", "arguments": {"target": name},
                             "expected": frame.replace("=target=", name)})
        tested.add(key)
    armor_frames = sorted(key for key in fields if key[0] == STATUS_SCOPE
                          and key[1].startswith((STATUS_SCOPE + ":ArmorDescription:", STATUS_SCOPE + ":ArmorDetails:")))
    reviewed_panels = sorted(key for key in fields if key[0] == EFFECT_PANEL_SCOPE and "=amount=" in fields[key])
    panel_frames = armor_frames + reviewed_panels
    for index, key in enumerate(panel_frames):
        for amount in ("0", "12"):
            fixtures.append({"name": f"Status panel {index} amount {amount}", "context": key[0], "id": key[1],
                             "reader": "stock-string-frame", "arguments": {"amount": amount},
                             "expected": fields[key].removesuffix(STATUS_MARK).replace("=amount=", amount), "suffix": STATUS_MARK})
    tested.update(panel_frames)
    named_panels = sorted(key for key in fields if key[0] == EFFECT_PANEL_SCOPE and "=name=" in fields[key])
    for index, key in enumerate(named_panels):
        for name in ("{{Y|木床}}", "{{R|斥候}}"):
            arguments = {"name": name}
            expected = fields[key].removesuffix(STATUS_MARK).replace("=name=", name)
            if "=volume=" in expected:
                arguments["volume"] = 3
                expected = expected.replace("=volume=", "3")
            fixtures.append({"name": f"Named status panel {index} / {name}", "context": key[0], "id": key[1],
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
    tested.update(named_panels)
    containment_frames = sorted(key for key in fields
                                if key[0] in {CONTAINMENT_FEEDBACK, LONG_BLADES, MELEE_ABILITY, POWER_ACTION, STASIS_ENTANGLER, WINDUP}
                                and "=" in fields[key])
    for key in containment_frames:
        for actor, target in (("你", "旧柜"), ("{{Y|旅伴}}", "{{B|生化舱}}")):
            frame = fields[key]
            values = {"actor": actor, "target": target, "device": target, "field": target, "action": "拨动", "control": "开关",
                      "turns": 1 if actor == "你" else 4,
                      "tool": "" if actor == "你" else "用{{C|钥匙}}", "detail": "" if actor == "你" else "，然后收手"}
            arguments = {slot: value for slot, value in values.items() if f"={slot}=" in frame}
            expected = frame.removesuffix(STATUS_MARK)
            for slot, value in arguments.items():
                expected = expected.replace(f"={slot}=", str(value))
            fixtures.append({"name": f"Status display {key[0]} / {key[1]} / {target}", "context": key[0], "id": key[1],
                             "reader": "stock-string-frame", "arguments": arguments, "expected": expected,
                             "suffix": STATUS_MARK})
    tested.update(containment_frames)
    composite_values = {"stat": ("敏捷", "敏捷"), "penalty": (-4, "-4"), "speed": (-10, "-10"),
                        "mutation": ("传送", "传送"), "tier": (2, "2"), "tier.signed": (2, "+2")}
    for key in sorted(key for key in fields if key[0] == EFFECT_PANEL_SCOPE
                      and any(f"={slot}=" in fields[key] for slot in composite_values)):
        expected = fields[key].removesuffix(STATUS_MARK)
        arguments = {}
        for slot, (value, rendered) in composite_values.items():
            if f"={slot}=" in expected:
                expected = expected.replace(f"={slot}=", rendered)
                arguments[slot.split(".", 1)[0]] = value
        fixtures.append({"name": "Composite status panel " + key[1], "context": key[0], "id": key[1],
                         "reader": "stock-string-frame", "arguments": arguments, "expected": expected, "suffix": STATUS_MARK})
        tested.add(key)
    for loc, predicate in (("001201", "飞了起来。"), ("001204", "落回了地面。"), ("001209", "摔到了地上。")):
        key = ("QudL10n.RightPanelLog.LOC-" + loc, "Statement")
        if key not in fields:
            continue
        for actor in ("{{R|沙卫}}", "{{Y|双生旅伴}}"):
            fixtures.append({"name": "Observed flight " + loc + " / " + actor, "context": key[0], "id": key[1],
                             "reader": "stock-string-frame", "arguments": {"actor": actor},
                             "expected": actor + predicate, "suffix": STATUS_MARK})
        tested.add(key)
    stain_titles = {(EFFECT_PANEL_SCOPE, "LiquidStained.Title." + form) for form in ("Single", "Mixed")}
    if any(context.startswith(DIMENSION_SCOPE) for context, _ in fields):
        identities = [case for case in archive_cases
                      if case["context"] in DIMENSION_IDENTITIES and case["reader"] == "generated-dimension"]
        if len(identities) != 24 or any((case["context"], case["id"]) in fields for case in identities):
            raise ValueError("Expected 24 original, unmodified dimension name examples.")
        fixtures.extend(identities)
    remaining = {key for key in fields.keys() - tested
                 if key not in ROCKS | WAVEFORM and key[0] not in MOVE_CONTEXTS | HISTORIC_EXAMPLES | {GLASS_SCOPE, RECIPE_SCOPE}
                 and key[0] not in runtime_only and key not in stain_titles | typed_runtime
                 and not (key[0] == "QudL10n.RightPanelLog.LegacyDamage" and key[1] in FORCED_PHASE_DAMAGE)
                 and not (key[0] == RECOVERY_NARRATIVE and key[1].removeprefix(RECOVERY_NARRATIVE + ":") in {*RECOVERY_BLEED_ACTIONS, "LOC-000937"})
                 # The stock Campfire probe renders the two typed ingredient arguments in RollIngredients.
                 and key[0] not in {"Campfire random ingredient creaturePossessive",
                                    "Campfire random ingredient creatureBodyPart"}
                 and key[1] not in COMPOSED_IDS and not (key[0] == ANNAL_SCOPE and key[1] in STORY_SITES)}
    missing = sorted((context, id_) for context, id_ in remaining
                     if context not in STATIC_SUPPORT_CONTEXTS | {QUEST_ACTION}
                     and (TEMPLATE.search(id_) or TEMPLATE.search(fields[context, id_])))
    if not tested or missing:
        raise ValueError(f"Staged native parameters without archived replay examples: {missing}")
    fixtures.extend({"name": f"Stock lookup {index}", "context": context, "id": id_,
                     "reader": "stock-lookup-text", "arguments": {}, "expected": fields[context, id_]}
                    for index, (context, id_) in enumerate(sorted(remaining)))
    existing_cases = []
    if any(id_ in COMPOSED_IDS for _, id_ in fields):
        labels = audited_labels(release, audit, source_index(merged))
        for location in sorted(EXISTING_FIXED):
            context, id_, expected = labels[location]
            if (context, id_) in fields:
                raise ValueError(f"Map secret baseline is shadowed by a staged string: {location}")
            existing_cases.append({"name": f"Workshop lookup {location}", "context": context, "id": id_,
                                   "reader": "stock-lookup-text", "arguments": {}, "expected": expected})
        fixtures.extend(existing_cases)
    tutorial_cases = []
    unbound_key = ABILITY_SCOPE + ":AbilityMenuUnbound"
    if any(node.get("ID") == unbound_key for node in strings):
        tutorial_cases = [dict(case, reader="stock-tutorial-key") for case in archive_cases
                          if (case["context"], case["id"]) == TUTORIAL_APPENDIX]
        if len(tutorial_cases) != 3 or TUTORIAL_APPENDIX in fields:
            raise ValueError("Expected the three original Workshop tutorial samples.")
        for case in tutorial_cases:
            if "CmdAbilities" not in case["arguments"]["keys"]:
                case["expected"] = "（主动能力菜单{{K|尚未绑定快捷键}}）"
        fixtures.extend(tutorial_cases)
    if len(fixtures) != len({case["name"] for case in fixtures}):
        raise ValueError("Duplicate archived native parameter example.")

    with TemporaryDirectory(prefix="native-parameter-", dir=out.parent) as temp:
        temporary = Path(temp)
        replay = temporary / "Replay.cs"
        replay.write_text(probe_source(review), encoding="utf-8")
        cases = temporary / "cases.json"
        cases.write_text(json.dumps(fixtures, ensure_ascii=False), encoding="utf-8")
        exe = temporary / "Replay.exe"
        stock = build.STOCK_BACKUP
        refs = [stock, *(path for path in sorted(build.MANAGED.glob("*.dll")) if path.name != stock.name)]
        build.run([build.DOTNET, build.CSC, "/nologo", "/nostdlib+", "/utf8output", f"/out:{exe}",
                   *(f"/reference:{path}" for path in refs), payload / "QuestDisplayPatch.cs", replay])
        result = subprocess.run([sys.executable, "-X", "utf8", __file__, "--child", str(game), str(exe),
                                 str(cases), str(merged / "mod-data/Statistics.xml"), str(catalog)],
                                capture_output=True, text=True, encoding="utf-8-sig")
    observations = {}
    for line in result.stdout.splitlines():
        if line.startswith('{"name":'):
            row = json.loads(line)
            observations[row["name"]] = row

    failed = []
    with out.open("w", encoding="utf-8-sig", newline="") as report:
        writer = csv.writer(report)
        writer.writerow(("Context", "ID", "Case", "Expected", "Actual", "Error"))
        for case in fixtures:
            expected = (case["expected"] if case.get("reader") == "stock-lookup-text"
                        else replay_expected(case["context"], case["expected"]) + case.get("suffix", ""))
            if (case["context"].startswith(RELIC_DISCOVERY) or case["context"] in RELIC_RECORDS
                    or (case["context"], case["id"]) in {ABANDON_HOPE_ENTRY, BUDDED_CLONE_ENTRY, BUDDED_CLONE_GOSPEL}):
                expected += STATUS_MARK
            row = observations.get(case["name"], {})
            actual = row.get("actual")
            error = row.get("error", "No output recorded" if not row else "")
            writer.writerow((case["context"], case["id"], case["name"], expected, actual, error))
            if actual != expected or error:
                failed.append(case["name"])
    if result.returncode or failed:
        print(result.stderr, file=sys.stderr)
        raise ValueError(f"{len(failed)} replay failures. First cases: {failed[:8]}")
    print(f"Verified {len(fixtures)} examples for {len(tested | remaining)} staged string keys.")
    source = "bundled base strings" if catalog.with_name("QudZhBase.Strings.zh.xml").is_file() else "Workshop strings"
    if existing_cases:
        print(f"Verified {len(existing_cases)} map secret labels from the {source}.")
    if tutorial_cases:
        print(f"Verified {len(tutorial_cases)} tutorial command binding variants from the {source}, including the unbound fallback.")


if __name__ == "__main__":
    if sys.argv[1:2] == ["--child"]:
        raise SystemExit(run_child(*(Path(path) for path in sys.argv[2:])))
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=ROOT.parent)
    parser.add_argument("--merged-resources", type=Path)
    parser.add_argument("--native-review", type=Path)
    parser.add_argument("--fixed-audit", type=Path)
    parser.add_argument("--preview", type=Path, default=ROOT / "dist/QudZhHarmonyPreview")
    args = parser.parse_args()
    game = args.game.resolve()
    merged = args.merged_resources or game / "outputs/qud-zh-merged-2.0.212.32"
    review = args.native_review or game / "LocalizationResearch/LocalizationResearch/NativeTemplateReview/2.0.212.32"
    audit = args.fixed_audit or game / "LocalizationResearch/LocalizationResearch/HardcodedTextAudit/2.0.212.32/RightPanelLog/typed-calls.jsonl"
    out = ROOT / "local/harmony-native-parameters-validation.csv"
    out.parent.mkdir(exist_ok=True)
    verify(game, merged.resolve(), review.resolve(), audit.resolve(), out, args.preview.resolve())
