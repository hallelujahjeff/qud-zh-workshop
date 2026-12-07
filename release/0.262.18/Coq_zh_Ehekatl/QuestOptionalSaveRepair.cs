namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using HarmonyLib;
    using XRL;
    using XRL.Core;
    using XRL.World;

    [HasCallAfterGameLoaded]
    [HarmonyPatch(typeof(XRLCore), nameof(XRLCore.PlayerTurn))]
    internal static class QuestOptionalSaveRepair
    {
        private const string Migration = "HallelujahJeff.QudZh.QuestOptionalRepair.5";
        private const string CallToArms = "A Call to Arms";
        private const string MidScore = "ACallToArms_MidScore";

        private static readonly (string QuestID, string OptionalID)[] Rules =
        {
            (CallToArms, "Prepare Defenses"),
            ("Find Eskhind", "Speak to Warden Neelahind"),
            ("Love and Fear", "Rescue an Imperiled Love"),
            ("Kith and Kin", "Discover all the evidence"),
            ("Fraying Favorites", "Speak with the Watchers"),
        };

        private static XRLGame pendingGame;

        [CallAfterGameLoaded]
        public static void QueueAfterLoad()
        {
            pendingGame = The.Game;
        }

        private static void Prefix(XRLCore __instance)
        {
            XRLGame game = pendingGame;
            pendingGame = null;
            if (game == null || !ReferenceEquals(game, __instance.Game) || game.GetBooleanGameState(Migration))
                return;

            try
            {
                Repair(game, QuestLoader.Loader.QuestsByID, game.CheckQuestFinishState, MetricsManager.LogError);
            }
            catch (Exception error)
            {
                MetricsManager.LogError(Migration, error);
            }
        }

        internal static void Repair(XRLGame game, IDictionary<string, Quest> definitions, Action<Quest> checkFinish,
            Action<string, Exception> logError)
        {
            if (game.GetBooleanGameState(Migration))
                return;

            foreach (var (questID, optionalID) in Rules)
            {
                if (!game.Quests.TryGetValue(questID, out var quest) || quest.Finished || game.HasFinishedQuest(questID)
                    || quest.StepsByID == null || !quest.StepsByID.TryGetValue(optionalID, out var step)
                    || step == null || (step.Finished && step.Optional)
                    || !definitions.TryGetValue(questID, out var definition) || definition.StepsByID == null
                    || !definition.StepsByID.TryGetValue(optionalID, out var templateStep) || !templateStep.Optional)
                    continue;

                if (!RequiredStepsFinished(quest, definition, step))
                {
                    // Repair the saved configuration before a later step attempts normal quest completion.
                    step.Optional = true;
                    continue;
                }

                bool wasOptional = step.Optional;
                bool addFallback = questID == CallToArms && !game.HasGameState("ACallToArms_TopScore")
                    && !game.HasGameState(MidScore) && !game.HasGameState("ACallToArms_BottomScore");
                try
                {
                    step.Optional = true;
                    if (addFallback)
                        game.SetIntGameState(MidScore, 1);

                    // Use the Quest overload so the game checks the steps and shows its usual completion popup.
                    checkFinish(quest);
                    if (!quest.Finished || !game.HasFinishedQuest(questID))
                        throw new InvalidOperationException("The game did not settle the repaired quest.");
                }
                catch (Exception error)
                {
                    // The game records completion before running its callbacks. Preserve that record if a callback fails.
                    if (!quest.Finished && !game.HasFinishedQuest(questID))
                    {
                        step.Optional = wasOptional;
                        if (addFallback)
                            game.RemoveIntGameState(MidScore);
                    }
                    logError(Migration + " / " + questID, error);
                }
            }

            game.SetBooleanGameState(Migration, true);
        }

        private static bool RequiredStepsFinished(Quest quest, Quest definition, QuestStep optional)
        {
            foreach (var pair in definition.StepsByID)
            {
                if (pair.Value.Optional || pair.Value.Base)
                    continue;
                if (!quest.StepsByID.TryGetValue(pair.Key, out var saved) || saved == null || !saved.Finished || saved.Failed)
                    return false;
            }

            foreach (QuestStep step in quest.StepsByID.Values)
            {
                if (step == null || (step != optional && !step.Optional && (!step.Finished || step.Failed)))
                    return false;
            }

            return true;
        }
    }
}
