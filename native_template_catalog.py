"""Merge the replayed native parameter templates into the preview strings."""

import csv
import hashlib
import json
from pathlib import Path
from xml.etree import ElementTree as ET

from quest_catalog import CLEAN


LAYOUT = Path(__file__).with_name("native_template_layout.csv")
STRATEGY = "existing_parameterized_template"
MERGED_STRINGS = "Strings.zh.xml"


def value(node):
    return node.get("Value", node.text or "")


def source_index(merged):
    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    expected = next(row for row in manifest["xml_outputs"] if row["file"] == MERGED_STRINGS)
    source = (merged / "mod-data" / MERGED_STRINGS).read_bytes()
    root = ET.fromstring(source)
    if (hashlib.sha256(source).hexdigest() != expected["sha256"]
            or root.tag != "strings" or root.get("Lang") != "zh"):
        raise ValueError("Merged string input does not match the verification manifest.")

    ordinary = {}
    scoped = {}
    for node in root.iter("string"):
        context, id_ = node.get("Context") or "", node.get("ID")
        if id_ is None:
            continue
        if node.get("QudL10nScoped") != "true":
            ordinary[context, id_] = node
        elif (context or node.get("QudNativeContextless") == "true") and (
                value(node) != id_ or node.get("OrderAdjust") is not None
                or node.get("QudL10nBindIdentity") == "true"):
            scoped[context, id_] = node
    return ordinary | scoped


def generate(merged, release, audit, catalog):
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != receipt["xml_sha256"] or coverage["assembly_sha256"] != receipt["patch_sha256"]:
        raise ValueError("Native parameter coverage does not match the verified DLL release.")
    release_sites = {row["site"]: row for row in coverage["entries"] if row["strategy"] == STRATEGY}
    with audit.open(encoding="utf-8-sig") as source:
        designs = {row["id"]: row["design"] for line in source if (row := json.loads(line))["id"] in release_sites}
    inputs = source_index(merged)
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    appended = set()
    seen_sites = set()

    with LAYOUT.open(encoding="utf-8", newline="") as source:
        for row in csv.DictReader(source):
            site = row["Site"]
            saved = release_sites.get(site)
            design = designs.get(site)
            if (site in seen_sites or saved is None or saved["loc"] != row["LOC"]
                    or design is None or design["strategy"] != STRATEGY):
                raise ValueError(f"Invalid native parameter layout row: {row['LOC']} / {site}")
            seen_sites.add(site)
            key = design.get("context") or "", design.get("id")
            node = inputs.get(key)
            if node is None or hashlib.sha256(value(node).encode()).hexdigest() != row["ReviewedValueSHA256"]:
                raise ValueError(f"Native template changed or is missing: {row['LOC']} / {key}")
            if key in appended:
                continue
            text = CLEAN.sub("", value(node))
            if key[0] == "InventoryItemConvertor VerbedAnObject WithList":
                text = text.replace("=all.andList=", "=all.reviewZhProducts=")
            if key in existing:
                root.remove(existing[key])
            attrs = dict(node.attrib, Value=text, QudL10nScoped="true")
            if not key[0]:
                attrs["QudNativeContextless"] = "true"
            ET.SubElement(root, "string", attrs)
            appended.add(key)

    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(seen_sites), len(appended)
