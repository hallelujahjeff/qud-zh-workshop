"""Stage the reviewed fixed-width sidebar and command binding resources."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN


SIDEBAR = "QudL10n.SystemUI.Sidebar"
SIDEBAR_DATE = "QudL10n.LOC-010409"
KEY_MAPPING = "QudL10n.SystemUI.KeyMapping"
COMMAND_CATEGORY = "QudL10n.SystemUI.CommandCategory"
COMMAND = "QudL10n.RightPanelLog.KeyBinding"
REMOVE = "QudL10n.RightPanelLog.LOC-006322"
ASSIGN = "QudL10n.RightPanelLog.LOC-006325"
CONFIRM = "QudL10n.SystemUI.Confirm"
CONFIRMATIONS = ("Are you sure you want to override your bindings with the default?", "Would you like to save your changes?")
SCOPES = {SIDEBAR: 17, SIDEBAR_DATE: 1, KEY_MAPPING: 10, COMMAND_CATEGORY: 14, COMMAND: 201,
          REMOVE: 1, ASSIGN: 1, CONFIRM: len(CONFIRMATIONS)}


def add_classic_interface(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(row.get("Context"), row.get("ID")) for row in root.iter("string")}
    counts = dict.fromkeys(SCOPES, 0)
    for (scope, key), resource in source_index(merged).items():
        if scope not in counts or scope == CONFIRM and key not in CONFIRMATIONS:
            continue
        text = CLEAN.sub("", value(resource))
        label = text.rstrip()
        if not label or label.count("{{") != label.count("}}") or (scope, key) in existing:
            raise ValueError(f"Invalid classic interface resource: {scope}/{key}")
        if scope == SIDEBAR_DATE and (text.count("{day}") != 1 or text.count("{month}") != 1):
            raise ValueError(f"Invalid sidebar day and month slots: {key}")
        ET.SubElement(root, "string", Context=scope, ID=key, Value=label + "〔第2轮〕" + text[len(label):], QudL10nScoped="true")
        counts[scope] += 1
    if counts != SCOPES:
        raise ValueError(f"Incomplete classic interface resources: {counts}")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
