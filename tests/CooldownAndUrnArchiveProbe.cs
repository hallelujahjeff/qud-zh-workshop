using System;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyCooldownAndUrnArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            var getDescription = new[] { typeof(GetShortDescriptionEvent) };
            var urnTarget = AccessTools.DeclaredMethod(typeof(EaterUrn), nameof(EaterUrn.HandleEvent), getDescription);
            var urnDisplay = AccessTools.DeclaredMethod(typeof(EaterUrnArchiveDisplayPatch), nameof(EaterUrnArchiveDisplayPatch.Present));
            Check(PatchProcessor.GetCurrentInstructions(urnTarget).Count(op => op.Calls(urnDisplay)) == 1,
                "The original Eater urn description did not use its one display projection.");
            const string raw = "{{Y|In memory of Qaras}}";
            const string localized = "{{Y|谨以此铭纪念卡拉斯}}";
            var urn = new EaterUrn
            {
                ParentObject = CookbookObject("Fixture Eater Urn", "urn"),
                Inscription = raw,
                NeedsGeneration = false,
            };
            EaterUrnArchiveDisplayPatch.Remember(urn, raw, localized);
            string Look()
            {
                var look = new GetShortDescriptionEvent();
                look.Base.Append("previous inscription ");
                Check(urn.HandleEvent(look), "The Eater urn changed its original event return.");
                return look.Base.ToString();
            }
            Check(Look() == "previous inscription " + (chinese ? localized : raw) && urn.Inscription == raw && !urn.NeedsGeneration,
                "The Eater urn rendered the wrong cached inscription or rewrote its original.");
            urn.Inscription = "{{C|custom inscription}}";
            Check(Look() == "previous inscription " + urn.Inscription,
                "The Eater urn reused a translation with a different raw inscription.");
            urn.Inscription = "";
            Check(Look() == "previous inscription ", "The empty urn inscription appended a stale description.");

            var cooldownTarget = AccessTools.DeclaredMethod(typeof(ReduceCooldowns), nameof(ReduceCooldowns.HandleEvent), getDescription);
            var abilities = AccessTools.DeclaredMethod(typeof(CooldownRulesArchivePatch), "DisplayAbilities");
            var penalty = AccessTools.DeclaredMethod(typeof(CooldownRulesArchivePatch), "DisplayPenalty");
            var code = PatchProcessor.GetCurrentInstructions(cooldownTarget);
            Check(code.Count(op => op.Calls(abilities)) == 1 && code.Count(op => op.Calls(penalty)) == 2,
                "The original cooldown description missed a list or linear-penalty bound.");

            const string list = "Shield Slam,Shield Wall,Custom Feint";
            foreach (bool inclusive in new[] { true, false })
            {
                var reduction = new ReduceCooldowns
                {
                    WorksOnEquipper = true,
                    PercentageReduction = "25",
                    LinearReduction = "-1d3",
                    IncludeAbilities = inclusive ? list : null,
                    ExcludeAbilities = inclusive ? null : list,
                    ChargeMinimum = inclusive ? 0 : 1,
                };
                var look = new GetShortDescriptionEvent();
                reduction.HandleEvent(look);
                string shown = look.Postfix.ToString();
                Check(shown.Contains("25") && shown.Contains("Custom Feint")
                    && shown.Contains(chinese ? "盾击" : "Shield Slam") && shown.Contains(chinese ? "盾墙" : "Shield Wall")
                    && (chinese ? shown.Contains("1～3") && !shown.Contains("-3") && !shown.Contains("-1")
                        : shown.Contains("-3") && shown.Contains("-1"))
                    && reduction.PercentageReduction == "25" && reduction.LinearReduction == "-1d3"
                    && reduction.IncludeAbilities == (inclusive ? list : null) && reduction.ExcludeAbilities == (inclusive ? null : list),
                    "The original cooldown list or signed range rendered incorrectly: " + shown);
            }

            var reclaim = new ReclamationCist { StatusStyle = "tech" };
            var getStatus = AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus));
            var fixture = new Harmony("qudzh.fixture.reclamation-status");
            var priorPart = poweredFixture;
            var priorStatus = poweredStatus;
            fixture.Patch(getStatus, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))
            {
                priority = Priority.First,
            });
            try
            {
                poweredFixture = reclaim;
                poweredStatus = ActivePartStatus.Operational;
                string state = IActivePart.GetStatusName(poweredStatus);
                string expected = StyledStatus.Format(chinese ? "回收系统" : "ReclamationSystems", state, "tech") + (chinese ? StatusMark : "");
                Check(reclaim.GetStatusDescription() == expected && reclaim.NameForStatus == "ReclamationSystems"
                    && reclaim.ChargeUse == 500 && reclaim.WorksOnInventory,
                    "The original reclamation status name or constructor values changed.");
                reclaim.NameForStatus = "custom reclaimer";
                Check(reclaim.GetStatusDescription() == StyledStatus.Format("custom reclaimer", state, "tech"),
                    "The reclamation label overrode a custom active-part label.");
            }
            finally
            {
                poweredFixture = priorPart;
                poweredStatus = priorStatus;
                fixture.Unpatch(getStatus, HarmonyPatchType.Prefix, fixture.Id);
            }
            Console.WriteLine("Archived short descriptions: urn matching and fallback, cooldown names and penalty range, and reclamation status.");
            Check(IActivePart.GetStatusName(ActivePartStatus.EMP) == (chinese ? "电磁脉冲干扰" : "EMP")
                && IActivePart.GetStatusName(ActivePartStatus.Operational) == XRL.Language.Strings._S("ActivePartStatus", "Operational"),
                "The EMP status did not use its archived text or changed the regular active-part label.");
            Console.WriteLine("Active part EMP status: original getter, Chinese status and adjacent fallback.");
        }, locale, standaloneOnly: true);
    }
}
