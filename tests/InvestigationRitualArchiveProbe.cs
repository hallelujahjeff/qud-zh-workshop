using System.Collections.Generic;
using System.IO;
using System.Linq;
using Console = System.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private sealed class ReviewedMotiveFixture : JournalObservation
    {
        public override string GetShortText() => "{{G|动机摘要}}";
    }

    private static void VerifyInvestigationRitualArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var saved = (XRLCore.Core, ConversationUI.CurrentConversation, ConversationUI.Speaker,
            ConversationUI.LastChoice, JournalAPI.Observations);
        try
        {
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            core.Game.ObjectGameState = new Dictionary<string, object> { ["KithAndKinGameState"] = new KithAndKinGameState() };
            XRLCore.Core = core;
            ConversationUI.CurrentConversation = new Conversation { ID = "Neelahind" };
            ConversationUI.Speaker = CookbookObject("FixtureHermitOathSpeaker", "fixture speaker");
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                VerifyInvestigationAccusation(chinese);
                VerifyInvestigationMotiveChoice(chinese);
                VerifyHermitOathAddress(chinese);
            }, locale, standaloneOnly: true);
        }
        finally
        {
            (XRLCore.Core, ConversationUI.CurrentConversation, ConversationUI.Speaker,
                ConversationUI.LastChoice, JournalAPI.Observations) = saved;
        }
    }

    private static void VerifyInvestigationAccusation(bool chinese)
    {
        var state = ConversationUI.CurrentConversation.State;
        foreach (var (first, second, shownPair, shownMotive) in new[]
        {
            ("trade", "trade", "交易", "交易"),
            ("craft", "illness", "工艺与疾病", "疾病"),
            ("violence", "fixture and extra", "暴力与fixture and extra", "fixture and extra"),
        })
        {
            var circumstance = new JournalObservation { Attributes = new List<string> { "influence:" + first } };
            var motive = new JournalObservation { Attributes = new List<string> { "influence:" + second, "motive:keh" } };
            state["Circumstance"] = circumstance;
            state["Motive"] = motive;
            using var text = TextBuilder.Get("=all.influence= | =motive.influence= | =thief.name=");
            new KithAndKinAccusation().HandleEvent(new PrepareTextEvent { Text = text });
            string pair = chinese ? shownPair : first == second ? first : first + " and " + second;
            string expectedMotive = chinese ? shownMotive : second;
            Check(text.ToString().StartsWith(pair + " | " + expectedMotive + " | ")
                && !text.ToString().Contains("=thief.name=") && circumstance.Attributes.Single() == "influence:" + first
                && motive.Attributes.Contains("influence:" + second) && motive.Attributes.Contains("motive:keh"),
                "The accusation changed the original keys or lost an influence or suspect display argument.");
        }
        Console.WriteLine("Archived accusation influences: original PrepareText slots, matching and mixed pairs, and custom/English fallback.");
    }

    private static void VerifyInvestigationMotiveChoice(bool chinese)
    {
        const string key = "I found a bloody arrow on the paths of Bey Lah. Its fletching resembles the ones in Hindriarch Keh's quiver.";
        string message = Strings._S("KithAndKinGameState MotiveEvidence Keh ItemClue 1", key);
        var observed = new JournalObservation { ID = "motive-native", Text = message, Revealed = true,
            Attributes = new List<string> { "hindrenclue", "motive:keh" } };
        var reviewed = new ReviewedMotiveFixture { ID = "motive-short", Text = "authored raw note", Revealed = true,
            Attributes = new List<string> { "hindrenclue", "motive:esk" } };
        var unseen = new JournalObservation { ID = "motive-unknown", Text = "hidden fixture motive", Revealed = false,
            Attributes = new List<string> { "hindrenclue", "motive:kese" } };
        JournalAPI.Observations = new List<JournalObservation> { observed, unseen, reviewed };
        var node = new Node { ID = "KithAndKinMotive" };
        var blueprint = new ConversationXMLBlueprint { Name = "Choice", ID = "fixture-motive", Text = "fallback" };
        blueprint["GotoID"] = "KithAndKinAccusation";
        var part = new KithAndKinMotive { Blueprint = blueprint, ParentElement = node };
        part.Awake();
        Check(node.Elements.Select(choice => choice.ID).SequenceEqual(new[] { observed.ID, reviewed.ID })
            && node.GetElementByID(observed.ID)?.Text == message && observed.Text == message
            && node.GetElementByID(reviewed.ID)?.Text == (chinese ? "{{G|动机摘要}}" : reviewed.Text)
            && reviewed.Text == "authored raw note",
            "The original motive menu lost a visible observation, modified its identity, or bypassed the short display.");
        ConversationUI.LastChoice = (Choice)node.GetElementByID(reviewed.ID);
        part.HandleEvent(new LeftElementEvent());
        Check(ReferenceEquals(ConversationUI.CurrentConversation.State["Motive"], reviewed),
            "The displayed motive choice selected a different journal observation.");
        Console.WriteLine("Archived motive choices: actual Awake, native observations, short display, hidden entries and preserved journal identity.");
    }

    private static void VerifyHermitOathAddress(bool chinese)
    {
        string Format()
        {
            using var text = TextBuilder.Get("Address: =hermit=");
            new WaterRitualHermitOath().HandleEvent(new PrepareTextEvent { Text = text });
            return text.ToString();
        }
        Check(Format() == (chinese ? "Address: 隐士" : "Address: hermit")
            && ConversationUI.Speaker.GetPropertyOrTag("HermitOathAddressAs", null) == null,
            "The hermit oath default went untranslated or was written to the speaker.");
        foreach (string address in new[] { "hermit", "{{Y|fixture address}}" })
        {
            ConversationUI.Speaker.SetStringProperty("HermitOathAddressAs", address);
            Check(Format() == "Address: " + address, "The hermit oath replaced an explicit speaker address.");
        }
        Console.WriteLine("Archived hermit oath: original PrepareText default, explicit address and English fallback.");
    }
}
