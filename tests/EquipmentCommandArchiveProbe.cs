using System.IO;
using System.Linq;
using Console = System.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyEquipmentCommandArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () => WithArchiveNeuterGender(() =>
        {
            var teleproject = AccessTools.DeclaredMethod(typeof(Teleprojector), "ActivateTeleprojector");
            var projectObject = AccessTools.DeclaredMethod(typeof(TeleprojectorFailureObjectArchivePatch),
                nameof(TeleprojectorFailureObjectArchivePatch.PresentObject));
            var code = PatchProcessor.GetCurrentInstructions(teleproject);
            int boundary = code.FindIndex(op => op.LoadsConstant("Teleprojector Activate NoBrain"));
            Check(boundary >= 0 && code.Count(op => op.Calls(projectObject)) == 1
                && code.Skip(boundary).Take(15).Any(op => op.Calls(projectObject)),
                "The teleprojector object projection left its single no-mind branch.");
            var projector = CookbookObject("Fixture Archive Projector", "fixture projector");
            var robot = CookbookObject("Fixture Archive Robot", "fixture robot");
            var actor = CookbookObject("Fixture Archive Operator", "fixture operator");
            const string original = "There seems to be no digital mind in =object.the.name= to dominate.";
            var displayedObject = TeleprojectorFailureObjectArchivePatch.PresentObject(projector, robot);
            string failure = IComponent<GameObject>._T("Teleprojector Activate NoBrain", original).SetSubject(actor)
                .SetObject(displayedObject).ToString();
            Check(displayedObject == (chinese ? robot : projector) && failure.Contains(chinese ? "fixture robot" : "fixture projector")
                && !failure.Contains(chinese ? "fixture projector" : "fixture robot"),
                "The native teleprojector failure rendered the wrong object: " + failure);

            var coil = CookbookObject("Fixture Archive Coil", "coil array");
            var toggle = new PowerSwitch { ParentObject = coil };
            foreach (string authored in new[] { null, "Switch coil", "{{Y|Custom coil}}" })
            {
                toggle.ActivatedAbilityItemName = authored;
                string raw = authored ?? Grammar.MakeTitleCase(coil.BaseDisplayNameStripped);
                foreach (bool active in new[] { false, true })
                {
                    toggle.Active = active;
                    string shown = toggle.GetActivatedAbilityName(actor);
                    string expected = chinese ? (active ? "停用 " : "启用 ") + raw : (active ? "Deactivate " : "Activate ") + raw;
                    Check(shown == expected && toggle.Active == active && toggle.ActivatedAbilityItemName == authored,
                        "The power switch ability changed the action, item name, or state: " + shown);
                }
            }

            var hologram = CookbookObject("Fixture Archive Hologram", "fixture hologram");
            var concealed = new ConcealedHologramMaterial { ParentObject = hologram };
            var look = new GetShortDescriptionEvent();
            look.Base.Append("existing description");
            concealed.DescriptionPostfix = false;
            concealed.HandleEvent(look);
            Check(look.Base.ToString() == "existing description", "The invisible hologram hint bypassed its original flag.");
            concealed.DescriptionPostfix = true;
            concealed.HandleEvent(look);
            string flicker = chinese ? "fixture hologram微微闪烁。" : hologram.It + hologram.GetVerb("flicker") + " subtly.";
            Check(look.Base.ToString() == "existing description " + flicker && concealed.DescriptionPostfix,
                "The original hologram hint lost its name, spacing, or visibility condition: " + look.Base);
            Console.WriteLine("Archived equipment commands: teleprojector failure object, both power switch actions, and the gated hologram hint.");
        }), locale, standaloneOnly: true);
    }
}
