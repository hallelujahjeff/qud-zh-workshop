"""Build reviewed ability notices and bind each static warning to its stock producer."""

import csv
import hashlib
import json
from pathlib import Path
import re
from xml.etree import ElementTree as ET

from .ability_status_catalog import SCOPE
from .quest_catalog import CLEAN, read_catalogs


WARNING_CONTEXT = "QudL10n.Character.AbilityWarning"
NATIVE_FILE = "Strings.NativeTemplateReview.zh.xml"
NATIVE_CONTEXTS = {
    "Ability bar, skill cooldown update",
    "AbilityManagerScreen Cooldown Remaining",
    "AbilityManagerScreen HandleRebind AlreadyAbilityPicker",
    "AbilityManagerScreen HandleRebind AlreadySystemMenu",
    "AbilityManagerScreen HandleRebind PressTheKeyToBind",
    "AbilityManagerScreen HandleRemoveBindAsync AreYouSure",
    "AbilityManagerScreen Search No Match",
    "AbilityManagerScreen Type: ClassDisplayName",
    "ActivatedAbilities - Gained new ability",
    "ActivatedAbilityEntry cant be used",
    "ActivatedAbilityEntry cant be used - cooldown",
    "GetCooldownEvent Willpower Adjustment Reason",
    "Replacer =ActivatedAbilityEntry.cooldown.rounds=",
}
TUTORIAL_APPENDIX = (
    "ActivatedAbilities - Gained new ability - Hasn't used ability menu much appendix",
    "(press =commandKey:CmdAbilities= to use activated abilities)",
)
STOCK_TOKEN = re.compile(r"SemanticSources/(06[0-9A-F]{6})\.cs(?::\d+)?")


def generate(release, native_review, catalog, language_fixture=None):
    panel, native = read_catalogs(release)
    overlay = ET.fromstring(catalog)
    authored = {(row.get("Context"), row.get("ID")): row.get("Value") or row.text
                for source in (panel, native) for row in source.iter("string")}
    installed = json.loads((native_review / "render-audit/last-installed-audit.json").read_text(encoding="utf-8-sig"))
    native_data = (native_review / NATIVE_FILE).read_bytes()
    if hashlib.sha256(native_data).hexdigest() != installed["inputs"][NATIVE_FILE]:
        raise ValueError("Ability lifecycle resources do not match the verified native strings catalog.")

    def add(context, key, value, revised=False):
        if not value or CLEAN.search(value):
            raise ValueError(f"Invalid reviewed ability notification: {context}/{key}")
        ET.SubElement(overlay, "string", Context=context, ID=key, Value=value + ("〔第2轮〕" if revised else ""))

    def scoped(key, value, revised=False):
        add(SCOPE, f"{SCOPE}:{key}", value, revised)

    found = set()
    for row in ET.fromstring(native_data).iter("string"):
        context, raw = row.get("Context"), row.get("ID")
        if context not in NATIVE_CONTEXTS:
            continue
        if context in found or not raw:
            raise ValueError(f"Ambiguous native ability context: {context}")
        value = row.get("Value") or row.text or ""
        # The preview's ability and category replacers already return unmarked text.
        value = value.replace("|reviewZhWithoutMark", "")
        add(context, raw, value)
        found.add(context)
    if found != NATIVE_CONTEXTS:
        raise ValueError("The verified game UI notices are incomplete.")

    scoped("HudEmptyAbility", authored["QudL10n.SystemUI.ControlLabels", " <none>"])
    for raw in ("You can only prowl at night.", "You've already prowled tonight."):
        scoped("Disabled:" + raw, authored["QudL10n.RightPanelLog.Ability.NocturnalApex", raw])
    for key in ("Longer", "Shorter", "LongerPercent", "ShorterPercent", "Minimum"):
        scoped("Cooldown:" + key, authored["QudL10n.Character.AbilityCooldown", key])
    for key in ("Enabled", "Disabled"):
        scoped("Toggle:" + key, authored["QudL10n.RightPanelLog.LOC-000880", key])
    scoped("Refreshed:Ability", authored["QudL10n.RightPanelLog.LOC-003385", "Ready"])

    inventory = json.loads((native_review / "inventory-summary.json").read_text(encoding="utf-8-sig"))
    base = ET.parse((language_fixture or Path(inventory["translation_mod"])) / "Strings.xml").getroot()
    appendix = [node for node in base.iter("string") if (node.get("Context"), node.get("ID")) == TUTORIAL_APPENDIX]
    if len(appendix) != 1 or "=commandKey:CmdAbilities=" not in (appendix[0].get("Value") or appendix[0].text or ""):
        raise ValueError("The original ability tutorial appendix is missing its reviewed key binding.")
    scoped("AbilityMenuUnbound", "（主动能力菜单{{K|尚未绑定快捷键}}）")

    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    verified = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != verified["xml_sha256"]:
        raise ValueError("Ability warning coverage does not match the verified archive.")
    with (release / "LOC状态清单.csv").open(encoding="utf-8-sig", newline="") as stream:
        locs = {row["LOC 编号"]: row for row in csv.DictReader(stream)}
    rules = []
    self_target = []
    for loc, entry in coverage["outside_round2"].items():
        for context, raw in entry.get("keys", ()):
            if context != WARNING_CONTEXT:
                continue
            row = locs[loc]
            match = STOCK_TOKEN.fullmatch(row["来源文件与行号"])
            if not match or row["调用或输出"] != entry["caller"]:
                raise ValueError(f"No stock ability warning method identity for {loc}")
            token, = match.groups()
            if raw == "ConfirmSelfTarget":
                self_target.append(token)
            else:
                rules.append((token, loc, raw))
                paralysis = loc == "LOC-014640"
                scoped("Warning:" + loc, "你麻痹了，无法移动！" if paralysis else authored[context, raw], revised=paralysis)
    if len(rules) != 21 or len(self_target) != 2:
        raise ValueError("The ability warning inventory is incomplete.")
    scoped("ConfirmSelfTarget", authored[WARNING_CONTEXT, "ConfirmSelfTarget"])
    declarations = "\n".join(
        f"            (0x{token}, {json.dumps(loc)}, {json.dumps(raw)})," for token, loc, raw in rules
    )
    target_tokens = ", ".join(f"0x{token}" for token in self_target)
    source = f"""namespace HallelujahJeff.QudZhWorkshopProbe
{{
    internal static partial class AbilityWarningPatch
    {{
        private static readonly (int Token, string Loc, string Source)[] Archive = new[]
        {{
{declarations}
        }};
        private static readonly int[] SelfTargetTokens = {{ {target_tokens} }};
    }}
}}
"""
    return ET.tostring(overlay, encoding="utf-8", xml_declaration=True), source.encode("utf-8"), len(rules), len(self_target)
