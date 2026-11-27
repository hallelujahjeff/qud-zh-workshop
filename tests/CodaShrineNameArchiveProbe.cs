using System.Collections.Generic;
using System.IO;
using Console = System.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Core;
using XRL.Collections;
using XRL.World;
using XRL.World.ZoneBuilders;

internal static partial class QuestPreviewProbe
{
    private static void VerifyCodaShrineNameArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var saved = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string> { ["CodaStatueMaterial"] = "Gold" };
        core.Game.Player = new GamePlayer();
        core.Game.RegisteredEvents = EventRegistry.Get();
        var sultan = CookbookObject("FixtureCodaSultan", "Ione");
        sultan.SetIntProperty("ProperNoun", 1);
        sultan._BaseID = 24001;
        sultan.Render.Tile = "fixture/sultan";
        var shrine = CookbookObject("Coda Player Statue", "fixture statue");
        var zone = new VillageCoda();
        var coda = new CodaSystem { Sultan = sultan };
        core.Game.Systems = new List<IGameSystem> { coda };
        AccessTools.DeclaredField(typeof(VillageCoda), "_System").SetValue(zone, coda);
        string Display(string basis, bool sort = false)
            => GetDisplayNameEvent.GetFor(shrine, basis, AsIfKnown: true, ForSort: sort, WithoutTitles: true, BaseOnly: true);
        try
        {
            XRLCore.Core = core;
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                zone.SetStatueVisuals(shrine);
                const string raw = "shrine to Ione";
                Check(shrine.Render.DisplayName == raw && shrine.Render.Tile == sultan.Render.Tile
                    && shrine.Render.ColorString == "&W" && shrine.Render.DetailColor == "w"
                    && shrine.GetStringProperty(CodaShrineName.Raw) == raw && shrine.GetStringProperty(CodaShrineName.Name) == "Ione"
                    && shrine.GetIntProperty(CodaShrineName.Source) == sultan._BaseID,
                    "The native Coda statue lost its stored raw name, sultan link or original visuals.");
                Check(Display(raw) == (chinese ? "Ione神龛" : raw) && Display(raw, sort: true) == raw,
                    "The Coda shrine display used the wrong source name or changed its sort identity.");

                shrine.Render.DisplayName = "shrine to another player";
                Check(Display(shrine.Render.DisplayName) == "shrine to another player",
                    "A player-authored Coda shrine name was replaced by the stored original display.");
            }, locale, standaloneOnly: true);
        }
        finally
        {
            XRLCore.Core = saved;
        }
        Console.WriteLine("Archived Coda shrine name: original statue generation, saved display provenance, visuals and renamed fallback.");
    }
}
