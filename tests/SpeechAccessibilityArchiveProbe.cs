using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;

internal static partial class QuestPreviewProbe
{
    private static void VerifySpeechAccessibilityArchive(bool chinese, string catalog)
    {
        const string scope = "QudL10n.SystemUI.Accessibility";
        const string unmapped = "FixtureAccessibilityUnmapped";
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;

        var rows = XElement.Load(standalone).Elements("string")
            .Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"), StringComparer.Ordinal);
        Check(rows.Count == 46, "The standalone accessibility speech catalogue is incomplete.");

        var table = AccessTools.Field(typeof(UAP_AccessibilityManager), "m_CurrentLocalizationTable");
        object saved = table.GetValue(null);
        var stock = rows.Keys.ToDictionary(key => key, key => "stock " + key, StringComparer.Ordinal);
        stock[unmapped] = "stock fallback";
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        try
        {
            table.SetValue(null, stock);
            WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
            {
                if (chinese)
                {
                    ScopedStringLoadPatch.Add(scope, "Keyboard_Letters", "字母〔第2轮〕", null);
                    ScopedStringLoadPatch.Add(null, unmapped, "非无障碍全局键", null);
                }

                foreach (var row in rows)
                {
                    string expected = chinese ? NativeParameterReplacers.StripRoundMarks(row.Value) : stock[row.Key];
                    Check(UAP_AccessibilityManager.Localize_Internal(row.Key) == expected,
                        "The stock accessibility selector did not render " + row.Key + ".");
                }

                Check(UAP_AccessibilityManager.Localize(unmapped) == "stock fallback",
                    "An unmapped accessibility key did not use the game's existing table.");
                table.SetValue(null, null);
                Check(UAP_AccessibilityManager.Localize(unmapped) == unmapped,
                    "Before the stock table is loaded, an unmapped accessibility key should remain unchanged.");
                Check(UAP_AccessibilityManager.Localize("Keyboard_Letters") == (chinese ? "字母" : "Keyboard_Letters"),
                    "The public accessibility route lost its translation or read out a round marker.");
                var layout = AccessTools.DeclaredMethod(AccessTools.TypeByName("UAP_VirtualKeyboard"), "SetSymbolsLayout");
                var keyText = AccessTools.DeclaredMethod(typeof(InteractionDisplayLiteralPatch), "CompactText");
                var code = PatchProcessor.GetCurrentInstructions(layout);
                int source = code.FindIndex(op => op.LoadsConstant("abc"));
                Check(source >= 0 && code[source + 1].LoadsConstant(scope)
                    && code[source + 2].LoadsConstant("Keyboard_Letters") && code[source + 3].Calls(keyText),
                    "The virtual keyboard symbols layout no longer uses its scoped control caption.");
                Console.WriteLine("Symbols keyboard archive: original letters control, scoped accessibility label and stock fallback.");
                var numbers = AccessTools.DeclaredMethod(AccessTools.TypeByName("UAP_VirtualKeyboard"), "SetNumbersLayout");
                var numbersCode = PatchProcessor.GetCurrentInstructions(numbers);
                int letters = numbersCode.FindIndex(op => op.LoadsConstant("abc"));
                Check(letters >= 0 && numbersCode[letters + 1].LoadsConstant(scope)
                    && numbersCode[letters + 2].LoadsConstant("Keyboard_Letters") && numbersCode[letters + 3].Calls(keyText)
                    && (string)keyText.Invoke(null, new object[] { "abc", scope, "Keyboard_Letters" }) == (chinese ? "字母" : "abc"),
                    "The numeric keyboard lost its translated letters switch or its original caption.");
                Console.WriteLine("Number keyboard archive: original letters switch, scoped translation and unchanged stock caption.");

                if (!chinese)
                    return;
                Check(UAP_AccessibilityManager.Localize("Key\rboard_Letters") == "字母"
                    && UAP_AccessibilityManager.Localize("DropdownItemIndex").Replace("XX", "2").Replace("YY", "7") == "第 2 项，共 7 项"
                    && UAP_AccessibilityManager.Localize("DropdownItemSelected").Replace("TT", "音量") == "已选择 音量"
                    && UAP_AccessibilityManager.Localize("Keyboard_CapitalLetter").Replace("X", "Q") == "大写 Q",
                    "Accessibility speech lost a key normalization or caller-side substitution.");
            }, mod, standaloneOnly: true);
        }
        finally
        {
            table.SetValue(null, saved);
        }
        Console.WriteLine("Archived accessibility selector: 46 scoped keys, speech substitutions, marker removal and stock fallback.");
    }
}
