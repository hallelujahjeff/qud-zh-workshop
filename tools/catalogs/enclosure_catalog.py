"""Stage enclosure inspection rules and damage report templates."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN


RULES = "QudL10n.ItemEquipment.Enclosure"
ENTER = "QudL10n.LOC-007807"
DAMAGE = "QudL10n.RightPanelLog.LOC-013317"
SITTING_DAMAGE = "QudL10n.RightPanelLog.LOC-013214"
ENCLOSURE_SCOPES = {RULES: 21, ENTER: 2, DAMAGE: 6, SITTING_DAMAGE: 6}


def add_enclosure(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context"), node.get("ID")) for node in root.iter("string")}
    counts = dict.fromkeys(ENCLOSURE_SCOPES, 0)
    for (scope, key), resource in source_index(merged).items():
        if scope not in counts:
            continue
        text = CLEAN.sub("", value(resource))
        if not text or text.count("{{") != text.count("}}") or (scope, key) in existing:
            raise ValueError(f"Invalid or duplicate enclosure resource: {scope}/{key}")
        text = text.replace("=stat.exactStatKeyDisplay|reviewZhWithoutMark=", "=stat=")
        if scope == RULES and key == "Adds 10 levels to mental mutations.":
            text = text.replace("精神变异", "心灵变异")
        ET.SubElement(root, "string", Context=scope, ID=key, Value=text + "〔第2轮〕", QudL10nScoped="true")
        counts[scope] += 1
    if counts != ENCLOSURE_SCOPES:
        raise ValueError(f"Incomplete enclosure resources: {counts}")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
