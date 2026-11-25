"""Run the Harmony quest preview against the workspace's original game DLL in Unity Mono."""

import argparse
from concurrent.futures import ThreadPoolExecutor
import ctypes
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
NARRATIVE_PROBE = PROBE.with_name("NarrativeProbe.cs")
RECIPE_PROBE = PROBE.with_name("RecipeProbe.cs")
CHRONICLE_SPICE_PROBE = PROBE.with_name("ChronicleSpiceProbe.cs")
FARM_NAMES_PROBE = PROBE.with_name("FarmNamesProbe.cs")
STATUS_NOTICE_PROBE = PROBE.with_name("StatusNoticeProbe.cs")
CAMPFIRE_INGREDIENT_PROBE = PROBE.with_name("CampfireIngredientProbe.cs")
COOKBOOK_TITLE_PROBE = PROBE.with_name("CookbookTitleProbe.cs")
MARKOV_BOOK_PROBE = PROBE.with_name("MarkovBookProbe.cs")
JOURNAL_NOTES_PROBE = PROBE.with_name("JournalNotesProbe.cs")
LIQUID_NOTICES_PROBE = PROBE.with_name("LiquidNoticeProbe.cs")
REWARD_SPEECH_PROBE = PROBE.with_name("RewardAndSpeechProbe.cs")
VILLAGE_CODA_PROBE = PROBE.with_name("VillageCodaProbe.cs")
ENDING_PROBE = PROBE.with_name("EndingProbe.cs")
CREATURE_NOTICE_PROBE = PROBE.with_name("CreatureNoticeProbe.cs")
REMAINING_NOTICE_PROBE = PROBE.with_name("RemainingNoticeProbe.cs")
DAMAGE_DEATH_PROBE = PROBE.with_name("DamageDeathProbe.cs")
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
    parser.add_argument("--language", choices=("both", "zh", "en"), default="both",
                        help="Run both languages, or focus on one while iterating.")
    parser.add_argument("--culture", choices=("zh", "en"), help=argparse.SUPPRESS)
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
    if args.culture:
        # The interception captures popup text before its UI logic runs.
        # Unity normally supplies this constructor call when initializing Popup's console buffer.
        curve = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)
        marker = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint16, ctypes.c_uint32)
        audit = EXECUTABLE.with_name(f"harmony-fixed-{args.culture}.csv")
        numeric_audit = EXECUTABLE.with_name(f"harmony-numeric-{args.culture}.csv")
        targets = EXECUTABLE.with_name(f"harmony-targets-{args.culture}.tsv")
        missile_audit = EXECUTABLE.with_name(f"harmony-missile-{args.culture}.csv")
        game_data = game / "CoQ_Data/StreamingAssets/Base"
        language_pack = game.parent.parent / "workshop/content/333640/3826962344"
        mutation_audit = EXECUTABLE.with_name(f"harmony-mutation-{args.culture}.csv")
        variant_audit = EXECUTABLE.with_name(f"harmony-variants-{args.culture}.csv")
        chargen_audit = EXECUTABLE.with_name(f"harmony-chargen-{args.culture}.csv")
        status_audit = EXECUTABLE.with_name(f"harmony-ability-status-{args.culture}.csv")
        complex_status_audit = EXECUTABLE.with_name(f"harmony-complex-status-{args.culture}.csv")
        ability_template_audit = EXECUTABLE.with_name(f"harmony-ability-templates-{args.culture}.csv")
        return native_run(EXECUTABLE, [
            args.culture, catalog, audit, numeric_audit, game_data, targets, missile_audit, language_pack,
            mutation_audit, variant_audit, chargen_audit, status_audit, complex_status_audit, ability_template_audit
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
               ABILITY_TEMPLATE_PROBE, ABILITY_LIFECYCLE_PROBE, NARRATIVE_PROBE, RECIPE_PROBE, CHRONICLE_SPICE_PROBE,
               FARM_NAMES_PROBE, STATUS_NOTICE_PROBE, CAMPFIRE_INGREDIENT_PROBE, COOKBOOK_TITLE_PROBE,
               MARKOV_BOOK_PROBE, JOURNAL_NOTES_PROBE, LIQUID_NOTICES_PROBE, REWARD_SPEECH_PROBE, VILLAGE_CODA_PROBE,
               ENDING_PROBE, CREATURE_NOTICE_PROBE, REMAINING_NOTICE_PROBE, DAMAGE_DEATH_PROBE, SPECIAL_DEATH_PROBE,
               REVIEWED_DESCRIPTION_PROBE, RECOILER_PROBE, MELEE_PROBE, MELEE_GUARD_PROBE, STATUS_FEEDBACK_PROBE, REPAIR_PROBE,
               TINKERING_PROBE, VENDOR_TRADE_PROBE])
    print(f"Compile offline probe: {perf_counter() - started:.1f}s", flush=True)
    # Each culture uses its own Mono process, audit paths, and local history directory.
    languages = ("zh", "en") if args.language == "both" else (args.language,)

    def run_culture(language):
        started = perf_counter()
        result = subprocess.run(
            [sys.executable, __file__, "--game", str(game), "--preview", str(preview), "--culture", language],
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        )
        return result, perf_counter() - started

    with ThreadPoolExecutor(max_workers=len(languages)) as pool:
        results = list(pool.map(run_culture, languages))
    for language, (result, elapsed) in zip(languages, results):
        sys.stdout.buffer.write(result.stdout)
        sys.stdout.buffer.flush()
        print(f"Run offline {language} probe: {elapsed:.1f}s", flush=True)
    for result, _ in results:
        result.check_returncode()
    return 0


if __name__ == "__main__":
    sys.exit(main())
