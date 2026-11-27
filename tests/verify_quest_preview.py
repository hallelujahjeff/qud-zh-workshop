"""Run the Harmony quest preview against the workspace's original game DLL in Unity Mono."""

import argparse
from concurrent.futures import ThreadPoolExecutor
import ctypes
import csv
import hashlib
import json
from pathlib import Path
import subprocess
import sys
from time import perf_counter


ROOT = Path(__file__).resolve().parents[1]
PROBE = ROOT / "tests" / "QuestPreviewProbe.cs"
PLACE_PROBE = PROBE.with_name("PlaceProbe.cs")
MISSILE_PROBE = PROBE.with_name("MissileProbe.cs")
MUTATION_PROBE = PROBE.with_name("MutationProbe.cs")
VARIANT_PROBE = PROBE.with_name("MutationVariantProbe.cs")
CHARGEN_PROBE = PROBE.with_name("ChargenProbe.cs")
ABILITY_STATUS_PROBE = PROBE.with_name("AbilityStatusProbe.cs")
COMPLEX_STATUS_PROBE = PROBE.with_name("ComplexStatusProbe.cs")
ABILITY_TEMPLATE_PROBE = PROBE.with_name("AbilityTemplateProbe.cs")
ABILITY_LIFECYCLE_PROBE = PROBE.with_name("AbilityLifecycleProbe.cs")
JUMP_ABILITY_PROBE = PROBE.with_name("JumpAbilityProbe.cs")
NARRATIVE_PROBE = PROBE.with_name("NarrativeProbe.cs")
RECIPE_PROBE = PROBE.with_name("RecipeProbe.cs")
CHRONICLE_SPICE_PROBE = PROBE.with_name("ChronicleSpiceProbe.cs")
FARM_NAMES_PROBE = PROBE.with_name("FarmNamesProbe.cs")
STATUS_NOTICE_PROBE = PROBE.with_name("StatusNoticeProbe.cs")
MOVEMENT_ARCHIVE_PROBE = PROBE.with_name("MovementArchiveParityProbe.cs")
MOVEMENT_ROUTE_ARCHIVE_PROBE = PROBE.with_name("MovementRouteArchiveProbe.cs")
SETTLEMENT_SHRINE_ARCHIVE_PROBE = PROBE.with_name("SettlementShrineArchiveProbe.cs")
PROSELYTIZED_ARCHIVE_PROBE = PROBE.with_name("ProselytizedArchiveProbe.cs")
SPEECH_ACCESSIBILITY_ARCHIVE_PROBE = PROBE.with_name("SpeechAccessibilityArchiveProbe.cs")
DISGUISE_ARCHIVE_PROBE = PROBE.with_name("DisguiseArchiveProbe.cs")
HISTORIC_COMPATIBILITY_ARCHIVE_PROBE = PROBE.with_name("HistoricCompatibilityArchiveProbe.cs")
MODERN_MENU_ARCHIVE_PROBE = PROBE.with_name("ModernMenuArchiveProbe.cs")
MODERN_SKILL_STATS_ARCHIVE_PROBE = PROBE.with_name("ModernSkillStatsArchiveProbe.cs")
GRAMMAR_ARCHIVE_DISPLAY_PROBE = PROBE.with_name("GrammarArchiveDisplayProbe.cs")
ARCHIVE_NAME_PROJECTION_PROBE = PROBE.with_name("ArchiveNameProjectionProbe.cs")
DESCRIPTION_WITH_ARCHIVE_PROBE = PROBE.with_name("DescriptionWithArchiveProbe.cs")
GAME_OBJECT_UNIT_ARCHIVE_PROBE = PROBE.with_name("GameObjectUnitArchiveProbe.cs")
UNIT_DETAIL_ARCHIVE_PROBE = PROBE.with_name("UnitDetailArchiveDisplayProbe.cs")
ARCHIVE_REQUIREMENT_DISPLAY_PROBE = PROBE.with_name("ArchiveRequirementDisplayProbe.cs")
GOLEM_RULE_LINE_ARCHIVE_PROBE = PROBE.with_name("GolemRuleLineArchiveProbe.cs")
CODA_SHRINE_NAME_ARCHIVE_PROBE = PROBE.with_name("CodaShrineNameArchiveProbe.cs")
INVESTIGATION_RITUAL_ARCHIVE_PROBE = PROBE.with_name("InvestigationRitualArchiveProbe.cs")
PART_STAT_AND_TARGET_ARCHIVE_PROBE = PROBE.with_name("PartStatAndTargetArchiveProbe.cs")
COOLDOWN_AND_URN_ARCHIVE_PROBE = PROBE.with_name("CooldownAndUrnArchiveProbe.cs")
ARCHIVE_RELEASE_NOTICE_PROBE = PROBE.with_name("ArchiveReleaseNoticeProbe.cs")
EQUIPMENT_COMMAND_ARCHIVE_PROBE = PROBE.with_name("EquipmentCommandArchiveProbe.cs")
MUTATION_AND_DATE_ARCHIVE_PROBE = PROBE.with_name("MutationAndDateArchiveProbe.cs")
NATIVE_ADDRESS_DATE_ARCHIVE_PROBE = PROBE.with_name("NativeAddressDateArchiveProbe.cs")
NATIVE_DESCRIPTION_DIRECTION_ARCHIVE_PROBE = PROBE.with_name("NativeDescriptionDirectionArchiveProbe.cs")
NATIVE_KEY_NUMBER_ARCHIVE_PROBE = PROBE.with_name("NativeKeyAndNumberArchiveProbe.cs")
NATIVE_FROG_VOICE_ARCHIVE_PROBE = PROBE.with_name("NativeFrogVoiceArchiveProbe.cs")
JOURNAL_HISTORY_FINISH_ARCHIVE_PROBE = PROBE.with_name("JournalHistoryFinishArchiveProbe.cs")
PLAYER_MURAL_ARCHIVE_PROBE = PROBE.with_name("WorldMapArchiveProbe.cs")
WORLDGEN_ARCHIVE_PROBE = PROBE.with_name("WorldgenArchiveProbe.cs")
ARCHIVE_STOCK_ITEM_NAME_PROJECTION_PROBE = PROBE.with_name("ArchiveStockItemNameProjectionProbe.cs")
ARCHIVE_FIXED_LITERAL_PROBE = PROBE.with_name("ArchiveFixedLiteralProbe.cs")
CAMPFIRE_INGREDIENT_PROBE = PROBE.with_name("CampfireIngredientProbe.cs")
REPUTATION_REASON_PROBE = PROBE.with_name("ReputationReasonProbe.cs")
COOKBOOK_TITLE_PROBE = PROBE.with_name("CookbookTitleProbe.cs")
MARKOV_BOOK_PROBE = PROBE.with_name("MarkovBookProbe.cs")
MARKOV_PAGE_RENDER_ARCHIVE_PROBE = PROBE.with_name("MarkovPageRenderArchiveProbe.cs")
JOURNAL_NOTES_PROBE = PROBE.with_name("JournalNotesProbe.cs")
LIQUID_NOTICES_PROBE = PROBE.with_name("LiquidNoticeProbe.cs")
REWARD_SPEECH_PROBE = PROBE.with_name("RewardAndSpeechProbe.cs")
VILLAGE_CODA_PROBE = PROBE.with_name("VillageCodaProbe.cs")
ENDING_PROBE = PROBE.with_name("EndingProbe.cs")
CREATURE_NOTICE_PROBE = PROBE.with_name("CreatureNoticeProbe.cs")
REMAINING_NOTICE_PROBE = PROBE.with_name("RemainingNoticeProbe.cs")
DAMAGE_DEATH_PROBE = PROBE.with_name("DamageDeathProbe.cs")
INITIAL_DEATH_JOURNAL_PROBE = PROBE.with_name("InitialDeathJournalProbe.cs")
SPECIAL_DEATH_PROBE = PROBE.with_name("SpecialDeathProbe.cs")
REVIEWED_DESCRIPTION_PROBE = PROBE.with_name("ReviewedDescriptionProbe.cs")
RECOILER_PROBE = PROBE.with_name("RecoilerProbe.cs")
MELEE_PROBE = PROBE.with_name("MeleeNoticeProbe.cs")
MELEE_GUARD_PROBE = PROBE.with_name("MeleeGuardProbe.cs")
STATUS_FEEDBACK_PROBE = PROBE.with_name("StatusFeedbackProbe.cs")
REPAIR_PROBE = PROBE.with_name("RepairProbe.cs")
TINKERING_PROBE = PROBE.with_name("TinkeringProbe.cs")
VENDOR_TRADE_PROBE = PROBE.with_name("VendorTradeProbe.cs")
EXECUTABLE = ROOT / "local" / "QuestPreviewProbe.exe"
PREVIEW = ROOT / "dist" / "QudZhHarmonyPreview"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=ROOT.parent,
                        help="Caves of Qud directory with the existing LocalizationResearch verifier.")
    parser.add_argument("--preview", type=Path, default=PREVIEW, help="Directory with the generated preview files.")
    parser.add_argument("--language-fixture", type=Path,
                        help="Older unmerged language files used by the comparison tests.")
    parser.add_argument("--archive-effect-inventory", type=Path,
                        help="Exercise the verified archive DLL's fixed effect title dispatch table.")
    parser.add_argument("--language", choices=("both", "zh", "en"), default="both",
                        help="Run both languages, or focus on one while iterating.")
    parser.add_argument("--culture", choices=("zh", "en"), help=argparse.SUPPRESS)
    parser.add_argument("--archive-mutation-baseline", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args()
    game = args.game.resolve()
    tools = game / "LocalizationResearch/LocalizationResearch/TemplateGeneration/TemplatePatch-2.0.212.32"
    sys.path.insert(0, str(tools))
    import build_patch as build
    from verify_runtime import native_run

    stock = build.STOCK_BACKUP
    stock_hash = json.loads(build.PLAN_PATH.read_text(encoding="utf-8-sig"))["assembly_sha256"]
    if build.digest(stock) != stock_hash:
        raise ValueError("The original verification assembly failed its stock SHA-256 comparison.")
    preview = args.preview.resolve()
    catalog = preview / "Strings.Quests.zh.xml"
    source = preview / "QuestDisplayPatch.cs"
    if not catalog.is_file() or not source.is_file():
        parser.error("Build a quest preview with --quest-release and pass its output directory as --preview.")
    effect_fixture = None
    fixed_literal_fixture = None
    mutation_level_fixture = None
    if args.archive_effect_inventory:
        inventory = args.archive_effect_inventory.resolve()
        receipt = json.loads((inventory / "inventory.json").read_text(encoding="utf-8-sig"))
        table = inventory / "归档效果标题固定分支.csv"
        binary_diff = inventory / "DLL代码变更清单.csv"
        for checked, key in ((table, "effect_display_literals_sha256"), (binary_diff, "inventory_sha256")):
            if receipt.get(key) != hashlib.sha256(checked.read_bytes()).hexdigest():
                raise ValueError(f"The archived effect inventory does not match its receipt: {checked}")
        if receipt["stock_sha256"] != stock_hash:
            raise ValueError("The archived effect inventory targets another original assembly.")
        with binary_diff.open(encoding="utf-8-sig", newline="") as stream:
            differences = list(csv.DictReader(stream))
        helpers = [row for row in differences if row["kind"] == "method" and row["change"] == "added"
                   and "Effect::QudL10nLocalizeDisplayText(" in row["signature"]]
        with table.open(encoding="utf-8-sig", newline="") as stream:
            rows = list(csv.DictReader(stream))
        if (len(helpers) != 1 or not rows or len({row["offset"] for row in rows}) != len(rows)
                or any(row["archive_body_sha256"] != helpers[0]["patched_body_sha256"]
                       or row["archive_method"] + "!0" != helpers[0]["signature"] for row in rows)):
            raise ValueError("The fixed effect entries do not resolve to the verified archived helper.")
        effect_fixture = EXECUTABLE.with_name("archived-effect-title-fixture.json")
        if receipt.get("literal_insertions_sha256"):
            sites_path = inventory / "归档固定查表原始调用.csv"
            if receipt["literal_insertions_sha256"] != build.digest(sites_path):
                raise ValueError("The fixed-literal table does not match the verified archive inventory.")
            fixed_literal_fixture = effect_fixture.with_name("archived-fixed-literal-fixture.json")
            if not args.culture:
                with sites_path.open(encoding="utf-8-sig", newline="") as stream:
                    sites = list(csv.DictReader(stream))
                stock_bodies = {row["stock_token"]: row["stock_body_sha256"]
                                for row in differences if row["kind"] == "method" and row["change"] == "body"}
                if (len({(row["stock_token"], row["stock_offset"]) for row in sites}) != len(sites)
                        or any(stock_bodies.get(row["stock_token"]) != row["stock_body_sha256"] for row in sites)):
                    raise ValueError("The fixed-literal sites do not match the original method bodies.")
                fixed_literal_fixture.parent.mkdir(exist_ok=True)
                fixed_literal_fixture.write_text(json.dumps(sites, ensure_ascii=False), encoding="utf-8")
        if "method_operands_sha256" in receipt and any(row.get("mutation_lookup_scope") for row in differences):
            mutation_level_fixture = effect_fixture.with_name("archived-mutation-text-fixture.json")
            archived_dll = tools.parent / "RightPanelPatch-2.0.212.32" / receipt["release"] / "Assembly-CSharp.dll"
            archive_xml = game / "LocalizationResearch/LocalizationResearch/NativeTemplateReview/2.0.212.32/Strings.NativeTemplateReview.zh.xml"
            operands = inventory / "方法IL调用与文本差异.csv"
            if receipt["method_operands_sha256"] != build.digest(operands) or ((not args.culture or args.archive_mutation_baseline)
                    and receipt["patch_sha256"] != build.digest(archived_dll)):
                raise ValueError("The mutation replay does not match the verified archived DLL and operand table.")
            if not args.culture:
                with operands.open(encoding="utf-8-sig", newline="") as stream:
                    levels = [row for row in csv.DictReader(stream) if row["kind"] == "adjacent-literals"
                              and row["first"].startswith("QudNativeReview Mutation ")
                              and row["first"].endswith((" LevelText", " Description"))
                              and (row["stock_count"], row["archive_count"]) == ("0", "1")]
                mutation_level_fixture.parent.mkdir(exist_ok=True)
                mutation_level_fixture.write_text(json.dumps(levels, ensure_ascii=False), encoding="utf-8")
        if not args.culture:
            effect_fixture.parent.mkdir(exist_ok=True)
            effect_fixture.write_text(json.dumps(rows, ensure_ascii=False), encoding="utf-8")
            mutation_fixture = effect_fixture.with_name("archived-mutation-fixed-fixture.json")
            mutations = [row for row in differences if row.get("mutation_lookup_scope")]
            mutation_fixture.write_text(json.dumps(mutations, ensure_ascii=False), encoding="utf-8")
    if args.culture:
        # The interception captures popup text before its UI logic runs.
        # Unity normally supplies this constructor call when initializing Popup's console buffer.
        curve = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)
        marker = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint16, ctypes.c_uint32)
        if args.archive_mutation_baseline:
            if mutation_level_fixture is None:
                parser.error("An archive operand table is required for the mutation baseline.")
            return native_run(EXECUTABLE, ["archive-mutation-baseline", args.culture, archive_xml, mutation_level_fixture,
                                           preview / "QudZhBase.Strings.zh.xml"],
                              stage=archived_dll.parent, internal_calls={
                "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility::CreateMarker_Injected":
                    marker(lambda name, category, flags: None),
            })
        audit = EXECUTABLE.with_name(f"harmony-fixed-{args.culture}.csv")
        numeric_audit = EXECUTABLE.with_name(f"harmony-numeric-{args.culture}.csv")
        targets = EXECUTABLE.with_name(f"harmony-targets-{args.culture}.tsv")
        missile_audit = EXECUTABLE.with_name(f"harmony-missile-{args.culture}.csv")
        game_data = game / "CoQ_Data/StreamingAssets/Base"
        language_pack = args.language_fixture or game.parent.parent / "workshop/content/333640/3826962344"
        mutation_audit = EXECUTABLE.with_name(f"harmony-mutation-{args.culture}.csv")
        variant_audit = EXECUTABLE.with_name(f"harmony-variants-{args.culture}.csv")
        chargen_audit = EXECUTABLE.with_name(f"harmony-chargen-{args.culture}.csv")
        status_audit = EXECUTABLE.with_name(f"harmony-ability-status-{args.culture}.csv")
        complex_status_audit = EXECUTABLE.with_name(f"harmony-complex-status-{args.culture}.csv")
        ability_template_audit = EXECUTABLE.with_name(f"harmony-ability-templates-{args.culture}.csv")
        return native_run(EXECUTABLE, [
            args.culture, catalog, audit, numeric_audit, game_data, targets, missile_audit, language_pack,
            mutation_audit, variant_audit, chargen_audit, status_audit, complex_status_audit, ability_template_audit,
            *([effect_fixture] if effect_fixture else []),
            *([fixed_literal_fixture] if fixed_literal_fixture else []),
        ],
                          stage=stock.parent, internal_calls={
            "UnityEngine.AnimationCurve::Internal_Create_Injected": curve(lambda keyframes: None),
            "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility::CreateMarker_Injected":
                marker(lambda name, category, flags: None),
        })

    EXECUTABLE.parent.mkdir(exist_ok=True)
    references = [stock, *(file for file in sorted(build.MANAGED.glob("*.dll")) if file.name != stock.name)]
    started = perf_counter()
    build.run([build.DOTNET, build.CSC, "/nologo", "/nostdlib+", "/utf8output", f"/out:{EXECUTABLE}",
               *(f"/reference:{file}" for file in references), source, PROBE, PLACE_PROBE, MISSILE_PROBE,
               MUTATION_PROBE, VARIANT_PROBE, CHARGEN_PROBE, ABILITY_STATUS_PROBE, COMPLEX_STATUS_PROBE,
               ABILITY_TEMPLATE_PROBE, ABILITY_LIFECYCLE_PROBE, JUMP_ABILITY_PROBE, NARRATIVE_PROBE, RECIPE_PROBE, CHRONICLE_SPICE_PROBE,
               FARM_NAMES_PROBE, STATUS_NOTICE_PROBE, CAMPFIRE_INGREDIENT_PROBE, REPUTATION_REASON_PROBE, COOKBOOK_TITLE_PROBE,
               MOVEMENT_ARCHIVE_PROBE, MOVEMENT_ROUTE_ARCHIVE_PROBE, SETTLEMENT_SHRINE_ARCHIVE_PROBE,
               WORLDGEN_ARCHIVE_PROBE, ARCHIVE_STOCK_ITEM_NAME_PROJECTION_PROBE, PLAYER_MURAL_ARCHIVE_PROBE,
               PROSELYTIZED_ARCHIVE_PROBE, ARCHIVE_FIXED_LITERAL_PROBE,
               SPEECH_ACCESSIBILITY_ARCHIVE_PROBE, DISGUISE_ARCHIVE_PROBE, HISTORIC_COMPATIBILITY_ARCHIVE_PROBE,
               MODERN_MENU_ARCHIVE_PROBE, MODERN_SKILL_STATS_ARCHIVE_PROBE, GRAMMAR_ARCHIVE_DISPLAY_PROBE,
               ARCHIVE_NAME_PROJECTION_PROBE, DESCRIPTION_WITH_ARCHIVE_PROBE, GAME_OBJECT_UNIT_ARCHIVE_PROBE,
               UNIT_DETAIL_ARCHIVE_PROBE, ARCHIVE_REQUIREMENT_DISPLAY_PROBE, GOLEM_RULE_LINE_ARCHIVE_PROBE,
               CODA_SHRINE_NAME_ARCHIVE_PROBE, INVESTIGATION_RITUAL_ARCHIVE_PROBE, PART_STAT_AND_TARGET_ARCHIVE_PROBE,
               COOLDOWN_AND_URN_ARCHIVE_PROBE, ARCHIVE_RELEASE_NOTICE_PROBE, EQUIPMENT_COMMAND_ARCHIVE_PROBE, MUTATION_AND_DATE_ARCHIVE_PROBE,
               NATIVE_ADDRESS_DATE_ARCHIVE_PROBE, NATIVE_DESCRIPTION_DIRECTION_ARCHIVE_PROBE, NATIVE_KEY_NUMBER_ARCHIVE_PROBE,
               NATIVE_FROG_VOICE_ARCHIVE_PROBE, MARKOV_PAGE_RENDER_ARCHIVE_PROBE, JOURNAL_HISTORY_FINISH_ARCHIVE_PROBE,
               MARKOV_BOOK_PROBE, JOURNAL_NOTES_PROBE, LIQUID_NOTICES_PROBE, REWARD_SPEECH_PROBE, VILLAGE_CODA_PROBE,
               ENDING_PROBE, CREATURE_NOTICE_PROBE, REMAINING_NOTICE_PROBE, DAMAGE_DEATH_PROBE, SPECIAL_DEATH_PROBE,
               INITIAL_DEATH_JOURNAL_PROBE,
               REVIEWED_DESCRIPTION_PROBE, RECOILER_PROBE, MELEE_PROBE, MELEE_GUARD_PROBE, STATUS_FEEDBACK_PROBE, REPAIR_PROBE,
               TINKERING_PROBE, VENDOR_TRADE_PROBE])
    print(f"Compile offline probe: {perf_counter() - started:.1f}s", flush=True)
    # Each culture uses its own Mono process, audit paths, and local history directory.
    languages = ("zh", "en") if args.language == "both" else (args.language,)

    def run_culture(language):
        started = perf_counter()
        fixture = [] if args.language_fixture is None else ["--language-fixture", str(args.language_fixture.resolve())]
        if args.archive_effect_inventory:
            fixture += ["--archive-effect-inventory", str(args.archive_effect_inventory.resolve())]
        command = [sys.executable, __file__, "--game", str(game), "--preview", str(preview), "--culture", language, *fixture]
        if mutation_level_fixture is not None:
            baseline = subprocess.run([*command, "--archive-mutation-baseline"], stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            if baseline.returncode:
                return baseline, perf_counter() - started
        result = subprocess.run(
            command,
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        )
        if mutation_level_fixture is not None:
            result.stdout = baseline.stdout + result.stdout
        return result, perf_counter() - started

    with ThreadPoolExecutor(max_workers=len(languages)) as pool:
        results = list(pool.map(run_culture, languages))
    for language, (result, elapsed) in zip(languages, results):
        sys.stdout.buffer.write(result.stdout)
        sys.stdout.buffer.flush()
        print(f"Run offline {language} probe: {elapsed:.1f}s", flush=True)
    for language, (result, _) in zip(languages, results):
        result.check_returncode()
        if mutation_level_fixture is not None:
            directory = mutation_level_fixture.parent
            for field in ("level", "description", "details"):
                archive, harmony = [list(map(json.loads, (directory / f"{host}-mutation-{field}-{language}.jsonl")
                                             .read_text(encoding="utf-8-sig").splitlines())) for host in ("archive", "harmony")]
                if not archive or len(archive) != len(harmony):
                    raise ValueError(f"Missing mutation {field} cases for {language}.")
                for old, new in zip(archive, harmony):
                    if old != new:
                        raise ValueError(f"Archive and Harmony mutation {field} outputs differ for {language}: {old} / {new}.")
                print(f"Archive and Harmony mutation {field} output matched for all {len(archive)} {language} scenarios.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
