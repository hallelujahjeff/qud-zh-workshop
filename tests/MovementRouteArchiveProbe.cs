using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Core;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyMovementRouteArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            VerifyNativePlayerTurnRoutes(chinese);
            VerifyArchivedFireAndDigRoutes(chinese);
            VerifySpawnerTextRoutes(chinese);
        }, mod, standaloneOnly: true);
        Console.WriteLine("Archived movement routes: three native player-turn sinks, firefighting dodge, both digging directions, and spawner text order.");
    }

    private static void VerifyNativePlayerTurnRoutes(bool chinese)
    {
        const string memory = "WARNING: Caves of Qud is using a lot of memory. To avoid a crash, we recommend you save your game, close the program, and then relaunch and continue."
            + "\n\nYou'll be warned again after an additional 500MB of RAM is used. Currently using =amount:0:n0=MB. At 3,500MB, or before, the game WILL crash. Please send a saved game with this issue to support@freeholdgames.com.";
        const string hostiles = "You don't see any hostiles nearby.";
        const string invalid = "Invalid inventory object: =object.toString=";
        var turn = AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.PlayerTurn));
        var code = PatchProcessor.GetCurrentInstructions(turn);
        foreach (var (context, raw, lookup, sink) in new[]
        {
            ("Core CheckMemory Warning", memory, "_T", "ShowSpace"),
            ("Core NoHostiles", hostiles, "_S", "AddPlayerMessage"),
            ("Core Invalid Object", invalid, "_T", "EmitMessage"),
        })
        {
            var lookupMethod = AccessTools.DeclaredMethod(typeof(Strings), lookup, new[] { typeof(string), typeof(string) });
            int source = code.FindIndex(op => op.LoadsConstant(context));
            Check(source >= 0 && code[source + 1].LoadsConstant(raw) && code[source + 2].Calls(lookupMethod)
                && code.Skip(source + 3).Take(19).Any(op => op.operand is MethodInfo call && call.Name == sink),
                "The original player-turn text lost its native lookup or sink: " + context);
        }

        const long amount = 2536;
        string amountText = amount.ToString("0", CultureInfo.CurrentCulture);
        string warning = Strings._T("Core CheckMemory Warning", memory).SetArgument("amount", amount).ToString();
        Check(chinese ? warning.StartsWith("警告：", StringComparison.Ordinal) && warning.Contains("500 MB")
                && warning.Contains(amountText + " MB") && warning.Contains("3,500 MB")
                && warning.EndsWith("support@freeholdgames.com。", StringComparison.Ordinal) && !warning.Contains("=amount")
            : warning == memory.Replace("=amount:0:n0=", amountText),
            "The memory warning did not preserve its native number, limits or contact: " + warning);
        Check(Strings._S("Core NoHostiles", hostiles) == (chinese ? "附近看不到任何敌人。" : hostiles),
            "The native no-hostile message is missing.");
        var actor = CookbookObject("Inventory route actor", "traveler");
        var item = CookbookObject("Inventory route blueprint", "display name");
        string issue = Strings._T("Core Invalid Object", invalid).SetSubject(actor).SetObject(item).ToString();
        Check(issue == (chinese ? "无效的背包物品：Inventory route blueprint" : "Invalid inventory object: Inventory route blueprint"),
            "The inventory integrity warning lost the exact blueprint identifier: " + issue);
    }

    private static void VerifyArchivedFireAndDigRoutes(bool chinese)
    {
        var encode = AccessTools.DeclaredMethod(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Encode));
        foreach (var (token, offset, loc, caller, consumer, english, translated) in new[]
        {
            (0x06006F1E, 0x0160, "LOC-001166", "XRL.World.Capabilities.Firefighting::AttemptFirefightingCore",
                "XDidYToZ", "dodge", "=actor=想拍灭=target=身上的火，结果被躲开了！"),
            (0x0600CC82, 0x011C, "LOC-006023", "XRL.World.Parts.Mutation.BurrowingClaws::FireEvent",
                "DidX", "a passage down", "=actor=向下挖出一条通道。"),
            (0x0600CC82, 0x0240, "LOC-006029", "XRL.World.Parts.Mutation.BurrowingClaws::FireEvent",
                "DidX", "a passage up", "=actor=向上挖出一条通道。"),
        })
        {
            var method = FixedNoticePatch.FindCaller(token, caller);
            var stock = PatchProcessor.GetOriginalInstructions(method);
            int index = Array.IndexOf(FixedNoticePatch.StockOffsets(stock), offset);
            int start = Math.Max(0, index - 48);
            bool raw = stock.Skip(start).Take(index - start).Any(op => op.LoadsConstant(english));
            Check(index > 0 && raw && stock[index].operand is MethodInfo original && original.Name == consumer,
                "The expected stock clause, orientation or narrative consumer moved: " + loc);
            var code = PatchProcessor.GetCurrentInstructions(method);
            var destination = (MethodInfo)stock[index].operand;
            Check(Enumerable.Range(2, code.Count - 2).Count(i => code[i].Calls(destination)
                && code[i - 1].Calls(encode) && code[i - 2].LoadsConstant(loc)) == 1,
                "The whole firefighting or digging statement is missing its stock branch: " + loc);
            string scope = NarrativeRoutePatch.Scope;
            Check(Strings._S(scope, scope + ":" + loc) == (chinese ? translated : scope + ":" + loc)
                && NarrativeRoutePatch.Encode(loc) == (chinese ? scope + ":" + loc : null),
                "The existing complete narrative or fallback changed: " + loc);
        }
    }

    private static void VerifySpawnerTextRoutes(bool chinese)
    {
        var spawn = AccessTools.DeclaredMethod(typeof(Spawner), nameof(Spawner.Spawn));
        var code = PatchProcessor.GetCurrentInstructions(spawn);
        var field = AccessTools.DeclaredField(typeof(Spawner), nameof(Spawner.SpawnMessage));
        var replace = AccessTools.DeclaredMethod(typeof(GameText), nameof(GameText.VariableReplace),
            new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
        int body = code.FindLastIndex(op => op.LoadsField(field));
        int render = code.FindIndex(op => op.Calls(replace));
        int emit = code.FindIndex(op => op.operand is MethodInfo call && call.Name == "EmitMessage");
        int action = code.FindIndex(op => op.operand is MethodInfo call && call.Name == "DidXToY");
        var encode = AccessTools.DeclaredMethod(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Encode));
        Check(body >= 0 && body < render && render < emit && emit < action && code[action - 2].LoadsConstant("LOC-002996")
            && code[action - 1].Calls(encode), "Spawner no longer presents authored text before the lay or slough action.");

        var actor = CookbookObject("Spawn route source", "fixture");
        var spawned = CookbookObject("Spawn route target", "fixture");
        const string authored = "{{C|Custom}} =subject.toString= / =object.toString=.";
        Check(GameText.VariableReplace(authored, actor, spawned) == "{{C|Custom}} Spawn route source / Spawn route target.",
            "The authored spawn text lost either original parameter.");
        string scope = NarrativeRoutePatch.Scope;
        foreach (var (suffix, translation) in new[]
        {
            ("", "=actor=产下了=target=。"),
            (":slough", "=actor=身上脱落了=target=。"),
        })
        {
            string key = scope + ":LOC-002996" + suffix;
            Check(Strings._S(scope, key) == (chinese ? translation + StatusMark : key),
                "The existing whole-sentence spawn action is missing: " + suffix);
        }
    }
}
