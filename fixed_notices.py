"""Reuse verified fixed-message rules and resources in the single-file Harmony preview."""

from collections import defaultdict
import json
from pathlib import Path
from xml.etree import ElementTree as ET

from quest_catalog import read_catalogs


SCOPE = "HallelujahJeff.QudZh.Fixed"
DESTINATIONS = {
    "XRL.UI.Popup::Show",
    "XRL.Messages.MessageQueue::AddPlayerMessage",
    "XRL.World.IComponent`1::AddPlayerMessage",
    ".Extensions::ShowSuccess",
    "XRL.UI.Popup::ShowSpace",
    "XRL.World.Capabilities.AutoAct::Interrupt",
    "XRL.CheckpointingSystem::ShowDeathMessage",
    "XRL.UI.Popup::ShowBlock",
    "XRL.World.IComponent`1::EmitMessage",
    "XRL.UI.Popup::ShowAsync",
}
MESSAGE_PARAMETERS = {"Message", "Msg", "Because", "message"}


def literal(expression):
    try:
        return json.loads(expression)
    except json.JSONDecodeError:
        return None


def collect_rules(release: Path, audit: Path):
    panel, _ = read_catalogs(release)
    table = {(row.get("Context"), row.get("ID")): row.get("Value") or row.text for row in panel.iter("string")}
    build = json.loads((release / "build.json").read_text(encoding="utf-8-sig"))
    rules = []
    skipped = {}
    sites = set()
    calls = set()
    with audit.open(encoding="utf-8") as source:
        for line in source:
            row = json.loads(line)
            site = row["id"]
            if site not in build["implemented"] or row.get("design", {}).get("strategy") != "static_lookup":
                continue
            if row["opcode"] != "call" or row["destination"] not in DESTINATIONS:
                raise ValueError(f"Unsupported fixed notice consumer: {site}")
            text = row["design"]["id"]
            arguments = row["source_contract"]["specified_arguments"]
            message = [arg["parameter_index"] for arg in arguments
                       if arg["parameter"] in MESSAGE_PARAMETERS and arg["type"] == "System.String"
                       and literal(arg["expression"]) == text]
            if (not message and row["destination"] == ".Extensions::ShowSuccess"
                    and row["destination_parameters"] == ["Object", "Message", "Log"]
                    and row["source_contract"]["receiver_expression"] is None
                    and len(arguments) == 1 and arguments[0]["parameter"] == "Object"
                    and literal(arguments[0]["expression"]) == text):
                # The source audit counted the implicit receiver as the first supplied argument.
                # The original static extension's string parameter is argument 1.
                message = [1]
            if len(message) != 1:
                skipped[site] = "argument"
                continue
            keys = build["implemented"][site]["keys"]
            if len(keys) != 1 or keys[0][1] != text:
                skipped[site] = "specialized"
                continue
            if site in sites or (row["token"], row["il_offset"]) in calls:
                raise ValueError(f"Duplicate fixed notice rule: {site}")
            value = table[tuple(keys[0])]
            if not value:
                raise ValueError(f"Missing fixed notice translation: {site}")
            caller = row["caller"].removeprefix(".")
            rules.append((row["token"], row["destination_token"], row["il_offset"], message[0],
                          caller, site, text, value))
            sites.add(site)
            calls.add((row["token"], row["il_offset"]))
    if not rules:
        raise ValueError("The release has no fixed notice rules matching this audit.")
    return rules, skipped


def generate(release, audit, catalog):
    rules, skipped = collect_rules(release, audit)
    values = defaultdict(set)
    for caller, destination, _, argument, _, _, text, value in rules:
        values[caller, destination, argument, text].add(value)

    root = ET.fromstring(catalog)
    lines = ["namespace HallelujahJeff.QudZhWorkshopProbe", "{", "    internal static class FixedNoticeRules",
             "    {", "        internal static readonly FixedNoticeRule[] Entries =", "        {"]
    for caller, destination, offset, argument, name, site, text, value in rules:
        args = ", ".join(json.dumps(part, ensure_ascii=False) for part in (name, site, text))
        uniform = str(len(values[caller, destination, argument, text]) == 1).lower()
        lines.append(f"            new FixedNoticeRule({caller}, {destination}, {offset}, {argument}, {uniform}, {args}),")
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{site}", Value=value)
    lines.extend(["        };",
                  "        internal static readonly System.Collections.Generic.Dictionary<string, string> Excluded =",
                  "            new System.Collections.Generic.Dictionary<string, string>", "            {"])
    for site, reason in sorted(skipped.items()):
        lines.append(f'                ["{site}"] = "{reason}",')
    lines.extend(["            };", "    }", "}", ""])
    ET.indent(root, space="  ")
    return "\n".join(lines).encode("utf-8"), ET.tostring(root, encoding="utf-8", xml_declaration=True), len(rules)
