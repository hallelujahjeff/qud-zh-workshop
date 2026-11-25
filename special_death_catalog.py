"""Stage reviewed special causes at the shared death display boundary."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK


SCOPE = "QudL10n.RightPanelLog.DeathReason.Special"
SPECIAL = "QudL10n.RightPanelLog.SpecialDeath"
DAMAGE = "QudL10n.RightPanelLog.LegacyDamage"
ROCKS = {(DAMAGE, "FallingRocks." + kind) for kind in ("Fragment", "Positive", "Zero")}
WAVEFORM = {(DAMAGE, "Waveform." + kind) for kind in ("Fragment", "Positive", "Zero")}
DAMAGE_FRAMES = {(DAMAGE, source + "." + kind)
                 for source in ("Cryokinesis", "Pyrokinesis", "Flames", "FlamingWeapon", "FlamingExamine", "Steam", "AcidJet")
                 for kind in ("Fragment", "Positive", "Zero")}
FIXED = {
    "You were destroyed": "Destroyed",
    "You were obliterated": "Obliterated",
    "Your mind winked out of existence.": "MindWinked",
    "You were crushed under the weight of a thousand suns.": "NeutronExplosion",
    "You exploded.": "Explosion",
    "Your heart stopped.": "Heart.Single",
    "Your hearts stopped.": "Heart.Multiple",
    "You violated the Pauli exclusion principle.": "Pauli",
    "Your dream collapsed.": "Dream",
    "You were vaporized.": "Vaporized",
    "You cooled into a block of shale.": "Shale",
    "You were stepped on.": "Trampled",
    "You dissipated.": "Dissipated",
    ("You had a dream, which was not all a dream. The bright sun was extinguish'd, "
     "and the stars did wander darkling in the eternal space."): "DarkenedStars",
    "You experienced a lack of existential support.": "ExistentialSupport",
    "You were cancelled from existence.": "Annihilated",
    "Faded from existence.": "Faded",
    "You broke apart.": "BrokeApart",
}
NATIVE = {
    "Phasing Into Walls Die Reason": "You violated the Pauli exclusion principle.",
    "WakingDream death by collapse (second person)": "Your dream collapsed.",
    "Temporary - Death Reason": "Faded from existence.",
    "DoubleContainer BeforeDeath": "You broke apart.",
    "Stomach died of thirst": "You died of thirst.",
}
OTHER = {
    "You died of thirst.": ("QudL10n.RightPanelLog.Thirst", "Death"),
    "You were crushed by falling rocks.": (DAMAGE, "FallingRocks.Death"),
    "You fell apart.": ("QudL10n.CombatDamage.Death", "Collapse"),
    "You were reduced to dust.": ("QudL10n.RightPanelLog.Rusted", "Death"),
    "You froze.": ("QudL10n.RightPanelLog.LiquidFreezeReason", "Frozen"),
    "@RealityFailure": ("QudL10n.CombatDamage.Death", "RealityFailure"),
    "@MassMind": ("QudL10n.CombatDamage.Death", "MassMind"),
    "@EncodedPsyche": ("QudL10n.CombatDamage.Death", "EncodedPsyche"),
}
TARGETED = ("Head", "VitalAnatomy", "Stone")
DEVICES = ("capacitor", "clockwork", "flywheel", "fusion reactor", "micro-fusion reactor")


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    entries = {key: (SPECIAL, slot) for key, slot in FIXED.items()}
    entries.update(OTHER)
    entries.update({"@" + key: (SPECIAL, key) for key in TARGETED})
    entries.update({f"Your {name} failed catastrophically.": (SPECIAL, f"Device.{name}") for name in DEVICES})
    for context, raw in NATIVE.items():
        for resource in (inputs, existing):
            node = resource.get((context, raw))
            if node is not None:
                alias = CLEAN.sub("", value(node))
                if alias and "=" not in alias:
                    entries[alias] = entries[raw]
                    entries[alias + MARK] = entries[raw]
    scoped = {(SCOPE, raw): source for raw, source in entries.items()}
    scoped.update({key: key for key in ROCKS | WAVEFORM | DAMAGE_FRAMES})
    for (scope, raw), source in sorted(scoped.items()):
        if (scope, raw) in existing:
            raise ValueError(f"Duplicate special death translation: {raw}")
        frame = CLEAN.sub("", value(inputs[source]))
        if raw == "@EncodedPsyche":
            frame = frame.replace("=source=心灵", "=source=的心灵")
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=frame + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
