"""Stage the reviewed movement fail reasons, prompts and obstacle notices."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN


MOVEMENT = "QudL10n.RightPanelLog.MovementConfirmation"
PANEL = "QudL10n.RightPanelLog.LOC-"
BLOCKED = PANEL + "000837"
REJECTED = PANEL + "014313"
FLEE_NOTICE = ("QudL10n.LOC-014496", "You are fleeing from =target.exactIndefiniteName:reflexive=!")
DROP_OFF_NOTICE = ("QudL10n.LOC-014498", "=actor.Does:drop= =item.exactIndefiniteName= down =destination.exactDefiniteName=.")
PREPARED = "QudL10n.ItemEquipment.PreparedMovement"
SHAFT_FALL = "QudL10n.RightPanelLog.ShaftFall"
SHAFT_JUMP = "QudL10n.WorldExploration.JumpPrompt"
TRAVEL_FAILURES = {
    "QudL10n.ItemEquipment.Interaction.Vehicle": ("You can't do that here.",),
    "QudL10n.ItemEquipment.Interaction.Teleport": (
        "You can only teleport to a place you have seen before!",
        "You may only teleport into an empty square!",
        "There are no places to escape to safely!",
    ),
    "QudL10n.WorldExploration.Obstructions": (
        "The gates are sealed for eternity.",
        "The gates are secured shut until the threat to Omonporch is eliminated.",
    ),
    "QudL10n.ItemEquipment.DeviceFeedback": ("UnresponsiveProjector", "SocketSealed"),
    "QudL10n.Character.CompanionAndImplants": ("StopFlyingOverPit",),
}
MOVEMENT_SCOPES = {MOVEMENT: 8, BLOCKED: 1, PANEL + "000838": 1, PANEL + "000839": 1, PANEL + "000840": 1,
                   REJECTED: 1, PREPARED: 3}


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
    for scope, keys in TRAVEL_FAILURES.items():
        for key in keys:
            text = CLEAN.sub("", value(sources[scope, key]))
            if key == "You may only teleport into an empty square!":
                text = "你只能传送到没有障碍的格子！"
            add(scope, key, text)
    add(MOVEMENT, "MarkedInterrupt", CLEAN.sub("", value(sources["AutoAct Interrupt Message", "MarkedCause"])).replace("=action=", "=autoActDescription="))
    for scope, key in (
        ("QudL10n.RightPanelLog.FlightFailure", "You can't fly underground!"),
        ("QudL10n.LOC-008571", "Fly"), ("QudL10n.LOC-008571", "Fly (=sourceName=)"),
        ("QudL10n.LOC-008571.Source", "Cathedra"),
        *((PANEL + loc, "Statement") for loc in ("001201", "001204", "001209")),
        *(("QudL10n.WorldExploration.PitInspection", raw) for raw in (
            "open air", "craggy ledge", "Ground material splinters and opens onto a void.",
        )),
    ):
        add(scope, key, CLEAN.sub("", value(sources[scope, key])))
    mechanical = ("MechanicalWings FlightSourceDescription", "Mechanical Wings")
    add(*mechanical, CLEAN.sub("", value(sources[mechanical])), mark=False)
    for scope, key in sources:
        if scope in {SHAFT_FALL, SHAFT_JUMP}:
            add(scope, key, CLEAN.sub("", value(sources[scope, key])).replace("嶙峋的岩架", "嶙峋的崖沿"))
    # The game inserts the directional word into complete sentences.
    upward = ("direction.expanded (U)", "up")
    add(*upward, CLEAN.sub("", value(sources[upward])), mark=False)
    for who, key in (
        ("Self", "You widen your mouth in preparation to move =dirward=."),
        ("Other", "=subject.T's= mouth widens!"),
        ("Other", "=subject.T's= mouth widens and extrudes a mountain of stomach!"),
    ):
        localized = CLEAN.sub("", value(sources[f"QudNativeReview SlowDangerousMovement PrepMessage{who}", key]))
        # The stock path substitutes the direction before invoking its native variable replacer.
        add(PREPARED, key, localized.replace("=dirward|reviewZhSnapshotDirection=", "=dirward=")
            .replace("=subject.name:withTitles=", "=subject.name:withTitles|reviewZhWithoutMark="))
    source_token = "=source.exactIndefiniteName="
    for key, position in (("InPath", "in"), ("NearPath", "near")):
        localized = CLEAN.sub("", value(sources["QudL10n.LOC-014340", f"you are {position} the path of {source_token}"]))
        add(PREPARED, key, localized.replace(f" {source_token} ", "=source="), mark=False)
    flee = CLEAN.sub("", value(sources[FLEE_NOTICE]))
    add(*FLEE_NOTICE, flee.replace("=target.exactIndefiniteName:reflexive|reviewZhReference=",
                                  "=targetName|reviewZhReference|reviewZhWithoutMark="))
    drop = CLEAN.sub("", value(sources[DROP_OFF_NOTICE]))
    add(*DROP_OFF_NOTICE, drop.replace("=actor.name=", "=actor=")
        .replace("=item.name=", "=item|reviewZhReference=").replace("=destination.name=", "=destination|reviewZhReference="))
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
