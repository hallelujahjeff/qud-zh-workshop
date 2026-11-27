"""Collect verified character creation labels and native embark-module text."""

import json
import re
from pathlib import Path
from xml.etree import ElementTree as ET

from .mutation_catalog import verified_xml
from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN, read_catalogs


EMBARK_XML = "EmbarkModules.QudZh.zh.xml"
SCOPE = "HallelujahJeff.QudZh.Chargen"
DISPLAY = "QudL10n.Character.ChargenDisplay"
PREGEN = "QudL10n.Character.PregenName"
NATIVE_IMPLANT = "Chargen Cybernetics Long Description Default"
IMPLANT_SOURCE = "{{C|-2 License Tier\n+1 Toughness}}"
FAMILIES = (
    ("QudGamemodeModule", "modes", "mode", "Title"),
    ("QudChartypeModule", "types", "type", "Title"),
    ("QudPregenModule", "pregens", "pregen", "Name"),
    ("QudChooseStartingLocationModule", "locations", "location", "Name"),
)
CHOICES = {"QudL10n.Character.GenderName": "Gender:", "QudL10n.Character.PronounChoice": "Pronoun:"}
TOKEN = re.compile(r"=[^=\n]+=")
LEGACY_PRONOUN_SCOPES = {
    "QudL10n.Character.LegacyPronouns": 18,
    "QudL10n.Character.LegacyGenderChoice": 9,
    "QudL10n.Character.LegacyPronounPrefix": 2,
    "QudL10n.Character.PronounSummary": 14,
}
CHARACTER_SHEET_SCOPES = {
    "QudL10n.Character.Sheet": 33,
    "QudL10n.RightPanelLog.LOC-006338": 3,
    "QudL10n.RightPanelLog.LOC-006340": 1,
    "QudL10n.RightPanelLog.LOC-006341": 3,
    "QudL10n.LOC-006339": 7,
}
WOUND_SCOPES = {"Rules Strings WoundLevel creature": 5, "Rules Strings WoundLevel nonorganic": 5, "Rules Strings WoundLevel no hp stat": 1}


def generate(release, native_review, stock_data, catalog, language_fixture=None):
    panel, _ = read_catalogs(release)
    relevant = {*CHOICES, DISPLAY, PREGEN, NATIVE_IMPLANT}
    reviewed = {}
    for row in panel.iter("string"):
        context, source = row.get("Context"), row.get("ID")
        if context not in relevant:
            continue
        value = row.get("Value") or row.text
        if not source or not value or (context, source) in reviewed or CLEAN.search(value):
            raise ValueError(f"Invalid reviewed character creation text: {context}/{source}")
        reviewed[context, source] = value

    strings = ET.fromstring(catalog)
    for (context, source), value in reviewed.items():
        if context in CHOICES:
            ET.SubElement(strings, "string", Context=SCOPE, ID=SCOPE + ":" + CHOICES[context] + source, Value=value)
    ET.SubElement(strings, "string", Context=SCOPE, ID=SCOPE + ":Body:Humanoid", Value=reviewed[DISPLAY, "Humanoid"])
    ET.SubElement(strings, "string", Context=NATIVE_IMPLANT, ID=IMPLANT_SOURCE, Value=reviewed[NATIVE_IMPLANT, IMPLANT_SOURCE])
    choice_count = sum(context in CHOICES for context, _ in reviewed)

    name = "EmbarkModules.xml"
    summary = json.loads((native_review / "inventory-summary.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((native_review / "installed-data.json").read_text(encoding="utf-8-sig"))
    base = verified_xml((language_fixture or Path(summary["translation_mod"])) / name,
                        summary["translation_input_sha256"][name], "embarkmodules")
    updated = verified_xml(native_review / "reviewed-data" / name, receipt[name + ".review"], "embarkmodules")
    stock = ET.parse(stock_data / name).getroot()
    overlay = ET.Element("embarkmodules", Encoding="utf-8", Lang="zh")
    counts = {"mode": 0, "type": 0, "pregen": 0, "location": 0}
    for class_name, section, tag, attribute in FAMILIES:
        module = "XRL.CharacterBuilds.Qud." + class_name
        path = f"./module[@Class='{module}']/{section}/{tag}"
        lists = [root.findall(path) for root in (base, updated, stock)]
        ids = [[row.get("ID") or (row.get("Name") if tag == "pregen" else None) for row in rows]
               for rows in lists]
        if not ids[0] or None in ids[0] or ids[0] != ids[1] or ids[0] != ids[2] or len(ids[0]) != len(set(ids[0])):
            raise ValueError(f"Unverified embark option order or IDs: {module}")
        group = ET.Element(section)
        for old, new, original in zip(*lists):
            key = new.attrib["ID"]
            value = new.attrib[attribute]
            if tag == "pregen":
                value = reviewed[PREGEN, original.attrib[attribute]]
            if tag == "location" and key == "JoppaTutorial":
                value = reviewed[DISPLAY, original.attrib[attribute]]
            option = ET.Element(tag, ID=key)
            if value != old.get(attribute):
                option.set(attribute, value)
            old_description = old.findtext("description")
            description = new.findtext("description")
            if description != old_description:
                if not description or sorted(TOKEN.findall(description)) != sorted(TOKEN.findall(original.findtext("description", ""))):
                    raise ValueError(f"Embark description placeholder changed: {module}/{key}")
                ET.SubElement(option, "description").text = description
            if len(option) or len(option.attrib) > 1:
                group.append(option)
                counts[tag] += 1
        if len(group):
            ET.SubElement(overlay, "module", Class=module).append(group)
    return (ET.tostring(strings, encoding="utf-8", xml_declaration=True),
            ET.tostring(overlay, encoding="utf-8", xml_declaration=True), choice_count, counts)


def add_legacy_pronouns(catalog, merged):
    root = ET.fromstring(catalog)
    sources = source_index(merged)
    for scope, count in LEGACY_PRONOUN_SCOPES.items():
        fields = [(raw, CLEAN.sub("", value(node))) for (context, raw), node in sources.items() if context == scope]
        if len(fields) != count or any(node.get("Context") == scope for node in root.iter("string")):
            raise ValueError(f"Unexpected reviewed pronoun strings: {scope}")
        for raw, text in sorted(fields):
            label = text.rstrip()
            if not label or text.count("{{") != text.count("}}"):
                raise ValueError(f"Invalid pronoun display text: {scope}/{raw}")
            ET.SubElement(root, "string", Context=scope, ID=raw, Value=label + "〔第2轮〕" + text[len(label):], QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def add_character_sheet(catalog, merged):
    root = ET.fromstring(catalog)
    sources = source_index(merged)
    for scope, count in (CHARACTER_SHEET_SCOPES | WOUND_SCOPES).items():
        fields = [(raw, CLEAN.sub("", value(node))) for (context, raw), node in sources.items() if context == scope]
        if len(fields) != count or any(node.get("Context") == scope for node in root.iter("string")):
            raise ValueError(f"Unexpected reviewed character sheet strings: {scope}")
        for raw, text in sorted(fields):
            if scope == "QudL10n.LOC-006339":
                if not raw.startswith(("Your ", "It will cost ")):
                    continue  # The complete round-two notices supply the other three messages.
                text = text.replace("=statName.exactStatKeyDisplay|reviewZhWithoutMark=", "=statName=")
            label = text.rstrip()
            if not label or text.count("{{") != text.count("}}"):
                raise ValueError(f"Invalid character sheet text: {scope}/{raw}")
            display = text if scope in WOUND_SCOPES else label + "〔第2轮〕" + text[len(label):]
            ET.SubElement(root, "string", Context=scope, ID=raw, Value=display, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
