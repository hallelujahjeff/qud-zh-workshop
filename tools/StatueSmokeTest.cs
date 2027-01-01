// Test only. Copy this file into the test mod under an isolated -savepath.
// Enable Chinese and C# mods, launch with -qudZhStatueTest and check the log
// for "QudZhStatue PASS". The test quits at the main menu without loading a save.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using HarmonyLib;
using XRL;
using XRL.World;
using XRL.World.Parts;
using Debug = UnityEngine.Debug;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(Qud.UI.MainMenu), nameof(Qud.UI.MainMenu.Show))]
    internal static class StatueSmokeTest
    {
        private static bool started;
        private static readonly Regex Untranslated = new Regex(
            @"=[^=]+=|\b(he|she|it|they|his|her|its|their|him|them|ey|eir|em|hartind)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static void Postfix()
        {
            if (started || !Environment.GetCommandLineArgs().Contains("-qudZhStatueTest"))
                return;
            started = true;
            var core = XRL.Core.XRLCore.Core;
            var previous = core.Game;
            try
            {
                if (!QuestText.IsChinese)
                    throw new Exception("Enable Chinese for the statue test.");
                core.Game = new XRLGame { Player = new GamePlayer() };
                var doc = new XmlDocument { XmlResolver = null };
                doc.Load(Path.Combine(ModManager.GetMod(ScopedStringLoadPatch.ModId).Path, "QudZhBase.Objects.xml"));
                var parts = doc.SelectNodes("//part[@Name='Description' and contains(@Short,'=pronouns.')]");
                if (parts.Count == 0)
                    throw new Exception("No pronoun templates found.");
                var dog = GameObject.Create("Dog");
                var host = GameObject.Create("Chair");
                var statue = host.RequirePart<RandomStatue>();
                statue.Material = "stone";
                foreach (string gender in new[] { "male", "female", "neuter", "plural", "nonspecific", "hartind", "elverson" })
                {
                    dog.SetGender(gender);
                    statue.SetCreature(dog);
                    string raw = host.GetPart<Description>()._Short;
                    string display = GeneratedObjectText.Description(host, raw);
                    if (display == null || !display.Contains("浑身毛发纠结") || Untranslated.IsMatch(display)
                        || (gender == "plural" && !display.Contains("他们")))
                        throw new Exception(gender + " dog: " + display);
                    string prefix = raw[..(raw.IndexOf(":\n\n", StringComparison.Ordinal) + 3)];
                    foreach (XmlElement part in parts)
                    {
                        string id = statue.BaseBlueprint = ((XmlElement)part.ParentNode).GetAttribute("Name");
                        string template = GameObjectFactory.Factory.GetBlueprintIfExists(id)
                            .GetPartParameter<string>("Description", "Short", null);
                        // Use the same engine call as RandomStatue.SetCreature, including verb inflection.
                        string body = GameText.VariableReplace(template, dog).Trim();
                        string result = GeneratedObjectText.Description(host, prefix + body);
                        if (result == null || result.EndsWith(body, StringComparison.Ordinal) || Untranslated.IsMatch(result))
                            throw new Exception(gender + " " + id + ": " + result);
                        string custom = body + " [custom]";
                        if (GeneratedObjectText.Description(host, prefix + custom)?.EndsWith(custom, StringComparison.Ordinal) != true)
                            throw new Exception("Changed custom text for " + id);
                    }
                    Debug.Log("QudZhStatue " + gender + " " + parts.Count + " templates");
                }
                Debug.Log("QudZhStatue PASS");
            }
            catch (Exception error)
            {
                Debug.LogError("QudZhStatue FAIL " + error);
            }
            finally
            {
                core.Game = previous;
                UnityEngine.Application.Quit();
            }
        }
    }
}
