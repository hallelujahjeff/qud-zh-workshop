"""Generate native effect templates from fingerprinted translations."""

import json
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree as ET

from .mutation_catalog import verified_xml
from .quest_catalog import CLEAN, read_catalogs


OVERLAY = "EffectsDetails.QudZh.zh.xml"
SOURCE = "EffectsDetails.xml"
PREFIX = "QudL10n.Character.EffectDetails."
PARAMETER_NODES = {"stat", "statline", "saveline", "switch", "case", "default"}


def parameters(node, branches=()):
    """Include the surrounding conditions in each numerical binding."""
    if node.tag in PARAMETER_NODES:
        attrs = tuple(sorted((key, value) for key, value in node.attrib.items() if key not in {"Unit", "DisplayName"}))
        yield branches, node.tag, attrs
        if node.tag in {"switch", "case", "default"}:
            branches += ((node.tag, attrs),)
    for child in node:
        yield from parameters(child, branches)


def templates(root):
    result = {row.get("ID"): row for row in root}
    if None in result or len(result) != len(root) or any(row.tag != "template" for row in root):
        raise ValueError("Unexpected native effect template structure.")
    return result


def generate(release, native_review, stock_data, language_fixture=None):
    inventory = json.loads((native_review / "inventory-summary.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((native_review / "installed-data.json").read_text(encoding="utf-8-sig"))
    workshop = (language_fixture or Path(inventory["translation_mod"])) / SOURCE
    baseline = templates(verified_xml(workshop, inventory["translation_input_sha256"][SOURCE], "templates"))
    reviewed = templates(verified_xml(native_review / "reviewed-data" / SOURCE,
                                      receipt[SOURCE + ".review"], "templates"))
    stock = templates(ET.parse(stock_data / SOURCE).getroot())
    overlay = ET.Element("templates", Encoding="utf-8", Lang="zh")
    native_count = 0
    for name, row in reviewed.items():
        if name not in stock or Counter(parameters(row)) != Counter(parameters(stock[name])):
            raise ValueError(f"Effect stat or conditional bindings changed: {name}")
        previous = baseline.get(name)
        if previous is None or ET.tostring(previous) != ET.tostring(row):
            overlay.append(row)
            native_count += 1

    panel, _ = read_catalogs(release)
    added = set(reviewed)
    static_count = 0
    for text in panel.iter("string"):
        context = text.get("Context", "")
        if not context.startswith(PREFIX):
            continue
        name = context.removeprefix(PREFIX)
        original = stock[name]
        source = text.get("ID")
        localized = text.get("Value") or text.text
        if (name in added or name in baseline or not localized or CLEAN.search(localized)
                or any(child.tag != "p" or child.attrib or len(child) or not child.text for child in original)
                or "\n".join(child.text for child in original) != source):
            raise ValueError(f"Static effect rows no longer match {name}")
        paragraphs = localized.split("\n")
        if len(paragraphs) != len(original) or any(not value for value in paragraphs):
            raise ValueError(f"Static effect paragraph count changed: {name}")
        replacement = ET.SubElement(overlay, "template", ID=name)
        for paragraph in paragraphs:
            ET.SubElement(replacement, "p").text = paragraph
        added.add(name)
        static_count += 1
    return ET.tostring(overlay, encoding="utf-8", xml_declaration=True), static_count, native_count
