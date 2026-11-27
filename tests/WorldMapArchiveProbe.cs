using System;
using System.IO;
using System.Linq;
using ConsoleLib.Console;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyPlayerMuralArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone },
            () => VerifyPlayerMuralPanels(chinese), locale, standaloneOnly: true);
        System.Console.WriteLine("Player mural archive: stock engraving, author identity, sort fallback, and fresh, fixed and dated inscriptions.");
    }

    private static void VerifyPlayerMuralPanels(bool chinese)
    {
        string author = chinese ? "旅人" : "Traveler";
        string authorMarkup = "{{Y|" + author + "}}" + (chinese ? "〔本轮〕" : "");
        var actor = CookbookObject("Mural archive author", authorMarkup);
        actor._BaseID = 41;
        var priorCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = actor };
        var zone = new Zone(3, 1) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        var muralCells = Enumerable.Range(0, 3).Select(x => Location2D.Get(x, 0)).ToList();
        var panels = muralCells.Select((location, index) =>
        {
            var mural = CookbookObject("Mural archive panel " + index, "unengraved panel");
            Cell cell = zone.GetCell(location);
            mural.Physics = new Physics { ParentObject = mural, _CurrentCell = cell };
            mural.AddPart(new SultanMural(), DoRegistration: false);
            mural.AddPart(new Description(), DoRegistration: false);
            cell.Objects.Add(mural);
            return mural;
        }).ToArray();
        var owner = CookbookObject("Mural archive controller", "controller");
        owner.Physics = new Physics { ParentObject = owner, _CurrentCell = zone.GetCell(0, 0) };
        var controller = new PlayerMuralController { ParentObject = owner };
        const string fixedSource = "=name= hiked the salted marshes and came upon the ancient gathering place called Red Rock, where a bevy of snapjaws cooked the sultan a satisfying meal.";
        const string datedSource = "In the month of Nivvun Ut of 189 AR, =name= ascended the trash chutes of Golgotha, victorious and bathed in slime.";
        const string freshChinese = "学者苏丹旅人造访砂砾门，向当地教团讲授光的折射。〔第2轮〕";
        const string freshEnglish = "The scholar-sultan Traveler visited Grit Gate and lectured the monastic order there on the subject of light refraction.";
        const string englishHeading = "The tomb mural depicts a significant event from the life of the sultan:\n\n";
        string fresh = chinese ? freshChinese : freshEnglish;

        string Shown(GameObject item, bool sort = false) => ColorUtility.StripFormatting(GetDisplayNameEvent.GetFor(
            item, item.Render.DisplayName, AsIfKnown: true, NoConfusion: true, BaseOnly: true, ForSort: sort));

        void Engrave(int index, string journal, string inscription, string expectedText)
        {
            var accomplishment = new JournalAccomplishment
            {
                Text = journal, MuralText = inscription, Category = "general", MuralCategory = MuralCategory.VisitsLocation,
            };
            string captured = actor.BaseDisplayName;
            controller.updatePlayerMural(muralCells, accomplishment, index);
            var panel = panels[index];
            string raw = "mural of " + captured;
            Check(panel.Render.DisplayName == raw && panel.GetStringProperty("QudL10nPlayerMuralRaw") == raw
                && panel.GetStringProperty("QudL10nPlayerMuralName") == captured
                && panel.GetIntProperty("QudL10nPlayerMuralSubjectID") == 41
                && panel.GetStringProperty("QudL10nPlayerMuralSubjectBlueprint") == actor.Blueprint
                && accomplishment.MuralText == inscription, "The engraving altered its author, panel identity or journal record.");
            Check(panel.GetIntProperty("_wasEngraved") == 1 && panel.Physics.Category == "visitslocation"
                && panel.Render.Tile == "Walls/sw_mural_visitslocation_" + "lcr"[index] + ".bmp"
                && panel.Render.RenderString == ((char)SultanMuralController.muralAscii["visitslocation"][index]).ToString(),
                "The engraving changed its original panel selection, art or physics.");
            string body = panel.GetPart<Description>()._Short;
            Check((chinese ? body.StartsWith("陵墓壁画记下了苏丹", StringComparison.Ordinal)
                    && body.Contains(expectedText, StringComparison.Ordinal) : body == englishHeading + inscription)
                && !body.Contains("〔第2轮〕") && !body.Contains("=tombInscription="),
                "The native description did not receive the expected inscription: " + body);
            Check(Shown(panel) == (chinese ? author + "壁画" + StatusMark : ColorUtility.StripFormatting(raw))
                && Shown(panel, sort: true) == ColorUtility.StripFormatting(raw),
                "The engraved title did not resolve at the original name outlet: " + Shown(panel));
        }

        try
        {
            XRLCore.Core = core;
            Engrave(1, "You journeyed to Red Rock.", fixedSource,
                chinese ? "来到了名为红岩的古老聚会地。" : "came upon the ancient gathering place called Red Rock");
            Check(panels[0].Render.DisplayName == "unengraved panel" && panels[2].Render.DisplayName == "unengraved panel"
                && panels[0].GetIntProperty("_wasEngraved") == 0 && panels[2].GetIntProperty("_wasEngraved") == 0,
                "Engraving a panel modified either unselected neighbor.");
            Engrave(0, "You journeyed to Golgotha.", datedSource,
                chinese ? "复兴纪元189年尼文·乌特月，" : "In the month of Nivvun Ut of 189 AR,");
            Engrave(2, chinese ? "你前往砂砾门。" : "You journeyed to Grit Gate.", fresh,
                chinese ? "学者苏丹旅人造访砂砾门，向当地教团讲授光的折射。" : freshEnglish);
            string priorTitle = Shown(panels[1]);
            actor.Render.DisplayName = chinese ? "改名的旅人" : "Renamed Traveler";
            Check(Shown(panels[1]) == priorTitle, "Renaming the author changed an engraved title.");
            panels[1].Render.DisplayName = chinese ? "手写标题" : "custom title";
            Check(Shown(panels[1]) == panels[1].Render.DisplayName, "An unrelated player edit was replaced by the engraved title.");
        }
        finally
        {
            XRLCore.Core = priorCore;
        }
    }
}
