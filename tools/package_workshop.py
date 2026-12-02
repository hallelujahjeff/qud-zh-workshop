"""Stage the reviewed sample files for Caves of Qud's Workshop uploader."""

import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import subprocess
import sys
from tempfile import TemporaryDirectory
from time import perf_counter
import zipfile
from pathlib import Path
from xml.etree import ElementTree as ET


from catalogs.quest_catalog import CLEAN, create_catalog, preserve_quest_configuration
from catalogs.fixed_notices import generate as fixed_catalog
from catalogs.numeric_notices import generate as numeric_catalog
from catalogs.conversation_catalog import add_conversations
from catalogs.place_catalog import add_cybernetics_displays, add_places, add_terminal_displays, add_visit_records
from catalogs.lair_name_catalog import build_lair_name_pools
from catalogs.item_naming_catalog import build_item_naming_colors
from catalogs.missile_catalog import generate as missile_catalog
from catalogs.classic_interface_catalog import MANUAL_XML, add_classic_interface, add_loading_labels, manual_overlay
from catalogs.player_turn_catalog import add_player_turn
from catalogs.mutation_catalog import OVERLAY as MUTATION_XML, add_mutation_workflow, add_variant_names, generate as mutation_catalog
from catalogs.chargen_catalog import EMBARK_XML, add_character_sheet, add_legacy_pronouns, generate as chargen_catalog
from catalogs.ability_status_catalog import generate as ability_status_catalog
from catalogs.effect_template_catalog import OVERLAY as EFFECT_XML, generate as effect_template_catalog
from catalogs.ability_template_catalog import OVERLAY as ABILITY_XML, generate as ability_template_catalog
from catalogs.ability_lifecycle_catalog import generate as ability_lifecycle_catalog
from catalogs.narrative_catalog import generate as narrative_catalog
from catalogs.native_template_catalog import add_reviewed_descriptions, generate as native_template_catalog
from catalogs.upstream_lookup_catalog import SPICE_OUTPUT, add as upstream_lookup_catalog, spice_payload
from catalogs.map_secret_catalog import add as map_secret_catalog
from catalogs.chronicle_spice_catalog import generate as chronicle_spice_catalog
from catalogs.status_notice_catalog import add as status_notice_catalog
from catalogs.cookbook_catalog import add as cookbook_catalog
from catalogs.journal_note_catalog import add as journal_note_catalog
from catalogs.liquid_notice_catalog import add as liquid_notice_catalog
from catalogs.reward_and_speech_catalog import add as reward_and_speech_catalog
from catalogs.village_coda_catalog import add as village_coda_catalog
from catalogs.end_game_catalog import add as end_game_catalog
from catalogs.creature_notice_catalog import add as creature_notice_catalog
from catalogs.remaining_notice_catalog import add as remaining_notice_catalog, hero_naming_overlay
from catalogs.movement_notice_catalog import add_movement_notices
from catalogs.enclosure_catalog import add_enclosure
from catalogs.damage_death_catalog import add as damage_death_catalog
from catalogs.special_death_catalog import DAMAGE_TYPES_XML, add as special_death_catalog, damage_message_overlay
from catalogs.standalone_resources import load_bundle, overlay_xml


ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT / "mod"
DIST = ROOT / "dist"
STAGING = ROOT / "local" / "workshop-stage"
FOLDER = "QudZhWorkshopProbe"
FILES = ("manifest.json", "Strings.EmptySlot.zh.xml", "EmptySlotPatch.cs", "Preview.png")
CONTEXT = "HallelujahJeff.QudZhWorkshopProbe"
SKILL_XML = "Skills.QudZh.zh.xml"


def reviewed_skill_overlay(release, merged):
    receipt = json.loads((release / "skills-verification.json").read_text(encoding="utf-8-sig"))
    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    resources = (merged / "mod-data/Skills.xml").read_bytes()
    reviewed = next(row for row in manifest["xml_outputs"] if row["file"] == "Skills.xml")
    source = next(row for row in manifest["sources"] if Path(row["source"]).name == "Skills.xml")
    if hashlib.sha256(resources).hexdigest() != reviewed["sha256"] or source["source_sha256"] != receipt["source_sha256"]:
        raise ValueError("The merged skill descriptions do not match the reviewed source.")

    skills = ET.fromstring(resources)
    descriptions = {(line.get("Name"), power.get("Name")): power.attrib["Description"]
                    for line in skills.findall("skill") for power in line.findall("power") if "Description" in power.attrib}
    root = ET.Element("skills", Lang="zh", Encoding="utf-8")
    parents = {}
    for row in receipt["implemented"].values():
        skill, power = row["skill"], row["power"]
        text = CLEAN.sub("", descriptions[skill, power]).strip()
        text = text.replace("主动；冷却", "主动，冷却").replace("坚韧", "体质").replace("豁免；难度", "豁免，难度")
        if power == "Hook and Drag":
            text = text.replace("斧跟勾住", "斧跟钩住")
        elif power == "Shake It Off":
            text = "处于晕眩或受到震慑时，你每回合都有（体质 - 10）% 的几率摆脱该效果。你受到的毒性伤害减少 25%。"
        elif power == "Staggering Block":
            text = "每当你格挡对手的攻击，都有（力量 × 2 - 35）% 的几率使对手受到震慑，持续 1d2 回合。"
        if not text or (skill in parents and any(child.get("Name") == power for child in parents[skill])):
            raise ValueError(f"Missing or repeated skill description: {skill} / {power}")
        if skill not in parents:
            parents[skill] = ET.SubElement(root, "skill", Name=skill)
        ET.SubElement(parents[skill], "power", Name=power, Description=text + "〔第2轮〕")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(receipt["implemented"])


def check_sources():
    manifest = json.loads((MOD / "manifest.json").read_text(encoding="utf-8"))
    for field in ("ID", "Version", "Title", "Author", "Description", "Tags"):
        if not isinstance(manifest.get(field), str) or not manifest[field].strip():
            raise ValueError(f"Invalid manifest field: {field}")
    preview = (MOD / "Preview.png").read_bytes()
    if manifest.get("PreviewImage") != "Preview.png" or preview[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Expected the sample PNG preview named in the manifest.")
    root = ET.parse(MOD / "Strings.EmptySlot.zh.xml").getroot()
    expected = (CONTEXT, CONTEXT + ".EmptyEquipmentSlot")
    if root.tag != "strings" or root.get("Lang") != "zh" or len(root) != 1:
        raise ValueError("The sample must contain one simplified Chinese string.")
    node = root[0]
    if node.tag != "string" or (node.get("Context"), node.get("ID")) != expected or not node.get("Value"):
        raise ValueError("The sample XML lookup key or value does not match the C# hook.")
    for name in FILES:
        path = MOD / name
        if not path.is_file() or path.is_symlink():
            raise ValueError(f"Expected a regular source file: {name}")


def package(folder, payload, optional_outputs=(), *, stage_only=False):
    target = (STAGING if stage_only else DIST) / folder
    target.mkdir(parents=True, exist_ok=True)
    # A staged draft never overwrites a folder linked to an existing Steam item.
    extras = {path.name for path in target.iterdir()} - payload.keys()
    stale_outputs = [target / name for name in optional_outputs if name in extras]
    extras -= {path.name for path in stale_outputs if path.is_file() and not path.is_symlink()}
    if extras:
        raise ValueError(f"Stage into a clean output directory. Existing entries: {sorted(extras)}")
    for name, data in payload.items():
        output = target / name
        if output.is_symlink() or (output.exists() and not output.is_file()):
            raise ValueError(f"Expected a regular output file: {name}")
        if not output.exists() or output.read_bytes() != data:
            output.write_bytes(data)
    for output in stale_outputs:
        output.unlink()

    print(f"Workshop staging folder: {target}")
    if stage_only:
        return

    if folder == "QudZhHarmonyPreview":
        subprocess.run([sys.executable, "-X", "utf8", ROOT / "tools/verify_game_compiler.py", "--preview", target],
                       cwd=ROOT, check=True)
    archive = DIST / f"{folder}.zip"
    with TemporaryDirectory(dir=DIST) as working:
        temporary = Path(working) / archive.name
        with zipfile.ZipFile(temporary, "x", zipfile.ZIP_DEFLATED) as bundle:
            for name, data in payload.items():
                entry = zipfile.ZipInfo(f"{folder}/{name}")
                bundle.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED)
        temporary.replace(archive)
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    print(f"Archive SHA-256: {digest}")


def verify_stage(args):
    preview = STAGING / "QudZhHarmonyPreview"
    commands = {
        "game-compiler": [ROOT / "tools/verify_game_compiler.py"],
        f"regression-{args.verify_stage}": [ROOT / "tests/verify_quest_preview.py", "--language", args.verify_stage],
    }
    if args.language_fixture:
        commands[f"regression-{args.verify_stage}"] += ["--language-fixture", args.language_fixture.resolve()]
    if args.archive_effect_inventory:
        commands[f"regression-{args.verify_stage}"] += ["--archive-effect-inventory", args.archive_effect_inventory.resolve()]
    if args.verify_stage == "both":
        commands["template-replay"] = [
            ROOT / "tools/verify_native_parameter_replay.py",
            "--merged-resources", args.merged_resources.resolve(),
            "--native-review", args.native_review.resolve(),
            "--fixed-audit", args.fixed_audit.resolve(),
        ]

    def run(name):
        log = STAGING / f"verify-{name}.log"
        started = perf_counter()
        with log.open("wb") as output:
            result = subprocess.run(
                [sys.executable, "-X", "utf8", *commands[name], "--preview", preview],
                cwd=ROOT, stdout=output, stderr=subprocess.STDOUT,
            )
        print(f"{name}: {'passed' if result.returncode == 0 else 'failed'} "
              f"in {perf_counter() - started:.1f}s ({log})")
        return result.returncode

    with ThreadPoolExecutor(max_workers=len(commands)) as pool:
        results = list(pool.map(run, commands))
    if any(results):
        raise SystemExit(1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--quest-release", type=Path,
                        help="Build a local Harmony preview from an archived, verified DLL release.")
    parser.add_argument("--fixed-audit", type=Path,
                        help="Include fixed and numeric notices from the workspace typed-calls JSONL.")
    parser.add_argument("--native-review", type=Path,
                        help="Include audited place names, mutation and character creation text from NativeTemplateReview.")
    parser.add_argument("--merged-resources", type=Path, default=ROOT.parent / "outputs/qud-zh-merged-2.0.212.32",
                        help="Verified merged resource directory used for native parameter templates.")
    parser.add_argument("--stage-only", action="store_true",
                        help="Build test files under local/workshop-stage without changing dist or writing a ZIP.")
    parser.add_argument("--verify-stage", choices=("zh", "both"),
                        help="Stage the Harmony preview with workspace defaults and verify it offline. "
                             "Both runs bilingual regression and template replay.")
    parser.add_argument("--language-fixture", type=Path,
                        help="Fingerprint-matched unmerged reference files for the build and comparative offline regression.")
    parser.add_argument("--archive-effect-inventory", type=Path,
                        help="Use a verified fixed effect table in --verify-stage regression.")
    args = parser.parse_args()
    if args.verify_stage:
        research = ROOT.parent / "LocalizationResearch/LocalizationResearch"
        args.stage_only = True
        args.quest_release = args.quest_release or (
            research / "TemplateGeneration/RightPanelPatch-2.0.212.32/final-chinese-mutation-loader-2.0.212.32")
        args.fixed_audit = args.fixed_audit or research / "HardcodedTextAudit/2.0.212.32/RightPanelLog/typed-calls.jsonl"
        args.native_review = args.native_review or research / "NativeTemplateReview/2.0.212.32"
    check_sources()
    if args.native_review and not args.fixed_audit:
        parser.error("--native-review requires --fixed-audit.")
    if args.quest_release is None:
        if args.fixed_audit:
            parser.error("--fixed-audit requires --quest-release.")
        package(FOLDER, {name: (MOD / name).read_bytes() for name in FILES}, stage_only=args.stage_only)
        return

    started = perf_counter()
    catalog, count = create_catalog(args.quest_release)
    source = (MOD / "QuestDisplayPatch.cs").read_bytes()
    catalog, dialogue_count = add_conversations(args.quest_release, catalog)
    if dialogue_count:
        source = b"\n".join((source, (MOD / "ConversationDisplayPatch.cs").read_bytes()))
        print(f"Selected {dialogue_count} stock conversation translations.")
    fixed_count = 0
    if args.fixed_audit:
        generated, catalog, fixed_count = fixed_catalog(args.quest_release, args.fixed_audit, catalog)
        numeric, catalog, numeric_count = numeric_catalog(args.quest_release, args.fixed_audit, catalog)
        catalog, place_count = add_places(args.quest_release, catalog, args.native_review)
        missile, catalog, missile_count = missile_catalog(args.quest_release, args.fixed_audit, catalog)
        narrative, catalog, narrative_count, actor_count, explicit_count, dual_and_release = narrative_catalog(
            args.quest_release, args.fixed_audit, catalog, args.native_review)
        source = b"\n".join((source, (MOD / "FixedNoticePatch.cs").read_bytes(),
                             (MOD / "ThreatNoticePatch.cs").read_bytes(),
                             (MOD / "NumericNoticePatch.cs").read_bytes(),
                             (MOD / "PlaceDisplayPatch.cs").read_bytes(),
                             (MOD / "LairNameDisplayPatch.cs").read_bytes(),
                             build_lair_name_pools(ROOT.parent / "CoQ_Data/StreamingAssets/Base", args.merged_resources),
                             (MOD / "LandmarkDirectionsArchivePatch.cs").read_bytes(),
                             (MOD / "CyberneticsTerminalDisplayPatch.cs").read_bytes(),
                             (MOD / "JournalNoteDisplayPatch.cs").read_bytes(),
                             (MOD / "JournalHistoryFinishArchivePatch.cs").read_bytes(),
                             (MOD / "MissileNoticePatch.cs").read_bytes(), (MOD / "NarrativeRoutePatch.cs").read_bytes(),
                             generated, numeric, missile, narrative))
        print(f"Selected {fixed_count} fixed-output candidates for stock IL verification.")
        print(f"Selected {numeric_count} numerical-output candidates for stock IL verification.")
        print(f"Selected {place_count} reviewed location and map-notice resources.")
        print(f"Selected {missile_count} missile-hit display points.")
        print(f"Selected {narrative_count} DidXToY display points.")
        print(f"Selected {actor_count} DidX display points.")
        print(f"Selected {explicit_count} explicit actor and target display points.")
        print(f"Selected {dual_and_release} two-object and latch-release display points.")

    native_payload = {}
    if args.native_review:
        catalog, variant_count = add_variant_names(args.quest_release, catalog)
        source = b"\n".join((source, (MOD / "MutationVariantPatch.cs").read_bytes()))
        stock_data = ROOT.parent / "CoQ_Data/StreamingAssets/Base"
        overlay, mutation_counts = mutation_catalog(args.native_review, stock_data, args.language_fixture)
        native_payload[MUTATION_XML] = overlay
        print(f"Mutation increment: {mutation_counts['description']} descriptions, "
              f"{mutation_counts['leveltext']} level templates, {mutation_counts['mutation']} entries, "
              f"{mutation_counts['category']} category label changes, {variant_count} variant display resources.")
        catalog, embark, choices, counts = chargen_catalog(args.quest_release, args.native_review, stock_data, catalog, args.language_fixture)
        source = b"\n".join((source, (MOD / "ChargenDisplayPatch.cs").read_bytes(), (MOD / "CharacterSheetPatch.cs").read_bytes(),
                             (MOD / "InspectionWoundArchivePatch.cs").read_bytes()))
        native_payload[EMBARK_XML] = embark
        print(f"Character creation increment: {choices} customization labels, 2 other strings, "
              + ", ".join(f"{count} {group} entries" for group, count in counts.items()) + ".")
        catalog, status_counts = ability_status_catalog(args.quest_release, catalog, stock_data)
        source = b"\n".join((source, (MOD / "AbilityStatusDisplayPatch.cs").read_bytes(),
                             (MOD / "ClassicAbilityDisplayPatch.cs").read_bytes(),
                             (MOD / "EffectDetailsDisplayPatch.cs").read_bytes()))
        print("Ability and status resources: "
              + ", ".join(f"{count} {group}" for group, count in status_counts.items()) + ".")
        effect_xml, static_effects, rich_effects = effect_template_catalog(args.quest_release, args.native_review, stock_data, args.language_fixture)
        native_payload[EFFECT_XML] = effect_xml
        print(f"Native effect details: {static_effects} fixed and {rich_effects} structured templates.")
        ability_xml, revised_abilities, restored_abilities = ability_template_catalog(args.quest_release, args.native_review, stock_data, args.language_fixture)
        native_payload[ABILITY_XML] = ability_xml
        source = b"\n".join((source, (MOD / "AbilityTemplateDisplayPatch.cs").read_bytes(),
                             (MOD / "ModernSkillStatsArchivePatch.cs").read_bytes()))
        print(f"Native abilities: {revised_abilities} reviewed descriptions and {restored_abilities} restored fixed descriptions.")
        if (args.quest_release / "skills-verification.json").is_file():
            native_payload[SKILL_XML], skill_count = reviewed_skill_overlay(args.quest_release, args.merged_resources)
            print(f"Native skill descriptions: {skill_count} reviewed rows.")
        catalog, warning_rules, warnings, self_targets = ability_lifecycle_catalog(
            args.quest_release, args.native_review, catalog, args.language_fixture)
        source = b"\n".join((source, (MOD / "AbilityLifecyclePatch.cs").read_bytes(),
                             (MOD / "JumpAbilityDisplayPatch.cs").read_bytes(), warning_rules))
        print(f"Ability warnings: {warnings} fixed display sites and {self_targets} self-target prompts.")
        catalog, native_sites, native_templates = native_template_catalog(
            args.merged_resources, args.quest_release, args.fixed_audit, args.native_review, catalog)
        source = b"\n".join((source, (MOD / "NativeTemplatePatch.cs").read_bytes(),
                             (MOD / "NativeParameterReplacers.cs").read_bytes(),
                             (MOD / "DescriptionDisplayPatch.cs").read_bytes(),
                             (MOD / "TextBlockWrapPatch.cs").read_bytes(),
                             (MOD / "ArchiveNameProjectionPatch.cs").read_bytes(),
                             (MOD / "ArchiveStockItemNameProjectionPatch.cs").read_bytes(),
                             (MOD / "DescriptionWithArchivePatch.cs").read_bytes(),
                             (MOD / "GameObjectUnitArchivePatch.cs").read_bytes(),
                             (MOD / "UnitDetailArchiveDisplayPatch.cs").read_bytes(),
                             (MOD / "ArchiveRequirementDisplayPatch.cs").read_bytes(),
                             (MOD / "GolemRuleLineArchivePatch.cs").read_bytes(),
                             (MOD / "CodaShrineNameArchivePatch.cs").read_bytes(),
                             (MOD / "InvestigationRitualArchivePatch.cs").read_bytes(),
                             (MOD / "PartStatAndTargetArchivePatch.cs").read_bytes(),
                             (MOD / "CreaturePartArchivePatch.cs").read_bytes(),
                             (MOD / "MutationAndDateArchivePatch.cs").read_bytes(),
                             (MOD / "NativeAddressDateArchivePatch.cs").read_bytes(),
                             (MOD / "NativeDescriptionDirectionArchivePatch.cs").read_bytes(),
                             (MOD / "NativeTextFilterArchivePatch.cs").read_bytes(),
                             (MOD / "NativeKeyAndNumberArchivePatch.cs").read_bytes(),
                             (MOD / "SkillDisplayNameArchivePatch.cs").read_bytes(),
                             (MOD / "EquipmentCommandArchivePatch.cs").read_bytes(),
                             (MOD / "EnergyCostAndTonicArchivePatch.cs").read_bytes(),
                             (MOD / "CooldownRulesArchivePatch.cs").read_bytes(),
                             (MOD / "EaterUrnArchiveDisplayPatch.cs").read_bytes(),
                             (MOD / "UpstreamLookupReplacers.cs").read_bytes(),
                             (MOD / "GrammarArchiveDisplayPatch.cs").read_bytes(),
                             (MOD / "RecipeNamePatch.cs").read_bytes(),
                             (MOD / "SpiceDrawPatch.cs").read_bytes(),
                             (MOD / "HistoricJournalPatch.cs").read_bytes(),
                             (MOD / "VillageGospelArchivePatch.cs").read_bytes(),
                             (MOD / "JournalSortArchivePatch.cs").read_bytes(),
                             (MOD / "PsychicGlimmerPatch.cs").read_bytes(),
                             (MOD / "ArchiveJournalDisplayPatch.cs").read_bytes(),
                             (MOD / "ProselytizedArchivePatch.cs").read_bytes(),
                             (MOD / "RebukeJournalDisplayPatch.cs").read_bytes(),
                             (MOD / "FarmNamePatch.cs").read_bytes(),
                             (MOD / "MoveConfirmationPatch.cs").read_bytes()))
        print(f"Native parameter templates: {native_templates} resources across {native_sites} display sites.")
        catalog, upstream_sites, upstream_templates = upstream_lookup_catalog(
            catalog, args.merged_resources, args.quest_release, args.fixed_audit)
        native_payload[SPICE_OUTPUT] = spice_payload(args.merged_resources)
        print(f"Upstream string lookups: {upstream_templates} resources across {upstream_sites} display sites.")
        catalog, secret_labels = map_secret_catalog(catalog, args.merged_resources, args.quest_release, args.fixed_audit)
        catalog = add_visit_records(catalog, args.merged_resources)
        catalog = add_terminal_displays(catalog, args.merged_resources)
        catalog = add_cybernetics_displays(catalog, args.merged_resources)
        catalog = add_legacy_pronouns(catalog, args.merged_resources)
        catalog = add_character_sheet(catalog, args.merged_resources)
        catalog = add_mutation_workflow(catalog, args.merged_resources)
        catalog, player_turn_labels = add_player_turn(catalog, args.merged_resources)
        catalog = add_classic_interface(catalog, args.merged_resources)
        catalog, loading_labels = add_loading_labels(catalog, args.merged_resources)
        source = b"\n".join((source, (MOD / "MutationWorkflowPatch.cs").read_bytes(),
                             (MOD / "PlayerTurnDisplayPatch.cs").read_bytes(), player_turn_labels,
                             (MOD / "ClassicInterfacePatch.cs").read_bytes(), (MOD / "OptionsDisplayPatch.cs").read_bytes(),
                             (MOD / "BelongingsDisplayPatch.cs").read_bytes(), (MOD / "StartupDisplayPatch.cs").read_bytes(), loading_labels))
        source = b"\n".join((source, (MOD / "InventoryOptionsPromptPatch.cs").read_bytes()))
        print(f"Map secret labels: {secret_labels} reviewed resources.")
        spice_rules, catalog = chronicle_spice_catalog(
            args.quest_release, args.fixed_audit, catalog, native_payload[SPICE_OUTPUT])
        source = b"\n".join((source, (MOD / "ChronicleSpicePatch.cs").read_bytes(), (MOD / "AnnalItemNamePatch.cs").read_bytes(),
                              (MOD / "ItemNamingDisplayPatch.cs").read_bytes(),
                              build_item_naming_colors(stock_data), spice_rules))
        catalog, effect_panel_rules = status_notice_catalog(catalog, args.merged_resources, args.quest_release, args.fixed_audit)
        catalog = journal_note_catalog(catalog, args.merged_resources)
        catalog = liquid_notice_catalog(catalog, args.merged_resources)
        catalog = reward_and_speech_catalog(catalog, args.merged_resources)
        catalog = village_coda_catalog(catalog, args.merged_resources)
        catalog = end_game_catalog(catalog, args.merged_resources, stock_data)
        catalog = creature_notice_catalog(catalog, args.merged_resources)
        catalog = remaining_notice_catalog(catalog, args.merged_resources, stock_data)
        native_payload["Naming.QudZhHeroTitles.zh.xml"] = hero_naming_overlay(stock_data)
        catalog = damage_death_catalog(catalog, args.merged_resources)
        catalog = add_enclosure(catalog, args.merged_resources)
        catalog = add_movement_notices(catalog, args.merged_resources)
        catalog = special_death_catalog(catalog, args.merged_resources)
        native_payload[DAMAGE_TYPES_XML] = damage_message_overlay(args.merged_resources, stock_data)
        native_payload[MANUAL_XML] = manual_overlay(args.merged_resources, stock_data)
        catalog = add_reviewed_descriptions(catalog, args.merged_resources)
        catalog, native_payload[SPICE_OUTPUT] = cookbook_catalog(
            catalog, native_payload[SPICE_OUTPUT], args.merged_resources, stock_data)
        source = b"\n".join((source, (MOD / "StatusNoticeReplacers.cs").read_bytes(),
                             effect_panel_rules,
                             (MOD / "StatusFeedbackPatch.cs").read_bytes(),
                             (MOD / "EnclosureDisplayPatch.cs").read_bytes(),
                             (MOD / "CombatNoticePatch.cs").read_bytes(),
                             (MOD / "MeleeNoticePatch.cs").read_bytes(),
                             (MOD / "DeploymentNamePatch.cs").read_bytes(),
                             (MOD / "WorldgenArchiveDisplayPatch.cs").read_bytes(),
                             (MOD / "FoodAndMenuDisplayPatch.cs").read_bytes(),
                             (MOD / "LiquidNoticePatch.cs").read_bytes(),
                             (MOD / "RewardAndSpeechPatch.cs").read_bytes(),
                             (MOD / "RepairDisplayPatch.cs").read_bytes(),
                             (MOD / "DisassemblyEntryPatch.cs").read_bytes(),
                             (MOD / "TradeServiceDisplayPatch.cs").read_bytes(),
                             (MOD / "PsycheRewardPatch.cs").read_bytes(),
                             (MOD / "VillageCodaDisplayPatch.cs").read_bytes(),
                             (MOD / "EndGameDisplayPatch.cs").read_bytes(),
                             (MOD / "CreatureNoticePatch.cs").read_bytes(),
                             (MOD / "SecretAndReplicaPatch.cs").read_bytes(),
                             (MOD / "SpeechAccessibilityArchivePatch.cs").read_bytes(),
                             (MOD / "ConsumedDeathPatch.cs").read_bytes(),
                             (MOD / "DamageDeathPatch.cs").read_bytes(),
                             (MOD / "SpecialDeathPatch.cs").read_bytes(),
                             (MOD / "CampfireIngredientPatch.cs").read_bytes(),
                             (MOD / "MarkovTitlePatch.cs").read_bytes(),
                             (MOD / "MarkovBookDisplayPatch.cs").read_bytes(),
                             (MOD / "MarkovPageRenderArchivePatch.cs").read_bytes(),
                             (MOD / "ChineseBookLayout.cs").read_bytes()))
    manifest = json.loads((MOD / "manifest.json").read_text(encoding="utf-8"))
    manifest.pop("PreviewImage")
    bundled = {}
    if args.native_review:
        merged_xml, _ = load_bundle(args.merged_resources)
        if "Quests.xml" in merged_xml:
            merged_xml["Quests.xml"] = preserve_quest_configuration(merged_xml["Quests.xml"], stock_data / "Quests.xml")
            source = b"\n".join((source, (MOD / "QuestOptionalSaveRepair.cs").read_bytes()))
        bundled = {f"QudZhBase.{name}": overlay_xml(data, harmony_preview=True) for name, data in merged_xml.items()}
    else:
        manifest["LoadAfter"] = ["sebastianwei_qudcn"]
    coverage = "任务日志、完成及经验提示"
    if dialogue_count:
        coverage += "、剧情对话"
    if fixed_count:
        coverage += "、固定与数值提示、射击中断及命中、地点及日志"
    if native_payload:
        coverage += "、变异说明及选择、角色创建、能力与状态"
    requirement = "自带简体中文资源。请启用脚本模组。" if bundled else "需要启用脚本模组及提供 zh 的语言包。"
    manifest.update(ID="hallelujahjeff_qud_zh_harmony_preview", Version="0.262.2",
                    Title="卡德洞窟简体中文 Harmony 预览",
                    Description=f"2.0.212.32 本地测试。汉化{coverage}。{requirement}")
    package("QudZhHarmonyPreview", {
        "manifest.json": (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8"),
        "QuestDisplayPatch.cs": source,
        "Strings.Quests.zh.xml": catalog,
        **bundled,
        **native_payload,
    }, optional_outputs=(MUTATION_XML, EMBARK_XML, EFFECT_XML, ABILITY_XML, SPICE_OUTPUT, DAMAGE_TYPES_XML, MANUAL_XML,
                         "Naming.QudZhHeroTitles.zh.xml"),
            stage_only=args.stage_only)
    print(f"Selected {count} quest display translations from the verified release.")
    if args.verify_stage:
        print(f"Build and stage: {perf_counter() - started:.1f}s")
        try:
            verify_stage(args)
        finally:
            print(f"Build, stage and verification: {perf_counter() - started:.1f}s")


if __name__ == "__main__":
    main()
