"""Reconcile existing Harmony coverage from verified stock calls and current offline receipts."""

import argparse
from collections import Counter, defaultdict
import csv
import io
import json
from pathlib import Path
import re
import sys
from tempfile import NamedTemporaryFile
from xml.etree import ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from narrative_catalog import SCOPE as NARRATIVE
from numeric_notices import SCOPE as NUMERIC, generate as generate_numeric
from upstream_lookup_catalog import TEMPLATE

RESEARCH = ROOT.parent / "LocalizationResearch/LocalizationResearch"
DEFAULT_RELEASE = RESEARCH / "TemplateGeneration/RightPanelPatch-2.0.212.32/final-chinese-mutation-loader-2.0.212.32"
AUDIT = RESEARCH / "HardcodedTextAudit/2.0.212.32/RightPanelLog/typed-calls.jsonl"
INSTALLED = {"本轮已安装", "第2轮已安装", "专项外第2轮已安装", "专项外第3轮已安装"}
HAN = re.compile(r"[\u3400-\u9fff]")
MARKUP = re.compile(r"\{\{[^{}|]*\||(?<![&^])[&^][a-zA-Z]")
RESIDUE = re.compile(r"[A-Za-z]{2,}|=[A-Za-z][^=\n]*=|\{\d+\}")


def csv_rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def caller_name(caller):
    return caller.removeprefix(".").replace("/", "+")


def complete_chinese(text):
    plain = MARKUP.sub("", text)
    return bool(HAN.search(plain)) and not RESIDUE.search(plain) and text.count("{{") == text.count("}}")


def receipt_identity(row):
    if "LOC" in row:
        return row["LOC"], row["Caller"], row["Status"]
    return row["site"], row["status"], row.get("destination")


def csv_bytes(rows, fields, encoding="utf-8-sig", line_end="\r\n"):
    output = io.StringIO(newline="")
    writer = csv.DictWriter(output, fieldnames=fields, lineterminator=line_end)
    writer.writeheader()
    writer.writerows(rows)
    return output.getvalue().encode(encoding)


def receipts(local, preview, release):
    catalog = preview / "Strings.Quests.zh.xml"
    rendered_pairs = {kind: [local / f"harmony-{kind}-{lang}.csv" for lang in ("zh", "en")]
                      for kind in ("numeric", "fixed", "missile", "didx", "didxtoy")}
    replay_path = local / "harmony-native-parameters-validation.csv"
    for artifact in [replay_path, *(file for pair in rendered_pairs.values() for file in pair)]:
        if artifact.stat().st_mtime_ns < catalog.stat().st_mtime_ns:
            raise ValueError(f"Receipt predates the staged catalog: {artifact}")
    pairs = {}
    for kind, files in rendered_pairs.items():
        keys = {receipt_identity(row) for row in csv_rows(files[1])}
        pairs[kind] = [row for row in csv_rows(files[0]) if receipt_identity(row) in keys]
    tree = ET.parse(catalog)
    strings = {(node.get("Context", ""), node.get("ID")): node.get("Value", node.text or "")
               for node in tree.iter("string")}
    scoped = {(node.get("Context", ""), node.get("ID")) for node in tree.iter("string") if node.get("QudL10nScoped") == "true"}
    replays = defaultdict(list)
    for row in csv_rows(replay_path):
        replays[row["Context"], row["ID"]].append(row)
    expected_numeric = generate_numeric(release, AUDIT, b'<strings Lang="zh"/>')[1]
    numeric = defaultdict(list)
    for node in ET.fromstring(expected_numeric).iter("string"):
        key = node.get("ID")
        if strings.get((NUMERIC, key)) != node.get("Value"):
            raise ValueError(f"The numeric template differs from the verified archive: {key}")
        numeric[key.split(":")[1]].append(key)
    return pairs, strings, scoped, replays, numeric


def reconcile(rows, local, preview, release):
    pairs, strings, scoped, replays, numeric = receipts(local, preview, release)
    with AUDIT.open(encoding="utf-8") as stream:
        calls = {row["id"]: row for row in map(json.loads, stream)}
    by_loc = {row["LOC 编号"]: row for row in rows}
    by_site = {row["专项调用点"]: row for row in rows if row["专项调用点"]}
    if len(by_loc) != len(rows) or len(by_site) != sum(bool(row["专项调用点"]) for row in rows):
        raise ValueError("The current LOC table has duplicate identities or call sites.")
    results = {}

    def add(row, source, key, evidence):
        if row is not None and not row["Harmony 状态"] and row["LOC 编号"] not in results:
            results[row["LOC 编号"]] = {"LOC 编号": row["LOC 编号"], "专项调用点": row["专项调用点"],
                                       "归档状态": row["当前状态"], "原版入口": row["调用或输出"],
                                       "回归来源": source, "中文键": key, "验证": evidence}

    def matching_site(site):
        row = by_site.get(site)
        call = calls.get(site)
        if row and call and caller_name(row["调用或输出"]) == caller_name(call["caller"]):
            return row
        return None

    for case in pairs["numeric"]:
        site = case["site"]
        if case["status"] == "verified" and site in numeric:
            add(matching_site(site), "numeric", " | ".join(numeric[site]),
                "双语回归核对原版调用位置、归档模板与数值替换。原版英文及缺键回退通过。")

    for case in pairs["fixed"]:
        site = case["site"]
        if case["status"] == "verified-threat" and site == "PANEL-0600CB0D-021B":
            add(matching_site(site), "threat", "AutoAct Interrupt Message / Beam",
                "双语回归核对原版射线预警及自动行动中断。中断原因和输出参数经过原版调用验证。")

    narrative_keys = defaultdict(list)
    for context, key in strings:
        if context == NARRATIVE and key.startswith(NARRATIVE + ":LOC-"):
            narrative_keys[key.split(":")[1]].append(key)
    for kind in ("didx", "didxtoy"):
        displayed = defaultdict(list)
        for case in pairs[kind]:
            row = by_loc.get(case["LOC"])
            if row and case["Status"] == "verified" and caller_name(case["Caller"]) == caller_name(row["调用或输出"]):
                displayed[case["LOC"]].append(case["Display"])
        for loc, examples in displayed.items():
            if narrative_keys[loc] and all(map(complete_chinese, examples)):
                add(by_loc[loc], kind, " | ".join(narrative_keys[loc]),
                    "双语回归核对原版叙述挂钩与输出参数。原版叙述出口渲染中文，英语沿用原句。")

    approved = {"asset review passed", "staged exact lookup", "existing exact output", "baseline match"}
    for kind in ("native-parameters", "upstream-lookups"):
        for case in csv_rows(local / f"harmony-{kind}-coverage.csv"):
            key = case["Context"], case["ID"]
            row = matching_site(case["Site"])
            stock_proof = case.get("Stock evidence", case.get("Stock call evidence"))
            if (row is None or row["LOC 编号"] != case["LOC"] or stock_proof not in {"verified", "yes"}
                    or caller_name(case.get("Caller", case.get("Method"))) != caller_name(row["调用或输出"])
                    or case["Harmony status"] not in approved or key not in scoped):
                continue
            samples = replays[key]
            if samples:
                if not all(not sample["Error"] and sample["Actual"] == sample["Expected"]
                           and complete_chinese(sample["Actual"]) for sample in samples):
                    continue
                evidence = f"原版调用位置与当前中文上下文及键相符，{len(samples)} 个原生模板渲染样例通过，双语加载隔离已核对。"
            elif not TEMPLATE.search(strings[key]) and complete_chinese(strings[key]):
                evidence = "原版查表位置与当前中文上下文及键相符，固定译文完整，双语加载隔离已核对。"
            else:
                continue
            add(row, kind, " / ".join(key), evidence)

    missile_sites = {case["site"] for case in pairs["missile"] if case["status"] == "verified"
                     and matching_site(case["site"]) and int(case["destination"], 16) == calls[case["site"]]["destination_token"]}
    print(f"Missile sites paired in both languages: {len(missile_sites)}; pending master rows: "
          f"{sum(not by_site[site]['Harmony 状态'] for site in missile_sites)}")
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("master", type=Path, help="The current LOC status CSV.")
    parser.add_argument("--release", type=Path, default=DEFAULT_RELEASE)
    parser.add_argument("--local", type=Path, default=ROOT / "local")
    parser.add_argument("--apply", action="store_true", help="Write the evidence CSV and update blank Harmony status cells.")
    args = parser.parse_args()
    preview = args.local / "workshop-stage/QudZhHarmonyPreview"
    version = json.loads((preview / "manifest.json").read_text(encoding="utf-8-sig"))["Version"]
    before = args.master.read_bytes()
    reader = csv.DictReader(io.StringIO(before.decode("utf-8-sig"), newline=""))
    rows = list(reader)
    results = reconcile(rows, args.local, preview, args.release)
    print(f"Verified {len(results)} previously blank LOC entries in {version}: "
          + str(dict(Counter(row["回归来源"] for row in results.values()))))
    print("Source cohorts: " + str(dict(Counter(row["归档状态"] for row in results.values()))))
    if not args.apply or not results:
        return
    evidence = list(results.values())
    report = args.local / f"harmony-shared-reconciliation-{version}.csv"
    if report.exists():
        raise FileExistsError(report)
    for row in rows:
        if match := results.get(row["LOC 编号"]):
            row.update({"Harmony 状态": "证实现有覆盖", "Harmony 版本": version, "Harmony 验证": match["验证"]})
    encoding = "utf-8-sig" if before.startswith(b"\xef\xbb\xbf") else "utf-8"
    line_end = "\r\n" if b"\r\n" in before else "\n"
    with NamedTemporaryFile(dir=args.master.parent, delete=False) as stream:
        stream.write(csv_bytes(rows, reader.fieldnames, encoding, line_end))
        temporary = Path(stream.name)
    created = False
    try:
        if args.master.read_bytes() != before:
            raise ValueError("The LOC status file changed during reconciliation.")
        with report.open("xb") as out:
            created = True
            out.write(csv_bytes(evidence, list(evidence[0])))
        temporary.replace(args.master)
    except OSError:
        if created:
            report.unlink(missing_ok=True)
        raise
    finally:
        temporary.unlink(missing_ok=True)
    installed = [row for row in rows if row["当前状态"] in INSTALLED]
    done = sum(bool(row["Harmony 状态"]) for row in installed)
    print(f"Installed cohorts: {done}/{len(installed)} verified; {len(installed) - done} pending.")
    print(report)


if __name__ == "__main__":
    main()
