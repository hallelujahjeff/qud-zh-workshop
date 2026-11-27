"""Stage the reviewed sidebar, key mapping and settings resources."""

import json
from xml.etree import ElementTree as ET

from .native_template_catalog import merged_xml, source_index, value
from .quest_catalog import CLEAN


SIDEBAR = "QudL10n.SystemUI.Sidebar"
SIDEBAR_DATE = "QudL10n.LOC-010409"
KEY_MAPPING = "QudL10n.SystemUI.KeyMapping"
COMMAND_CATEGORY = "QudL10n.SystemUI.CommandCategory"
COMMAND = "QudL10n.RightPanelLog.KeyBinding"
REMOVE = "QudL10n.RightPanelLog.LOC-006322"
ASSIGN = "QudL10n.RightPanelLog.LOC-006325"
CONFIRM = "QudL10n.SystemUI.Confirm"
OPTIONS = "QudL10n.SystemUI.Options"
OPTIONS_RESTART = OPTIONS + "Restart"
OPTION_TITLE = "QudL10n.SystemUI.OptionTitle"
OPTION_CATEGORY = "QudL10n.SystemUI.OptionCategory"
OPTION_HELP = "QudL10n.SystemUI.OptionHelp"
OPTION_VALUE_PREFIX = "QudL10n.SystemUI.OptionValue."
CONTROL_LABELS = "QudL10n.SystemUI.ControlLabels"
POPUP_CONTROLS = "QudL10n.SystemUI.PopupControls"
MOD_MENU = "QudL10n.SystemUI.ModMenu"
MOD_HEADINGS = "QudL10n.SystemUI.ModInfoHeading"
TUTORIAL = "QudL10n.SystemUI.Tutorial"
LOOK_PREFIX = "Look ShowLooker "
MANUAL = "QudL10n.SystemUI.Manual"
MANUAL_TOPIC = MANUAL + ".Topic"
MANUAL_XML = "Manual.zh.xml"
LOADING_LABELS = {
    "QudL10n.WorldExploration.Loading": ("Loading HistorySpice.json", "Loading ZoneTemplates.xml"),
    "QudL10n.Character.Loading": ("Loading Mutations.xml",),
    "QudL10n.SystemUI.Loading": ("Loading object blueprints", "Dispatch LoadBlueprint", "Loading genders",
                               "Loading PronounSets.xml", "Initialize liquids"),
    "QudL10n.QuestJournal.Loading": ("Loading Quests.xml",),
    "QudL10n.DialogueFaction.Actions": ("Loading medication names",),
    "QudL10n.SystemUI.Save": ("File in use, retrying...", "Saving game"),
    "QudL10n.SystemUI.Progress": ("initializing...",),
}
RESTORE_KEYMAP = "QudL10n.SystemUI.RestoreKeymap"
CONVERSATION_CLASSIC = "QudL10n.DialogueFaction.Classic"
CONVERSATION_ACTIONS = "QudL10n.DialogueFaction.Actions"
INVENTORY = "QudL10n.ItemEquipment.Inventory"
EQUIPMENT = "QudL10n.ItemEquipment.Equipment"
INVENTORY_FILTER = INVENTORY + ".Filter"
EQUIPMENT_SLOT = EQUIPMENT + ".Slot"
EQUIP_CHOICE = EQUIPMENT + ".ChooseSlot"
WEIGHT = "QudL10n.ItemEquipment.Weight"
BELONGINGS_SCOPES = {INVENTORY: 12, EQUIPMENT: 10, INVENTORY_FILTER: 1, EQUIPMENT_SLOT: 2, EQUIP_CHOICE: 2, WEIGHT: 1}
START_MENU = "QudL10n.SystemUI.LegacyMainMenu"
SYSTEM_UI = "QudL10n.SystemUI"
SAVE = SYSTEM_UI + ".Save"
SAVE_MODS = SYSTEM_UI + ".SaveMods"
SAVE_CLASS = SYSTEM_UI + ".SavedClass"
MENU_COPYRIGHT = " {{Y|Copyright ({{w|c}}) Freehold Games({{w|tm}})}} "
STARTUP_SCOPES = {START_MENU: 31, SYSTEM_UI: 1, SAVE: 3, SAVE_MODS: 8, SAVE_CLASS: 26}
SKILLS = "QudL10n.Character.Skills"
SKILL_LOADING = "QudL10n.Character.Loading"
RITUAL_SKILL = "QudL10n.DialogueFaction.WaterRitual"
LEGACY_REPUTATION = "QudL10n.DialogueFaction.LegacyReputation"
GENERATED_FACTIONS = {
    "QudL10n.DialogueFaction.SavedSultanCult": 5,
    "QudL10n.DialogueFaction.SavedSultanCult.Term": 15,
    "QudL10n.DialogueFaction.CodaFaction": 1,
    "QudL10n.DialogueFaction.CodaFaction.Barathrumites": 5,
    "QudL10n.DialogueFaction.CodaFaction.Hindren": 2,
    "QudL10n.DialogueFaction.CodaFaction.Mechanimists": 1,
    "QudL10n.DialogueFaction.CodaFaction.Nephilim": 1,
}
SKILL_SCOPES = {SKILLS: 5, SKILL_LOADING: 1, RITUAL_SKILL: 1}
OPTIONS_SCOPES = {OPTIONS: 6, OPTIONS_RESTART: 2, OPTION_TITLE: 4, OPTION_CATEGORY: 14, OPTION_HELP: 2, CONTROL_LABELS: 1}
CONFIRMATIONS = ("Are you sure you want to override your bindings with the default?", "Would you like to save your changes?")
SCOPES = {SIDEBAR: 17, SIDEBAR_DATE: 1, KEY_MAPPING: 10, COMMAND_CATEGORY: 14, COMMAND: 201,
          REMOVE: 1, ASSIGN: 1, CONFIRM: len(CONFIRMATIONS), LEGACY_REPUTATION: 7
          } | OPTIONS_SCOPES | BELONGINGS_SCOPES | STARTUP_SCOPES | SKILL_SCOPES | GENERATED_FACTIONS | {
              MANUAL: 6, MANUAL_TOPIC: 12, RESTORE_KEYMAP: 3, CONVERSATION_CLASSIC: 1, CONVERSATION_ACTIONS: 1,
          }


def manual_overlay(merged, stock_data):
    stock = ET.parse(stock_data / "Manual.xml").getroot()
    reviewed = merged_xml(merged, "Manual.xml", "help")
    names = [topic.attrib["name"] for topic in stock.findall("topic")]
    if [topic.attrib["name"] for topic in reviewed.findall("topic")] != names:
        raise ValueError("Reviewed handbook topic IDs or order differ from the stock handbook.")
    for topic in reviewed:
        if topic.tag != "topic" or not topic.get("DisplayName") or not (topic.text or "").strip():
            raise ValueError(f"Missing reviewed handbook content: {topic.get('name')}")
    return ET.tostring(reviewed, encoding="utf-8", xml_declaration=True)


def add_loading_labels(catalog, merged):
    root = ET.fromstring(catalog)
    inputs = source_index(merged)
    # The loading window can draw before the game has finished loading its string tables.
    labels = []
    for scope, keys in LOADING_LABELS.items():
        for key in keys:
            text = CLEAN.sub("", value(inputs[scope, key])).rstrip() + "〔第2轮〕"
            ET.SubElement(root, "string", Context=scope, ID=key, Value=text, QudL10nScoped="true")
            labels.append(f"            [{json.dumps(key)}] = {json.dumps(text)},")
    code = """namespace HallelujahJeff.QudZhWorkshopProbe
{
    internal static class LoadingLabels
    {
        internal static readonly System.Collections.Generic.Dictionary<string, string> Text = new(System.StringComparer.Ordinal)
        {
""" + "\n".join(labels) + """
        };
    }
}
"""
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), code.encode("utf-8")


def add_classic_interface(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(row.get("Context"), row.get("ID")) for row in root.iter("string")}
    inputs = source_index(merged)
    expected = SCOPES | {OPTION_VALUE_PREFIX: 37}
    counts = dict.fromkeys(expected, 0)
    for (scope, key), resource in inputs.items():
        group = OPTION_VALUE_PREFIX if scope.startswith(OPTION_VALUE_PREFIX) else scope
        if group not in counts or scope == CONFIRM and key not in CONFIRMATIONS:
            continue
        if scope == CONTROL_LABELS and key != "UnknownOption":
            continue
        if scope == SYSTEM_UI and key != "Redeem a Code":
            continue
        if scope == SAVE and key not in {"Controls", "SaveDescription", "TimestampFormat"}:
            continue
        if scope == SKILL_LOADING and key != "Loading Skills.xml":
            continue
        if scope == RITUAL_SKILL and key != "You don't have enough skill points.":
            continue
        if scope == CONVERSATION_ACTIONS and key != "Trade":
            continue
        if (scope, key) == ("QudL10n.DialogueFaction.CodaFaction", "Cult of =player="):
            continue
        text = CLEAN.sub("", value(resource))
        if (scope, key) == (START_MENU, MENU_COPYRIGHT):
            text = " {{Y|版权所有 {{w|©}} Freehold Games{{w|™}}}} "
        label = text.rstrip()
        expected_balance = key.count("{{") - key.count("}}") if scope == SAVE_MODS else 0
        if not label or label.count("{{") - label.count("}}") != expected_balance or (scope, key) in existing:
            raise ValueError(f"Invalid classic interface resource: {scope}/{key}")
        if scope == SIDEBAR_DATE and (text.count("{day}") != 1 or text.count("{month}") != 1):
            raise ValueError(f"Invalid sidebar day and month slots: {key}")
        suffix = "" if scope in GENERATED_FACTIONS else "〔第2轮〕"
        ET.SubElement(root, "string", Context=scope, ID=key, Value=label + suffix + text[len(label):], QudL10nScoped="true")
        counts[group] += 1
    if counts != expected:
        raise ValueError(f"Incomplete classic interface resources: {counts}")
    for context, raw, resource_scope, key in (
        ("Popup ConsoleUI ShowYesNo NoFormatting", "[Yes] [No]", POPUP_CONTROLS, "ShowYesNoNoFormatting"),
        ("Popup ConsoleUI ShowYesNo WithFormatting", "[{{W|Y}}es] [{{W|N}}o]", POPUP_CONTROLS, "ShowYesNoWithFormatting"),
        ("Popup ConsoleUI ShowYesNoCancel NoFormatting", "[Yes] [No] [ESC-Cancel]", POPUP_CONTROLS, "ShowYesNoCancelNoFormatting"),
        ("Popup ConsoleUI ShowYesNoCancel WithFormatting", "[{{W|Y}}es] [{{W|N}}o] [{{W|ESC}}-Cancel]", POPUP_CONTROLS, "ShowYesNoCancelWithFormatting"),
        (POPUP_CONTROLS, "Cancel", POPUP_CONTROLS, "Cancel"),
        (POPUP_CONTROLS, "HoldtoAccept", POPUP_CONTROLS, "HoldtoAccept"),
        (MOD_MENU, "Back", MOD_MENU, "Back"),
    ):
        text = CLEAN.sub("", value(inputs[resource_scope, key]))
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text + "〔第2轮〕", QudL10nScoped="true")
    add_view_and_mod_labels(root, inputs)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def add_view_and_mod_labels(root, inputs):
    for (context, key), resource in inputs.items():
        if (context.startswith(LOOK_PREFIX) or context == MOD_HEADINGS or (context, key) in {
            (MOD_MENU, "Do you want to download it?"),
            (TUTORIAL, "Unbound"),
        }):
            text = CLEAN.sub("", value(resource))
            ET.SubElement(root, "string", Context=context, ID=key, Value=text + "〔第2轮〕", QudL10nScoped="true")
    for context, raw, key in (
        ("ModDependencies DependencyMissing", "Missing", "Missing"),
        ("ModDependencies DependencyVersionMismatch", "Version mismatch", "VersionMismatch"),
    ):
        text = CLEAN.sub("", value(inputs["QudL10n.SystemUI.ModDependencies", key]))
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text + "〔第2轮〕", QudL10nScoped="true")
    ET.SubElement(root, "string", Context="ModDependencies DependencyIsOK", ID="OK",
                  Value="正常〔第2轮〕", QudL10nScoped="true")
