"""Select the verified DLL release's QuestLog strings for the local Harmony package."""

import hashlib
import json
import re
from copy import deepcopy
from pathlib import Path
from xml.etree import ElementTree as ET


SCOPE = "HallelujahJeff.QudZh.Quests"
LABEL = "QudL10n.RightPanelLog.QuestLabel:"
BODY = "QudL10n.QuestJournal.StaticStepText:"
NOTICE = "QudL10n.RightPanelLog.QuestNotice"
ARRIVAL = "QudL10n.RightPanelLog.ReclamationArrival"
NOTICE_KEYS = ("Start", "Fail", "FailStep", "Finish", "FinishStep")
CLEAN = re.compile(r"〔(?:本轮|第[23]轮)〕")


def preserve_quest_configuration(data: bytes, stock: Path) -> bytes:
    """Restore original quest rules while retaining the bundled translations."""
    translated = ET.fromstring(data)

    def identity(element):
        return element.get("ID", element.get("Name"))

    def copy_name(original, localized):
        if "Name" in localized.attrib:
            key = identity(original)
            original.set("Name", localized.attrib["Name"])
            if identity(original) != key:
                original.set("ID", key)

    originals = {identity(quest): quest for quest in ET.parse(stock).getroot().findall("quest")}
    for index, localized in enumerate(translated):
        if localized.tag != "quest" or identity(localized) not in originals:
            continue

        quest = deepcopy(originals[identity(localized)])
        copy_name(quest, localized)
        for field in ("Accomplishment", "Hagiograph", "Gospel"):
            if field in localized.attrib:
                quest.set(field, localized.attrib[field])

        steps = {identity(step): step for step in localized.findall("step")}
        for step in quest.findall("step"):
            translation = steps.get(identity(step))
            if translation is not None:
                copy_name(step, translation)
                text = translation.find("text")
                if text is not None:
                    original_text = step.find("text")
                    if original_text is None:
                        original_text = ET.SubElement(step, "text")
                    original_text.text = text.text

        messages = {prop.get("Name"): prop for prop in localized.findall("property")}
        for prop in quest.findall("property"):
            name = prop.get("Name", "")
            if name.startswith("Message") and name in messages:
                prop.text = messages[name].text
        quest.tail = localized.tail
        translated[index] = quest

    return ET.tostring(translated, encoding="utf-8", xml_declaration=True)


def part(text):
    # Match System.String.Length, including supplementary-plane characters.
    return f"{len(text.encode('utf-16-le')) // 2}:{text}"


def split_quest(text):
    width, content = text.split(":", 1)
    if not width.isdecimal():
        raise ValueError(f"Invalid quest context: {text}")
    encoded = content.encode("utf-16-le")
    offset = int(width) * 2
    quest = encoded[:offset].decode("utf-16-le")
    rest = encoded[offset:].decode("utf-16-le")
    if not quest or not rest.startswith(":"):
        raise ValueError(f"Invalid quest context: {text}")
    return quest, rest[1:]


def key_for(context, raw):
    if context.startswith(LABEL):
        quest, suffix = split_quest(context.removeprefix(LABEL))
        if suffix == "title":
            return "title:" + part(quest) + raw
        if suffix.startswith("step:"):
            return "step:" + part(quest) + part(suffix.removeprefix("step:")) + raw
        raise ValueError(f"Invalid quest label context: {context}")
    if context.startswith(BODY):
        quest, step = split_quest(context.removeprefix(BODY))
        return "body:" + part(quest) + part(step) + raw
    if context == NOTICE and raw in ("RetryTitle", "Warleader"):
        return raw
    if context == NOTICE and raw in NOTICE_KEYS:
        return "notice:" + raw
    if context == ARRIVAL:
        return "arrival:" + raw
    if context == "QudL10n.LOC-000963" and raw == "\nYou gain {{C|=xp=}} XP!":
        return "notice:StepXp"
    return None


def read_catalogs(release: Path):
    panel = (release / "Strings.RightPanelLog.zh.xml").read_bytes()
    native_name = "Strings.QudL10n.zh.xml"
    native = (release / native_name).read_bytes()
    panel_hash = hashlib.sha256(panel).hexdigest()
    native_hash = hashlib.sha256(native).hexdigest()
    for receipt in ("build.json", "verification.json"):
        expected = json.loads((release / receipt).read_text(encoding="utf-8-sig"))
        if expected["xml_sha256"] != panel_hash or expected["release_text"][native_name]["xml_sha256"] != native_hash:
            raise ValueError(f"Quest source XML does not match {receipt}.")
    return ET.fromstring(panel), ET.fromstring(native)


def create_catalog(release: Path):
    panel, native = read_catalogs(release)
    root = ET.Element("strings", Lang="zh", Encoding="utf-8")
    seen = set()
    rows = list(panel.iter("string"))
    rows.extend(row for row in native.iter("string") if row.get("Context") == "QudL10n.LOC-000963")
    for row in rows:
        raw = row.attrib["ID"]
        key = key_for(row.get("Context", ""), raw)
        if key is None:
            continue
        value = row.get("Value") or row.text
        if key in seen or not value or CLEAN.search(value):
            raise ValueError(f"Unexpected or duplicate quest translation: {key}")
        seen.add(key)
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}",
                      Value=value + "〔第2轮〕" if key == "RetryTitle" or key.startswith("arrival:") else value)
    required = {"RetryTitle", "Warleader", *("notice:" + key for key in NOTICE_KEYS)}
    if not required <= seen or not all(
        any(key.startswith(prefix) for key in seen) for prefix in ("title:", "step:", "body:")
    ):
        raise ValueError("The verified release is missing one or more quest display resource groups.")
    for label, glyph, color in (("Open", "Bullet", "white"), ("Failed", "Cross", "black"),
                                ("Finished", "Check", "white")):
        prefix = f"=glyph:{glyph}= {{{{{color}|"
        raw = prefix + "=step.optional.if:Optional|colonAfter|spaceAfter==step.name=}}"
        value = prefix + "=step.optional.if:（可选）==step.name=}}"
        ET.SubElement(root, "string", Context="Quest UI Step " + label, ID=raw, Value=value)
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(root)
