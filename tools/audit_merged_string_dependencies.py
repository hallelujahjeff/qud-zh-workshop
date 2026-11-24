"""Report reviewed XML keys whose template extensions are absent from the Harmony preview."""

import argparse
from collections import Counter
import csv
from pathlib import Path
import re
from xml.etree import ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
ALIAS = re.compile(r'"(reviewZh\w+)"')
DECLARATION = re.compile(r'\[Variable(?:Replacer|PostProcessor)\(new(?: string)?\[\]\s*\{([^}]+)')
PARAMETER = re.compile(r'HasParameter\(\s*"(reviewZh\w+)"\s*\)')
REFERENCE = re.compile(r'(?<=[=.|:])reviewZh\w+(?=[=.\|:#])')


def value(node):
    return node.get("Value", node.text or "")


def active_scoped(node):
    return node.get("QudL10nScoped") == "true" and (
        node.get("Context") or node.get("QudNativeContextless") == "true"
    ) and (value(node) != node.get("ID") or node.get("OrderAdjust") is not None
           or node.get("QudL10nBindIdentity") == "true")


def records(path, scoped_only=False):
    return {(node.get("Context") or "", node.get("ID")): node
            for node in ET.parse(path).iter("string") if not scoped_only or active_scoped(node)}


def audit(base, preview, output):
    source = (preview / "QuestDisplayPatch.cs").read_text(encoding="utf-8-sig")
    known = set(PARAMETER.findall(source))
    for declaration in DECLARATION.findall(source):
        known.update(ALIAS.findall(declaration))

    effective = {key: (node, "merged baseline") for key, node in records(base, scoped_only=True).items()}
    for key, node in records(preview / "Strings.Quests.zh.xml").items():
        # Delayed scoped registration wins over earlier ordinary contextual XML.
        if active_scoped(node) or (key not in effective and node.get("QudL10nScoped") != "true"):
            effective[key] = node, "Harmony preview"

    gaps = []
    count = Counter()
    for (context, id_), (node, origin) in sorted(effective.items()):
        text = value(node)
        missing = sorted(set(REFERENCE.findall(text)) - known)
        if missing:
            gaps.append((context, id_, " | ".join(missing), origin, text))
            count.update(missing)

    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open("w", encoding="utf-8-sig", newline="") as stream:
        table = csv.writer(stream)
        table.writerow(("Context", "ID", "Aliases", "Source", "Text"))
        table.writerows(gaps)

    breakdown = Counter(row[3] for row in gaps)
    print(f"{len(gaps)} keys with unresolved template extensions ({len(count)} aliases).")
    print(f"Merged baseline: {breakdown['merged baseline']}. Harmony preview: {breakdown['Harmony preview']}.")
    for alias, total in count.most_common(8):
        print(f"{alias}: {total}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--merged-strings", type=Path,
                        default=ROOT.parent / "outputs/qud-zh-merged-2.0.212.32/mod-data/Strings.zh.xml")
    parser.add_argument("--preview", type=Path, default=ROOT / "dist/QudZhHarmonyPreview")
    parser.add_argument("--output", type=Path, default=ROOT / "local/harmony-bundled-replacer-gaps.csv")
    args = parser.parse_args()
    audit(args.merged_strings, args.preview, args.output)
