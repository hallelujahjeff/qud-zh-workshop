"""Generate the reviewed missile text frames and stack-safe stock spans."""

import csv
import json
from pathlib import Path
from xml.etree import ElementTree as ET

from .numeric_notices import SLOT
from .quest_catalog import CLEAN, read_catalogs


SCOPE = "HallelujahJeff.QudZh.Missile"
TARGETING = "QudL10n.CombatDamage.Targeting"
STRATEGY = "localized_missile_hit_branch"
MENTAL = ", but your mental attack has no effect"


def roles(message, bindings):
    source, target, direction = "None", "None", "None"
    if "source" in bindings:
        if message.startswith("text + ") or 'Grammar.MakePossessive (text)' in message:
            source = "MessageOrigin"
        elif 'Attacker.GetVerb' in message or 'Attacker.Poss' in message:
            source = "Attacker"
        elif 'Owner.Does' in message:
            source = "Owner"
        else:
            raise ValueError(f"Missing source role in {message}")
    if "target" in bindings:
        target = ("SelfOrigin" if "Defender == MessageAsFrom" in message else
                  "SelfOwner" if "Defender == Owner" in message else "Actor")
    if "location" in bindings:
        if 'The.Player.DescribeDirection' in message:
            direction = "PlayerTowardOwner"
        elif 'Defender.DescribeDirection' in message:
            direction = "DefenderTowardOwner"
        elif 'Owner.DescribeDirectionToward' in message:
            direction = "OwnerTowardDefender"
        else:
            raise ValueError(f"Missing direction role in {message}")
    fields = {
        "ammo": "Ammo", "projectile": "Projectile", "ownedAmmo": "OwnedAmmo", "critical": "Critical",
        "outcome": "Outcome", "penetrations": "Penetrations", "damage": "Damage",
    }
    return (source, target, direction, [name for role, name in fields.items() if role in bindings])


def generate(release, audit, catalog):
    panel, native = read_catalogs(release)
    table = {(row.get("Context"), row.get("ID")): row.get("Value") or row.text for row in panel.iter("string")}
    entries = json.loads((release / "build.json").read_text(encoding="utf-8-sig"))["implemented"]
    confirmed = {entry["site"]: entry["installed_keys_in_method"]
                 for entry in json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))["entries"]
                 if entry["strategy"] == STRATEGY and entry["status"] == "existing_confirmed_round2"}
    native_table = {(row.get("Context"), row.get("ID")): row.get("Value") or row.text for row in native.iter("string")}
    with Path(__file__).with_name("missile_layout.csv").open(encoding="utf-8", newline="") as source:
        spans = {int(row["call"], 16): (int(row["start"], 16), int(row["end"], 16)) for row in csv.DictReader(source)}
    root = ET.fromstring(catalog)

    def add(key, value, revised=False):
        if not value or CLEAN.search(value):
            raise ValueError(f"Unusable missile text: {key}")
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}", Value=value + "〔第2轮〕" if revised else value)

    rules = {}
    with audit.open(encoding="utf-8") as source:
        for line in source:
            row = json.loads(line)
            site = row["id"]
            design = row.get("design", {})
            offset = row["il_offset"]
            if design.get("strategy") != STRATEGY or (site not in entries and (site not in confirmed or offset not in spans)):
                continue
            if row["token"] != 0x0600B131 or row["opcode"] != "call" or offset not in spans or offset in rules:
                raise ValueError(f"Unexpected missile message route: {site}")
            if site in entries:
                key, = entries[site]["keys"]
                value = table[tuple(key)]
            else:
                self_text, target_text = (native_table[tuple(key)] for key in confirmed[site])
                value = target_text.replace("=target.exactDefiniteName|reviewZhReference=", "=target=")
                if value.replace("=target=", "自己") != self_text:
                    raise ValueError(f"Cannot share the visible target and self templates: {site}")
            bindings = set(design["arguments"])
            if set(SLOT.findall(value)) != bindings:
                raise ValueError(f"Mismatch in missile template bindings: {site}")
            message, = (arg["expression"] for arg in row["source_contract"]["specified_arguments"] if arg["parameter"] == "Msg")
            actor, target, direction, fields = roles(message, bindings)
            start, end = spans[offset]
            flags = " | ".join("MissileFields." + field for field in fields) or "MissileFields.None"
            rules[offset] = (f'            new MissileRule(0x{start:04X}, 0x{end:04X}, 0x{offset:04X}, '
                             f'0x{row["destination_token"]:08X}, "{site}", MissileSource.{actor}, MissileTarget.{target}, '
                             f'MissileDirection.{direction}, {flags}),')
            armor_subject = offset in {0x0634, 0x0708}
            if armor_subject:
                prefix = "=source=用=ammo=没能穿透"
                if not value.startswith(prefix):
                    raise ValueError(f"Unexpected armor failure sentence: {site}")
                value = "=source=的=ammo=没能穿透" + value.removeprefix(prefix)
            add(site, value, revised=armor_subject or site not in entries)
    if set(spans) != rules.keys():
        raise ValueError("The reviewed release and checked stock missile span table have different routes.")
    add("MentalShield", table["QudL10n.RightPanelLog.MissileOutcome", MENTAL])
    # This stock producer has only English singular and plural forms and carries no names.
    add("Grapple", "，但仍然挂住了")
    mark = "〔第2轮〕"
    for suffix in ("367", "373", "379", "385", "391", "397", "403"):
        context, key = f"QudL10n.RightPanelLog.LOC-004{suffix}", "Projectile pass-by"
        ET.SubElement(root, "string", Context=context, ID=key, Value=CLEAN.sub("", table[context, key]) + mark, QudL10nScoped="true")
    motion_scope = "QudL10n.RightPanelLog.ProjectilePassBy"
    for (context, key), text in table.items():
        if context == motion_scope:
            ET.SubElement(root, "string", Context=context, ID=key, Value=CLEAN.sub("", text), QudL10nScoped="true")
    wild_scope = "QudL10n.LOC-004366"
    wild_player = "Your shot goes wild!"
    wild_other = "=sourcePossessive= shot goes wild!"
    ET.SubElement(root, "string", Context=wild_scope, ID=wild_player, Value=CLEAN.sub("", native_table[wild_scope, wild_player]) + mark,
                  QudL10nScoped="true")
    ET.SubElement(root, "string", Context=wild_scope, ID=wild_other, Value="=attacker=这一击打偏了！" + mark, QudL10nScoped="true")
    targeting = {raw: CLEAN.sub("", text) for (context, raw), text in table.items() if context == TARGETING}
    if len(targeting) != 38 or not targeting["Cooldown"]:
        raise ValueError("The reviewed missile targeting table has changed.")
    targeting[" {{K||"] = " {{K|"
    for raw, text in sorted(targeting.items()):
        label = text.rstrip()
        ET.SubElement(root, "string", Context=TARGETING, ID=raw, Value=label + "〔第2轮〕" + text[len(label):],
                      QudL10nScoped="true")
    source = ["namespace HallelujahJeff.QudZhWorkshopProbe", "{", "    internal static class MissileRules",
              "    {", "        internal static readonly MissileRule[] Entries =", "        {"]
    source.extend(rules[offset] for offset in sorted(rules))
    source.extend(["        };", "        internal static readonly string[] TargetingKeys =", "        {"])
    source.extend(f"            {json.dumps(raw)}," for raw in sorted(targeting.keys() - {"Cooldown"}))
    source.extend(["        };", "    }", "}", ""])
    ET.indent(root, space="  ")
    return "\n".join(source).encode("utf-8"), ET.tostring(root, encoding="utf-8", xml_declaration=True), len(rules)
