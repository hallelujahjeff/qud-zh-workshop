"""Select display resources for the original ability and status screens."""

import json
import re
from xml.etree import ElementTree as ET

from quest_catalog import CLEAN, part, read_catalogs


SCOPE = "HallelujahJeff.QudZh.AbilityStatus"
CHARACTER = "QudL10n.Character."
DETAILS = CHARACTER + "CustomEffectDetails"
PREFIXES = {
    "AbilityName.": "AbilityName:", "AbilityDescription.": "AbilityDescription:",
    "EffectName.": "EffectName:", "StatBoostName.": "StatBoostName:",
}
DYNAMIC = ("AbilityCounter.Clone", "AbilityCounter.Quills", "TetheredRecoil",
           "FlamingRayDetails", "InflatableAxons", "FabricatedAbility")
BOOK = "QudL10n.LOC-011481"
BOOK_LABELS = {"&WActive Effects&Y - =objectName=": "Book:Title", "No active effects.": "Book:Empty"}


def generate(release, catalog):
    panel, native = read_catalogs(release)
    verified = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != verified["xml_sha256"]:
        raise ValueError("Character display coverage does not match the verified translation archive.")
    root = ET.fromstring(catalog)
    seen = set()
    counts = {}

    def add(group, key, value):
        if not value or CLEAN.search(value) or key in seen:
            raise ValueError(f"Invalid or duplicate ability/status resource: {key}")
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}", Value=value)
        seen.add(key)
        counts[group] = counts.get(group, 0) + 1

    details = {}
    for row in panel.iter("string"):
        context, raw = row.get("Context", ""), row.attrib["ID"]
        if not context.startswith(CHARACTER):
            continue
        suffix = context.removeprefix(CHARACTER)
        value = row.get("Value") or row.text
        if context == DETAILS:
            if raw in details:
                raise ValueError(f"Duplicate effect detail: {raw}")
            details[raw] = value
            continue
        if suffix in DYNAMIC:
            add("Dynamic", suffix + ":" + raw, value)
            continue
        for prefix, group in PREFIXES.items():
            if suffix.startswith(prefix):
                identity = suffix.removeprefix(prefix)
                if not identity:
                    raise ValueError(f"Missing ability or effect identity: {context}")
                add(group[:-1], group + part(identity) + raw, value)
                break

    used = set()
    for loc, item in coverage["outside_round2"].items():
        for context, raw in item.get("keys", ()):
            if context != DETAILS:
                continue
            match = re.fullmatch(r"(XRL\.World\.Effects\.\w+)::GetDetails", item["caller"])
            if not match or raw not in details:
                raise ValueError(f"No verified effect type and details pair for {loc}")
            used.add(raw)
            add("EffectDetails", "EffectDetails:" + part(match[1]) + raw, details[raw])
    if used != details.keys():
        raise ValueError("Unmapped direct effect details in the archive.")

    for row in native.iter("string"):
        if row.get("Context") == BOOK:
            raw, value = row.attrib["ID"], row.get("Value") or row.text
            if raw in BOOK_LABELS:
                value = value.replace("=objectName|reviewZhReference|reviewZhWithoutMark=", "=objectName=")
                add("Book", BOOK_LABELS[raw], value)
    if counts.get("Book") != len(BOOK_LABELS) or not set(group[:-1] for group in PREFIXES.values()) <= counts.keys():
        raise ValueError("The verified ability or status resources are incomplete.")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), counts
