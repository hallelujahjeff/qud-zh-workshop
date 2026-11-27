"""Stage reviewed labels and formats for the original player-turn display paths."""

import json
from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN


PAUSE = "QudL10n.SystemUI.PauseMenu"
CONFIRM = "QudL10n.SystemUI.Confirm"
PROGRESS = "QudL10n.SystemUI.Progress"
NAVIGATION = "QudL10n.WorldExploration.Navigation"
POINT_LABEL = "QudL10n.LOC-006733"
FOUND = "QudL10n.RightPanelLog.LOC-006220"
MOVEMENT = "QudL10n.WorldExploration.MovementMenu"
SEED = "QudL10n.RightPanelLog.LOC-000615"
TARGETS = "QudL10n.CombatDamage.Targeting.PickerLabel"
ASCENT = "QudL10n.LOC-013704"

LITERALS = {
    PAUSE: (
        "Set Checkpoint", "&KSet Checkpoint", "Restore Checkpoint", "&KRestore Checkpoint",
        "Control Mapping", "Options", "Game Info", "Save and Quit", "End Test",
    ),
    CONFIRM: (
        "Are you sure you want to restore your checkpoint?",
        "This saved game predates world seed info.", "It is already daytime.",
        "Are you sure you want to save and quit?", "Are you sure you want to quit?", "Do you want to save first?",
    ),
    PROGRESS: ("Waiting...", "Waiting 100 turns...", "Resting until healed...", "Resting until party healed..."),
    NAVIGATION: (
        "You haven't found any points of interest nearby.", "Go to which point of interest?",
        "There are hostiles nearby!", "world map", "Are you sure you want to go to the world map?",
        "Would you like to walk to the nearest stairway up?", "Would you like to walk to the nearest stairway down?",
        "You cannot examine things while you are enraged.", "You cannot examine things while you are confused.", "Open",
    ),
    TARGETS: ("Move where?", "Attack where?", "Pick Target", "Companion Attack Target",
              "Companion Move To", "Telekinesis", "Conveyor Start", "Conveyor End"),
    ASCENT: ("Select a destination",),
}
STOCK_MOVEMENT = (
    "Move to Square", "Move to Zone Edge", "Move to Point of Interest", "Move Direction Until Stopped",
    "Move Direction One Square", "Attack Direction", "High-Fidelity Matter Recompositer",
    "Matter Recompositer", "Ley Shift", "Recoil", "Charge", "Death From Above", "Juke",
    "{{K|Move to Point of Interest}}",
)
MOVEMENT_SUFFIXES = (" [attack]", " {{W|[attack]}}", " [toggled off]", " [toggled on]", " {{g|[toggled on]}}")
SEED_KEYS = ("Report", "Controls", "Classic", "Daily", "Roleplay", "RoleplayNoCheckpoint", "Tutorial",
             "Wander", "WanderNoCheckpoint")


def add_player_turn(catalog, merged):
    root = ET.fromstring(catalog)
    sources = source_index(merged)
    existing = {(entry.get("Context"), entry.get("ID")) for entry in root.iter("string")}
    navigation_frames = {
        NAVIGATION: ("at", "in", "MissingSite"),
        POINT_LABEL: ("here", "=name= [=annotation=]", "=name= [=explanation=, =direction=]"),
        FOUND: ("Located",),
        "QudL10n.Character.StatusFeedback": ("lost",),
    }
    selected = LITERALS | {MOVEMENT: STOCK_MOVEMENT + MOVEMENT_SUFFIXES, SEED: SEED_KEYS} | navigation_frames
    selected[NAVIGATION] = LITERALS[NAVIGATION] + navigation_frames[NAVIGATION]
    for scope, keys in selected.items():
        for key in keys:
            text = CLEAN.sub("", value(sources[scope, key]))
            label = text.rstrip()
            if (scope, key) in existing or not label or label.count("{{") != label.count("}}"):
                raise ValueError(f"Invalid player-turn localization: {scope}/{key}")
            ET.SubElement(root, "string", Context=scope, ID=key,
                          Value=label + "〔第2轮〕" + text[len(label):], QudL10nScoped="true")
    rows = [f"            [{json.dumps(key)}] = {json.dumps(scope)},"
            for scope, keys in LITERALS.items() if scope != TARGETS for key in keys]
    code = """namespace HallelujahJeff.QudZhWorkshopProbe
{
    internal static class PlayerTurnLabels
    {
        internal static readonly System.Collections.Generic.Dictionary<string, string> Scopes = new()
        {
""" + "\n".join(rows) + """
        };
    }
}
"""
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), code.encode("utf-8")
