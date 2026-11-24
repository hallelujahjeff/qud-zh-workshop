"""Replay the archived examples for the native parameter strings in the staged mod."""
import argparse
import csv
import ctypes
import json
from pathlib import Path
import re
import subprocess
import sys
from tempfile import TemporaryDirectory
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from native_template_catalog import STATIC_SUPPORT_CONTEXTS, source_index
from upstream_lookup_catalog import MOVE_CONTEXTS, TEMPLATE, replay_expected
from map_secret_catalog import COMPOSED_IDS, EXISTING_FIXED, audited_labels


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
                            "files.Add(new DataFile { Path = path, Mod = i == args.Length - 1 ? mod : null });")
    source = source.replace("XRLCore.DataPath = Path.GetDirectoryName(args[constantsIndex]);",
                            "XRLCore.DataPath = Path.GetDirectoryName(args[constantsIndex]);\n"
                            "            XRLCore.LocalPath = Path.GetDirectoryName(args[0]);")
    return source.replace('            case "seeded-text":', '''            case "stock-lookup-text":
                return Strings._S((string)item["context"], (string)item["id"]);
            case "seeded-text":''')


def run_child(game, exe, cases, statistics, catalog):
    build, native_run = stock_tools(game)
    base = game / "CoQ_Data/StreamingAssets/Base"
    workshop = game.parents[1] / "workshop/content/333640/3826962344"
    pointer = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)
    marker = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint16, ctypes.c_uint32)
    return native_run(exe, [cases, "--preview", base / "TextConstants.xml", base, statistics,
                            *sorted(workshop.glob("Strings*.xml")), catalog],
                      stage=build.STOCK_BACKUP.parent, internal_calls={
                          "UnityEngine.AnimationCurve::Internal_Create_Injected": pointer(lambda *args: None),
                          "UnityEngine.AnimationCurve::Internal_Destroy": pointer(lambda *args: None),
                          "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility::CreateMarker_Injected":
                              marker(lambda *args: None),
                      })


def verify(game, merged, review, audit, out):
    build, _ = stock_tools(game)
    payload = ROOT / "dist/QudZhHarmonyPreview"
    catalog = payload / "Strings.Quests.zh.xml"
    fields = {(node.get("Context") or "", node.get("ID")): node.get("Value", node.text or "")
              for node in ET.parse(catalog).getroot().iter("string") if node.get("QudL10nScoped") == "true"}
    fixtures = [case for path in sorted((review / "render-audit").glob("cases-*.json"))
                for case in json.loads(path.read_text(encoding="utf-8-sig"))
                if (case["context"], case["id"]) in fields]
    tested = {(case["context"], case["id"]) for case in fixtures}
    remaining = {key for key in fields.keys() - tested if key[0] not in MOVE_CONTEXTS and key[1] not in COMPOSED_IDS}
    if not tested or any(context not in STATIC_SUPPORT_CONTEXTS and (TEMPLATE.search(id_) or TEMPLATE.search(fields[context, id_]))
                         for context, id_ in remaining):
        raise ValueError("The staged native parameters do not all have archived replay examples.")
    fixtures.extend({"name": f"Stock lookup {index}", "context": context, "id": id_,
                     "reader": "stock-lookup-text", "arguments": {}, "expected": fields[context, id_]}
                    for index, (context, id_) in enumerate(sorted(remaining)))
    existing_cases = []
    if any(id_ in COMPOSED_IDS for _, id_ in fields):
        manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
        labels = audited_labels(Path(manifest["reference_release"]), audit, source_index(merged))
        for location in sorted(EXISTING_FIXED):
            context, id_, expected = labels[location]
            if (context, id_) in fields:
                raise ValueError(f"Map secret baseline is shadowed by a staged string: {location}")
            existing_cases.append({"name": f"Workshop lookup {location}", "context": context, "id": id_,
                                   "reader": "stock-lookup-text", "arguments": {}, "expected": expected})
        fixtures.extend(existing_cases)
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
            expected = replay_expected(case["context"], case["expected"])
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
    if existing_cases:
        print(f"Verified {len(existing_cases)} map secret labels supplied by the existing Workshop mod.")


if __name__ == "__main__":
    if sys.argv[1:2] == ["--child"]:
        raise SystemExit(run_child(*(Path(path) for path in sys.argv[2:])))
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=ROOT.parent)
    parser.add_argument("--merged-resources", type=Path)
    parser.add_argument("--native-review", type=Path)
    parser.add_argument("--fixed-audit", type=Path)
    args = parser.parse_args()
    game = args.game.resolve()
    merged = args.merged_resources or game / "outputs/qud-zh-merged-2.0.212.32"
    review = args.native_review or game / "LocalizationResearch/LocalizationResearch/NativeTemplateReview/2.0.212.32"
    audit = args.fixed_audit or game / "LocalizationResearch/LocalizationResearch/HardcodedTextAudit/2.0.212.32/RightPanelLog/typed-calls.jsonl"
    out = ROOT / "local/harmony-native-parameters-validation.csv"
    out.parent.mkdir(exist_ok=True)
    verify(game, merged.resolve(), review.resolve(), audit.resolve(), out)
