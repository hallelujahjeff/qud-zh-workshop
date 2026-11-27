"""Port reviewed ability descriptions through the original XML loader."""

import json
import re
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree as ET

from .effect_template_catalog import parameters
from .mutation_catalog import localize_default_stat, reviewed_mutation_argument, template_content, verified_xml
from .quest_catalog import CLEAN, read_catalogs


OVERLAY = "ActivatedAbilities.QudZh.zh.xml"
SOURCE = "ActivatedAbilities.xml"
ROOT_TAG = "activatedabilities"
PREFIX = "QudL10n.Character.AbilityDescription."
VARIABLE = re.compile(r"=([A-Za-z][A-Za-z0-9_]*)[^=\n]*=")
REMOVED_INLINE_WORDS = {"CommandPlaceMine": "MineAn", "CommandTinkerTurret": "An", "CommandSting": "VenomType"}
STASIS_DESCRIPTIONS = {"CommandStasisEntangler", "ProjectStasisField"}


def descriptions(root):
    result = {}
    for node in root:
        command = node.get("Command")
        if node.tag != "ability" or not command or command in result or len(node.findall("description")) > 1:
            raise ValueError(f"Invalid native ability entry: {command}")
        result[command] = node.find("description")
    return result


def bindings(command, node, original=False):
    result = Counter(parameters(node))
    if original and command in REMOVED_INLINE_WORDS:
        # Chinese prose omits the article or repeated venom type. The venom switch remains intact.
        word = ((), "stat", (("Name", REMOVED_INLINE_WORDS[command]),))
        result[word] -= 1
    if original and command == "CommandToggleRunning":
        branch = (("switch", (("Name", "Multipler"),)), ("default", ()))
        # Running.CollectStats binds the original switch's spelling, including in the fallback branch.
        result[(branch, "stat", (("Name", "Multiplier"),))] -= 1
        result[(branch, "stat", (("Name", "Multipler"),))] += 1
    return +result


def build_missing_descriptions(panel, stock, reviewed):
    missing = {command for command, node in stock.items() if node is not None and command not in reviewed}
    exact = {(row.get("Context", "").removeprefix(PREFIX), row.get("ID")): row.get("Value") or row.text
             for row in panel.iter("string") if row.get("Context", "").startswith(PREFIX)}
    for command in stock:
        if command not in missing:
            continue
        original = stock[command]
        if any(child.tag not in {"p", "br"} or child.attrib or len(child) for child in original):
            raise ValueError(f"An untranslated native ability needs structural review: {command}")
        raw = "".join((child.text or "") + "\n" for child in original)
        value = exact[command, raw]
        lines = value.splitlines()
        paragraphs = sum(child.tag == "p" for child in original)
        if not value.endswith("\n") or sum(bool(line) for line in lines) != paragraphs or CLEAN.search(value):
            raise ValueError(f"Wrong audited paragraph layout for {command}")
        result = ET.Element("description")
        for line in lines:
            ET.SubElement(result, "p" if line else "br").text = line or None
        yield command, result


def generate(release, native_review, stock_data, language_fixture=None):
    inventory = json.loads((native_review / "inventory-summary.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((native_review / "installed-data.json").read_text(encoding="utf-8-sig"))
    workshop = (language_fixture or Path(inventory["translation_mod"])) / SOURCE
    baseline = descriptions(verified_xml(workshop, inventory["translation_input_sha256"][SOURCE], ROOT_TAG))
    reviewed = descriptions(verified_xml(native_review / "reviewed-data" / SOURCE,
                                         receipt[SOURCE + ".review"], ROOT_TAG))
    stock = descriptions(ET.parse(stock_data / SOURCE).getroot())
    if baseline.keys() - reviewed.keys() or reviewed.keys() - stock.keys():
        raise ValueError("The reviewed ability XML changed a stock or Workshop command identity.")
    overlay = ET.Element(ROOT_TAG, Encoding="utf-8", Lang="zh")
    for command, node in reviewed.items():
        original = stock[command]
        if (node is None or original is None or bindings(command, node) != bindings(command, original, original=True)
                or Counter(VARIABLE.findall("".join(node.itertext()))) != Counter(VARIABLE.findall("".join(original.itertext())))):
            raise ValueError(f"Ability inputs or control branches changed: {command}")
        previous = baseline.get(command)
        if command == "CommandSunderMind":
            localize_default_stat(node, "statline", "Range", "sight",
                                  reviewed_mutation_argument(native_review, "SunderMind Range", "sight"))
        if command in STASIS_DESCRIPTIONS:
            for paragraph in node.findall("p"):
                changed = False
                for text_node in paragraph.iter():
                    for attribute in ("text", "tail"):
                        text = getattr(text_node, attribute)
                        if text and "静滞力场" in text:
                            setattr(text_node, attribute, text.replace("静滞力场", "停滞力场"))
                            changed = True
                if changed:
                    if len(paragraph):
                        paragraph[-1].tail = (paragraph[-1].tail or "") + "〔第2轮〕"
                    else:
                        paragraph.text = (paragraph.text or "") + "〔第2轮〕"
        if previous is None or template_content(previous) != template_content(node):
            ET.SubElement(overlay, "ability", Command=command).append(node)
    edited = len(overlay)
    panel, _ = read_catalogs(release)
    for command, node in build_missing_descriptions(panel, stock, reviewed):
        ET.SubElement(overlay, "ability", Command=command).append(node)
    return ET.tostring(overlay, encoding="utf-8", xml_declaration=True), edited, len(overlay) - edited
