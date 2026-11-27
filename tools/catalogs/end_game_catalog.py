"""Use one reviewed set of ending captions for the credits and summary."""

from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN
from .status_notice_catalog import MARK

ENDING = "QudL10n.RightPanelLog.EndGame.Cause"
EXIT = "QudL10n.RightPanelLog.Game.DeathReason"
CULT = "QudL10n.DialogueFaction.CodaFaction"
CONFIRM = "EndGame Confirmation Prompt"
CLASSIC = "QudL10n.Results.LegacySummary"
ACHIEVEMENT = "QudL10n.Results.Achievement."
SAVE_RESULT = ("QudL10n.RightPanelLog.LOC-006377", "QudL10n.RightPanelLog.LOC-006378")
SCOREBOARD = "QudL10n.Results.LegacyScoreboard"
SAVED_RUN = "QudL10n.Results.SavedRun"
LEADERBOARD = "QudL10n.Results.Leaderboard"
MODERN_SCORE = ("HighScoresScreen ", "HighScoreScreen ", "HighScoresRow - ")
THIN_WORLD_JOURNAL = "QudL10n.QuestJournal.ThinWorld"
THIN_WORLD_CONSOLE = "QudL10n.Results.ThinWorldConsole"
SCORE_TITLE = "=leaderboard|upper= =friendsOnly.if:(friends only)="
RETIRE_SOURCES = {
    "You ended the game.": "Ended",
    "You crossed into Brightsheol.": "Brightsheol",
    "Your mind winked out of existence.": "MindWinked",
}
BRIGHTSHEOL = (
    ("QudL10n.Results.EndingPrompt", "Crossing into Brightsheol will retire your character. Are you sure you want to do it? Type 'CROSS' to confirm."),
    (THIN_WORLD_JOURNAL, "You crossed into Brightsheol."),
)


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")) for node in root.iter("string")}
    inputs = source_index(merged)
    captions = {raw: CLEAN.sub("", value(node)) for (scope, raw), node in inputs.items() if scope == ENDING}
    if len(captions) != 22:
        raise ValueError(f"Expected 22 reviewed ending captions, found {len(captions)}.")
    normalized = {raw.replace("launched  yourself", "launched yourself"): raw for raw in captions}
    if len(normalized) != len(captions):
        raise ValueError("Ending caption aliases are ambiguous.")
    legacy = {key: captions[normalized[key[1]]] for key in inputs
              if key[0].startswith(("GameSummary Ultimate ", "GameSummary NonUltimate "))}
    if len(legacy) != 20:
        raise ValueError(f"Expected 20 original summary branches, found {len(legacy)}.")

    entries = {(ENDING, raw): text for raw, text in captions.items()}
    entries.update(legacy)
    achievement_keys = {key for key in inputs if key[0].startswith(ACHIEVEMENT)}
    names = {scope.removeprefix(ACHIEVEMENT + "Name.") for scope, _ in achievement_keys
             if scope.startswith(ACHIEVEMENT + "Name.")}
    descriptions = {scope.removeprefix(ACHIEVEMENT + "Description.") for scope, _ in achievement_keys
                    if scope.startswith(ACHIEVEMENT + "Description.")}
    notifications = {(ACHIEVEMENT + "Notification", caption) for caption in ("Achievement progress.", "Achievement unlocked!")}
    if len(names) != 150 or names != descriptions or len(achievement_keys) != 302 or not notifications <= achievement_keys:
        raise ValueError("Expected the paired stock achievement titles and descriptions and both notification captions.")
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in achievement_keys})
    entries.update({(EXIT, raw): CLEAN.sub("", value(inputs["QudL10n.RightPanelLog.SpecialDeath", key]))
                    for raw, key in RETIRE_SOURCES.items()})
    reviewed = (*BRIGHTSHEOL, (CULT, "Cult of =player="), (CONFIRM, "End game?"),
                (CONFIRM, "End game?\n\nType =confirmation= to confirm."),
                *((scope, "Result") for scope in SAVE_RESULT), *(key for key in inputs if key[0] == CLASSIC))
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in reviewed})
    for (scope, raw), node in inputs.items():
        if scope in {THIN_WORLD_JOURNAL, THIN_WORLD_CONSOLE, "ThinWorld ZoneFactory DisplayName"}:
            entries[scope, raw] = CLEAN.sub("", value(node)).replace("瑞舍夫", "雷谢夫").replace("亮界之门", "明暗界之门")
    score_keys = {key for key in inputs if key[0] in {SCOREBOARD, SAVED_RUN, LEADERBOARD}
                  or key[0].startswith(MODERN_SCORE) or key[0] == "Core GameEnd Level"}
    entries.update({key: CLEAN.sub("", value(inputs[key])) for key in score_keys if key not in existing})
    entries.update({
        (LEADERBOARD, "daily.Period"): "=year= 年第 =number= 天",
        (LEADERBOARD, "weekly.Period"): "=year= 年第 =number= 周",
        (LEADERBOARD, "Unknown"): "未知榜单 =id=",
    })
    for key in score_keys:
        if key[0] == "HighScoresScreen HandleDelete AreYouSure" and key in entries:
            entries[key] = entries[key].replace("=highscore=", "=highscore|reviewZhWithoutMark=")
    if ("", SCORE_TITLE) not in existing:
        title = CLEAN.sub("", value(inputs["", SCORE_TITLE]))
        ET.SubElement(root, "string", Context="", ID=SCORE_TITLE, Value=title + MARK,
                      QudL10nScoped="true", QudNativeContextless="true")
    if sum(scope == CLASSIC for scope, raw in entries) != 5:
        raise ValueError("Expected five reviewed classic summary labels.")
    for (scope, raw), text in sorted(entries.items()):
        if (scope, raw) in existing:
            raise ValueError(f"Duplicate ending entry: {scope} / {raw}")
        marked = text[:-3] + MARK + " &C" if scope == CLASSIC and text.endswith(" &C") else text + MARK
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=marked, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
