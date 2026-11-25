"""Stage the reviewed movement fail reasons, prompts and obstacle notices."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN


MOVEMENT = "QudL10n.RightPanelLog.MovementConfirmation"
PANEL = "QudL10n.RightPanelLog.LOC-"
BLOCKED = PANEL + "000837"
REJECTED = PANEL + "014313"
MOVEMENT_SCOPES = {MOVEMENT: 8, BLOCKED: 1, PANEL + "000838": 1, PANEL + "000839": 1, PANEL + "000840": 1, REJECTED: 1}


def add_movement_notices(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(entry.get("Context"), entry.get("ID")) for entry in root.iter("string")}
    sources = source_index(merged)
    counts = dict.fromkeys(MOVEMENT_SCOPES, 0)

    def add(scope, key, text, mark=True):
        if (scope, key) in existing or not text or text.count("{{") != text.count("}}"):
            raise ValueError(f"Invalid movement notice: {scope}/{key}")
        ET.SubElement(root, "string", Context=scope, ID=key,
                      Value=text + ("〔第2轮〕" if mark else ""), QudL10nScoped="true")

    for (scope, key), resource in sources.items():
        if scope in counts:
            add(scope, key, CLEAN.sub("", value(resource)))
            counts[scope] += 1
    if counts != MOVEMENT_SCOPES:
        raise ValueError(f"Incomplete movement notices: {counts}")
    add(MOVEMENT, "MarkedInterrupt", CLEAN.sub("", value(sources["AutoAct Interrupt Message", "MarkedCause"])).replace("=action=", "=autoActDescription="))
    # The game inserts the directional word into complete sentences.
    upward = ("direction.expanded (U)", "up")
    add(*upward, CLEAN.sub("", value(sources[upward])), mark=False)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
