namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using Qud.UI;
    using XRL;
    using XRL.Annals;
    using XRL.Language;
    using XRL.Names;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Biomes;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;
    using XRL.World.WorldBuilders;

    [HarmonyPatch(typeof(Zone), nameof(Zone.SpecialUpMessage))]
    internal static class PocketDimensionUpMessagePatch
    {
        private static void Postfix(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result)
                && ClassicInterfaceText.Find("Tzimtzlum WorldZoneFactory SpecialUpMessage", __result) is string translated)
                __result = translated;
        }
    }

    [HarmonyPatch(typeof(IZoneLandmark), nameof(IZoneLandmark.Append))]
    internal static class LandmarkDisplayPatch
    {
        internal const string Scope = "QudL10n.RightPanelLog.Landmark";
        private const string Joppa = "QudL10n.RightPanelLog.JoppaLandmark";

        internal static string PresentedName(IZoneLandmark landmark, string raw)
        {
            if (raw == null || landmark.ParentObject is not GameObject widget)
                return raw;
            string localized = ClassicInterfaceText.Find("QudL10n.WorldExploration.LandmarkNames", widget.Blueprint + "/" + raw);
            return localized == null ? raw : NativeParameterReplacers.StripRoundMarks(localized);
        }

        internal static string Phrase(IZoneLandmark landmark, GameObject observer)
        {
            if (!QuestText.IsChinese || landmark.ParentObject is not GameObject parent)
                return null;
            string relation = string.IsNullOrEmpty(landmark.Preposition) ? "at" : landmark.Preposition;
            string name = NativeParameterReplacers.StripRoundMarks(landmark.GetDisplayName());
            if (string.IsNullOrEmpty(name))
                return null;
            bool hasOwner = landmark.OwnerID != 0 || !string.IsNullOrEmpty(landmark.OwnerBlueprint);
            string frame = ClassicInterfaceText.Find(Joppa, parent.Blueprint + "/" + relation + "/" + name);
            if (frame == null || (hasOwner && !frame.Contains("=owner=", StringComparison.Ordinal)))
                frame = ClassicInterfaceText.Find(Scope, relation);
            if (frame == null)
                return null;
            string owner = "";
            if (hasOwner && frame.Contains("=owner=", StringComparison.Ordinal))
            {
                if (observer != null && (landmark.OwnerBlueprint == observer.Blueprint
                    || (observer.HasID && landmark.OwnerID == observer.BaseID)))
                    owner = observer.IsPlayer() ? "你的" : "自己的";
                else if (parent.CurrentZone is Zone zone)
                {
                    GameObject resident = landmark.OwnerID != 0 ? zone.FindObjectByID(landmark.OwnerID) : null;
                    if (resident == null && !string.IsNullOrEmpty(landmark.OwnerBlueprint))
                        resident = zone.FindObject(landmark.OwnerBlueprint);
                    if (resident != null)
                        owner = CombatNoticeText.Reference(resident.GetReferenceDisplayName(
                            Stripped: true, WithoutTitles: true, Short: true)) + "的";
                }
            }
            return frame.StartReplace().SetArgument("landmark", name, Silent: true)
                .SetArgument("owner", owner, Silent: true).ToString();
        }

        private static bool Prefix(IZoneLandmark __instance, TextBuilder Builder, GameObject Object)
        {
            string text = Phrase(__instance, Object);
            if (text == null)
                return true;
            Builder.Append(text);
            return false;
        }
    }

    [HarmonyPatch(typeof(ZoneLandmarkBox), nameof(ZoneLandmarkBox.GetDisplayName))]
    internal static class LandmarkBoxNameArchivePatch
    {
        private static void Postfix(ZoneLandmarkBox __instance, ref string __result)
            => __result = LandmarkDisplayPatch.PresentedName(__instance, __result);
    }

    [HarmonyPatch(typeof(ListReplacers), nameof(ListReplacers.ListDirectionsTo))]
    internal static class LandmarkDirectionsPatch
    {
        private static void Append(IZoneLandmark landmark, TextBuilder builder, GameObject observer)
        {
            int start = builder.Length;
            landmark.Append(builder, observer);
            if (QuestText.IsChinese && start > 0 && builder.Length > start && builder[start - 1] == ',' && builder[start] == '在')
                builder[start - 1] = '，';
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var append = AccessTools.Method(typeof(IZoneLandmark), nameof(IZoneLandmark.Append));
            var display = AccessTools.Method(typeof(LandmarkDirectionsPatch), nameof(Append));
            foreach (var op in instructions)
            {
                if (op.Calls(append))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = display;
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(IZoneLandmark), nameof(IZoneLandmark.WishCurrent))]
    internal static class LandmarkWishDisplayPatch
    {
        private const string Missing = "You are nut currently in a landmark location.";
        private const string Prefix = "You are";

        private static string NoLandmark(string raw) => ClassicInterfaceText.Find(LandmarkDisplayPatch.Scope, raw) ?? raw;

        private static string Current(string raw)
            => QuestText.IsChinese && raw.StartsWith(Prefix + "在", StringComparison.Ordinal) && raw.EndsWith(".", StringComparison.Ordinal)
                ? CharacterSheetText.Frame(LandmarkDisplayPatch.Scope, "Wish", ("location", raw[Prefix.Length..^1])) ?? raw
                : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant(Missing))
                    yield return CodeInstruction.Call(typeof(LandmarkWishDisplayPatch), nameof(NoLandmark));
                else if (op.opcode == OpCodes.Callvirt && op.operand is MethodInfo method
                    && method.Name == nameof(ToString) && method.ReturnType == typeof(string) && method.GetParameters().Length == 0)
                    yield return CodeInstruction.Call(typeof(LandmarkWishDisplayPatch), nameof(Current));
            }
        }
    }

    internal static class PlaceText
    {
        internal const string Scope = "HallelujahJeff.QudZh.Places";
        private const string StatePrefix = "QudL10n.RightPanel.PresentedPlace.";
        private const string NotePrefix = "QudL10n.RightPanel.PresentedPlaceNote.";
        private const string MissingPrefix = "QudL10n.RightPanel.MissingHistoricName.";

        internal static bool TryText(string key, out string value)
            => Strings.TryGetString(Scope, Scope + ":" + key, out value) && !string.IsNullOrEmpty(value);

        internal static bool TrySyllable(string style, string pool, string piece, out string display)
            => TryText("Syllable:" + QuestText.Part(style) + QuestText.Part(pool) + piece, out display);

        internal static void Remember(string source, string display)
        {
            if (!string.IsNullOrWhiteSpace(source) && !string.IsNullOrWhiteSpace(display) && source != display)
                The.Game?.StringGameState?.TryAdd(StatePrefix + source, display);
        }

        private static string NoteKey(string id, string source) => NotePrefix + QuestText.Part(id) + source;

        internal static void RememberNote(string id, string source, string display)
        {
            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(source) && !string.IsNullOrEmpty(display)
                && source != display && The.Game?.StringGameState is { } state)
                state[NoteKey(id, source)] = display;
        }

        internal static string Present(string source)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            var state = The.Game?.StringGameState;
            if (state != null && state.TryGetValue(StatePrefix + source, out string display))
                return display;
            if (TryText("Fixed:" + source, out display))
                return display;
            return ComposedPlace(source, state) ?? source;
        }

        private static readonly (string Suffix, string Template)[] CompoundNames =
        {
            (", goatfolk village", "GoatfolkVillage"), (" ，羊民村落", "GoatfolkVillage"),
            ("（羊民村落）", "GoatfolkVillage"),
            (", goatfolk haunt", "GoatfolkHaunt"), (" ，羊民出没地", "GoatfolkHaunt"),
            ("（羊民出没地）", "GoatfolkHaunt"),
        };

        private static string ComposedPlace(string source, Dictionary<string, string> state)
        {
            foreach (var (suffix, key) in CompoundNames)
            {
                if (source.Length <= suffix.Length || !source.EndsWith(suffix, StringComparison.Ordinal))
                    continue;
                string name = source.Substring(0, source.Length - suffix.Length);
                if (state == null || !state.TryGetValue(StatePrefix + name, out string translated)
                    || !TryText("MapComposition:" + key, out string template))
                    return null;
                return template.StartReplace().SetArgument("name", translated, Silent: true).ToString();
            }
            return null;
        }

        internal static string MapName(JournalMapNote note)
        {
            string source = note.Text;
            if (!QuestText.IsChinese || note.Category == "Named Locations")
                return source;
            var state = The.Game?.StringGameState;
            if (!string.IsNullOrEmpty(note.ID) && state != null && state.TryGetValue(NoteKey(note.ID, source), out string registered))
                return registered;
            string journal = JournalRecordText.Present(note);
            if (journal != source)
                return journal;
            string lair = LairNameText.Note(note);
            if (lair != source)
                return lair;
            if (source == "unknown" && state != null && state.TryGetValue(MissingPrefix + note.ID, out string kind)
                && TryText("Unknown:" + kind, out string unknown))
                return unknown;
            string display = Present(source);
            return display == source && IsRuins(note) ? RuinsNamePatch.StoredName(note) : display;
        }

        private static bool IsRuins(JournalMapNote note) => note.Category is "Ruins" or "Ruins with Becoming Nooks";

        private static bool SameName(string source, string name) => !string.IsNullOrEmpty(name)
            && ColorUtility.StripFormatting(source).Equals(ColorUtility.StripFormatting(name), StringComparison.OrdinalIgnoreCase);

        internal static string SiteNoteName(IEnumerable<JournalMapNote> notes, string source)
        {
            string display = null;
            foreach (var note in notes)
            {
                if (note.Category == "Named Locations" || !SameName(source, note.Text))
                    continue;
                string candidate = MapName(note);
                if (display != null && display != candidate)
                    return source;
                display = candidate;
            }
            return display;
        }

        internal static string MapObjectName(GameObject site, string source)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            if (site.GetPart<VillageTerrain>() is { VillageEntityID: string villageID })
            {
                var note = JournalAPI.MapNotes == null ? null : JournalAPI.GetMapNote(villageID);
                if (note != null && note.Category == "Settlements" && SameName(source, note.Text))
                    return MapName(note);
            }
            if (site.HasPart<TerrainTravel>() && site.GetPart<TerrainNotes>()?.notes is { } notes)
                return SiteNoteName(notes, source) ?? source;
            return source;
        }

        internal static string NamedSite(string source, string zoneId)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            if (JournalAPI.MapNotes != null && The.Game?.StringGameState?.GetValueOrDefault("ZoneName_" + zoneId) == source)
            {
                string display = SiteNoteName(JournalAPI.GetMapNotesForZone(zoneId), source);
                if (display != null)
                    return display;
            }
            return PresentDecorated(source);
        }

        internal static string RememberMissing(string secret, HistoricEntitySnapshot snapshot, string property, string kind)
        {
            if (!string.IsNullOrEmpty(secret) && !snapshot.hasProperty(property))
                The.Game?.StringGameState?.TryAdd(MissingPrefix + secret, kind);
            return secret;
        }

        internal static string PresentDecorated(string label)
        {
            string projected = Present(label);
            if (projected != label || string.IsNullOrEmpty(label) || !label.StartsWith("{{", StringComparison.Ordinal)
                || !label.EndsWith("}}", StringComparison.Ordinal))
                return projected;
            int start = label.IndexOf('|') + 1;
            if (start < 4 || start >= label.Length - 2)
                return label;
            string raw = label.Substring(start, label.Length - start - 2);
            string translated = Present(raw);
            return translated != raw ? label.Substring(0, start) + translated + "}}" : label;
        }

        internal static string ZoneCaption(string label, string zoneId)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(label) || string.IsNullOrEmpty(zoneId))
                return label;
            var playerNames = The.Game?.BooleanGameState;
            if (playerNames != null && playerNames.TryGetValue("ZoneNamedByPlayer_" + zoneId, out bool playerNamed) && playerNamed)
                return label;
            if (!TryText("Caption", out string template))
                return label;
            string projected = label;
            var state = The.Game?.StringGameState;
            if (state != null && state.TryGetValue("ZoneNameContext_" + zoneId, out string context)
                && (LairNameText.IsLairContext(context) || PresentDecorated(context) != context)
                && The.Game.ZoneManager is ZoneManager manager)
                projected = ZoneEntryNamePatch.NamedDisplay(manager, zoneId, false, false, true, true) ?? projected;
            if (projected == label && state != null && state.TryGetValue("ZoneName_" + zoneId, out string root))
            {
                string display = NamedSite(root, zoneId);
                if (display == root && label == root)
                    return label;
                if (display != root && !string.IsNullOrEmpty(root))
                {
                    int at = label.IndexOf(root, StringComparison.Ordinal);
                    int end = at + root.Length;
                    bool colorPrefix = at >= 2 && (label[at - 2] == '&' || label[at - 2] == '^');
                    if (at >= 0 && (at == 0 || !char.IsLetterOrDigit(label[at - 1]) || colorPrefix)
                        && (end == label.Length || !char.IsLetterOrDigit(label[end])))
                        projected = label.Substring(0, at) + display + label.Substring(end);
                }
            }
            if (projected == label)
                projected = PresentDecorated(label);
            return projected == label ? label : template.StartReplace().SetArgument("label", projected, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddSecret))]
    internal static class PlaceRegistrationPatch
    {
        private static void Postfix(string name, string category, string __result)
        {
            if (QuestText.IsChinese && category != "Named Locations")
                PlaceText.RememberNote(__result, name, PlaceText.PresentDecorated(name));
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.PullDown))]
    internal static class DestinationSiteNamePatch
    {
        private static string ShortName(IBaseJournalEntry entry)
            => entry is JournalMapNote note && QuestText.IsChinese ? PlaceText.MapName(note) : entry.GetShortText();

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getter = AccessTools.DeclaredMethod(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.GetShortText));
            if (code.Count(op => op.Calls(getter)) != 2)
                return code;
            return code.MethodReplacer(getter, AccessTools.DeclaredMethod(typeof(DestinationSiteNamePatch), nameof(ShortName)));
        }
    }

    [HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.GetZoneDisplayName),
        new[] { typeof(string), typeof(int), typeof(ZoneBlueprint), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    internal static class ZoneEntryNamePatch
    {
        [ThreadStatic] private static bool renderingEntry;

        internal static string Render(Zone zone)
            => NativeParameterReplacers.StripRoundMarks(NamedDisplay(The.ZoneManager, zone.ZoneID, false, false, true, true)).Replace(" ，", "，");

        internal static string NamedDisplay(ZoneManager manager, string zoneId, bool indefinite, bool definite, bool stratum, bool mutate)
        {
            if (!QuestText.IsChinese)
                return manager.GetZoneDisplayName(zoneId, indefinite, definite, stratum, mutate);
            bool previous = renderingEntry;
            renderingEntry = true;
            try
            {
                return manager.GetZoneDisplayName(zoneId, indefinite, definite, stratum, mutate);
            }
            finally
            {
                renderingEntry = previous;
            }
        }

        internal static string BaseName(string name, string zoneId)
        {
            if (!renderingEntry)
                return name;
            var customNames = The.Game?.BooleanGameState;
            return customNames != null && customNames.TryGetValue("ZoneNamedByPlayer_" + zoneId, out bool named) && named
                ? name : LairNameText.Terrain(PlaceText.NamedSite(name, zoneId));
        }

        private static string ContextName(string name, string zoneId)
            => renderingEntry ? LairNameText.Context(name, zoneId) : name;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var baseName = AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.GetZoneBaseDisplayName),
                new[] { typeof(string), typeof(ZoneBlueprint), typeof(bool) });
            var contextName = AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.GetZoneNameContext),
                new[] { typeof(string), typeof(ZoneBlueprint) });
            int baseIndex = code.FindIndex(op => op.Calls(baseName));
            int contextIndex = code.FindIndex(op => op.Calls(contextName));
            if (baseIndex < 0 || contextIndex <= baseIndex || code.Count(op => op.Calls(baseName) || op.Calls(contextName)) != 2)
                return code;
            code.InsertRange(contextIndex + 1, new[] { new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(ZoneEntryNamePatch), nameof(ContextName)) });
            code.InsertRange(baseIndex + 1, new[] { new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(ZoneEntryNamePatch), nameof(BaseName)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.GetZoneBaseDisplayName),
        new[] { typeof(string), typeof(ZoneBlueprint), typeof(bool) })]
    internal static class BiomeZoneNamePatch
    {
        private static string Mutate(string name, string zoneId)
            => BiomeManager.MutateZoneName(ZoneEntryNamePatch.BaseName(name, zoneId), zoneId);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(BiomeManager), nameof(BiomeManager.MutateZoneName)),
                AccessTools.DeclaredMethod(typeof(BiomeZoneNamePatch), nameof(Mutate)));
    }

    [HarmonyPatch(typeof(Zone), nameof(Zone.GetDisplayName))]
    internal static class NamedZoneDisplayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZoneDisplayName),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }),
                AccessTools.DeclaredMethod(typeof(ZoneEntryNamePatch), nameof(ZoneEntryNamePatch.NamedDisplay)));
    }

    [HarmonyPatch(typeof(TerrainNotes), nameof(TerrainNotes.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class TerrainNotesDisplayPatch
    {
        private sealed class RenderingLanguage
        {
            internal string Language;
        }

        private static readonly ConditionalWeakTable<TerrainNotes, RenderingLanguage> Languages = new();

        private static void Prefix(TerrainNotes __instance, ref string ___descriptionCache)
        {
            string language = LanguageLoader.ActiveLanguage;
            var cache = Languages.GetValue(__instance, _ => new RenderingLanguage());
            if (cache.Language != language)
            {
                ___descriptionCache = null;
                cache.Language = language;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var field = AccessTools.DeclaredField(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text));
            foreach (var op in instructions)
            {
                if (op.LoadsField(field))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.DeclaredMethod(typeof(PlaceText), nameof(PlaceText.MapName));
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(Description), nameof(Description.GetLongDescription), new[] { typeof(TextBuilder) })]
    internal static class VillageTerrainLorePatch
    {
        private static readonly string[] CreatureReferences = { "worships_creature", "despises_creature" };

        internal static string Render(string source, HistoricEntitySnapshot snapshot)
        {
            if (string.IsNullOrEmpty(source) || snapshot == null || !QuestText.IsChinese)
                return source;
            foreach (string property in CreatureReferences)
            {
                if (LairNameText.TryOwnerName(snapshot.GetProperty(property + "_id", null), out string raw, out string display))
                    source = LairNameText.ReplaceOwnerName(source, raw, display);
            }
            if (snapshot.GetProperty("worships_sultan_id", null) is string sultanId
                && snapshot.GetProperty("worships_sultan", null) is string sultan)
                source = LairNameText.ReplaceOwnerName(source, sultan, HistoricJournalText.Name(sultan, sultanId));
            return source;
        }

        private static string Present(string source, Description part)
            => QuestText.IsChinese && The.Game?.sultanHistory != null
                && part.ParentObject?.GetPart<VillageTerrain>() is { } village
                ? Render(source, village.Village?.GetCurrentSnapshot()) : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var shortDescription = AccessTools.PropertyGetter(typeof(Description), nameof(Description.Short));
            int site = code.FindIndex(op => op.Calls(shortDescription));
            if (site >= 0 && code.Count(op => op.Calls(shortDescription)) == 1)
                code.InsertRange(site + 1, new[] { CodeInstruction.LoadArgument(0),
                    CodeInstruction.Call(typeof(VillageTerrainLorePatch), nameof(Present)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(TerrainTravel), nameof(TerrainTravel.HandleEvent), new[] { typeof(ObjectEnteredCellEvent) })]
    internal static class TravelEncounterDisplayPatch
    {
        internal const string Scope = "QudL10n.WorldExploration.TravelEncounter";

        private static string Prompt(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.DeclaredField(typeof(EncounterEntry), nameof(EncounterEntry.Text));
            var confirm = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo));
            int sink = code.FindIndex(op => op.Calls(confirm));
            int source = sink < 0 ? -1 : code.FindLastIndex(sink, op => op.LoadsField(text));
            if (source >= 0 && source + 1 < sink && PlaceNameGenerationPatch.Unlabelled(code[source + 1]))
                code.Insert(source + 1, CodeInstruction.Call(typeof(TravelEncounterDisplayPatch), nameof(Prompt)));
            return code;
        }
    }

    [HarmonyPatch(typeof(TeleportGate), nameof(TeleportGate.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
    internal static class RingGateDisplayPatch
    {
        private const string Scope = "QudL10n.WorldExploration.RingGate";
        private static readonly string[] Orders = { "moon", "sun", "fool", "milk" };
        private static readonly string[] Prefixes = { "Aleph-", "Bet-", "Gimel-", "Daled-", "He-" };

        private static string Name(string raw, Zone zone)
        {
            string template = ClassicInterfaceText.Find(Scope, "Name");
            if (template == null || The.ZoneManager.GetZoneProperty(zone.ZoneID, "TeleportGateNameRoot") is not string root
                || root.Length == 0 || !raw.StartsWith(root, StringComparison.Ordinal))
                return raw;
            string suffix = raw[root.Length..];
            for (int i = 0; i < Orders.Length; i++)
            {
                string stock = Orders[i];
                string order = Strings._S("RingGateBuilder GateName OrderWord " + (i == 3 ? "3+" : i.ToString()), stock);
                if (suffix != " " + stock + " gate" && suffix != "·" + order + "门" && suffix != " " + order + " 门")
                    continue;
                string prefix = "";
                for (int index = 0; index < Prefixes.Length; index++)
                {
                    string original = Prefixes[index];
                    string localized = Strings._S("RingGateBuilder GateName PrefixRoot " + (index == 4 ? "4+" : index.ToString()), original);
                    if (root.StartsWith(original, StringComparison.Ordinal))
                        root = root[original.Length..];
                    else if (root.StartsWith(localized, StringComparison.Ordinal))
                        root = root[localized.Length..];
                    else
                        continue;
                    prefix = localized;
                    break;
                }
                return root.Length == 0 ? raw : template.StartReplace()
                    .SetArgument("root", prefix + NativeParameterReplacers.StripRoundMarks(PlaceText.PresentDecorated(root)), Silent: true)
                    .SetArgument("order", order, Silent: true).ToString();
            }
            return raw;
        }

        private static void Replace(GetDisplayNameEvent display, string raw, int order, Zone zone)
            => display.ReplacePrimaryBase(display.ForSort ? raw : Name(raw, zone), order);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var primary = AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.ReplacePrimaryBase));
            var zoneId = AccessTools.PropertyGetter(typeof(Zone), nameof(Zone.ZoneID));
            int property = code.FindIndex(op => op.LoadsConstant("TeleportGateName"));
            int display = code.FindIndex(op => op.Calls(primary));
            if (property > 1 && display > property && code[property - 1].Calls(zoneId) && code[property - 2].IsLdloc())
            {
                code.Insert(display, CodeInstruction.LoadLocal(code[property - 2].LocalIndex()).MoveLabelsFrom(code[display]));
                code[display + 1].opcode = OpCodes.Call;
                code[display + 1].operand = AccessTools.DeclaredMethod(typeof(RingGateDisplayPatch), nameof(Replace));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ShrineDesecrationLiquidPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
            => PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Shrine), nameof(Shrine.DesecrateShrine)))
                .Where(op => op.opcode == OpCodes.Ldftn).Select(op => op.operand).OfType<MethodInfo>()
                .Where(method => method.DeclaringType?.DeclaringType == typeof(Shrine) && method.ReturnType == typeof(string)
                    && PatchProcessor.GetOriginalInstructions(method).Any(op => op.LoadsConstant("Shrine choose liquid choice")));

        private static void Postfix(string __0, ref string __result)
        {
            if (__0 is "blood" or "putrid" && ClassicInterfaceText.Find("QudL10n.WorldExploration.Desecration", "Liquid") is string template
                && LiquidVolume.GetLiquid(__0) is { } liquid)
                __result = template.StartReplace().SetArgument("name", NativeParameterReplacers.StripRoundMarks(liquid.GetName()), Silent: true).ToString();
        }
    }

    [HarmonyPatch]
    internal static class HistoricMissingLocationPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddVillages));
            yield return AccessTools.Method(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddSultanHistoryLocations));
        }

        private static string RegionName(string source, HistoricEntitySnapshot snapshot)
            => QuestText.IsChinese && !snapshot.hasProperty("newName") && PlaceText.TryText("Unknown:Region", out string text)
                ? text : PlaceText.Present(source);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool village = original.Name == nameof(JoppaWorldBuilder.AddVillages);
            string property = village ? "name" : "newName";
            var read = AccessTools.Method(typeof(HistoricEntitySnapshot), nameof(HistoricEntitySnapshot.GetProperty));
            var add = AccessTools.Method(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddSecret));
            int secret = code.FindIndex(op => op.Calls(add));
            int snapshot = Enumerable.Range(3, code.Count - 3).FirstOrDefault(i => code[i].Calls(read)
                && code[i - 2].LoadsConstant(property) && code[i - 1].LoadsConstant("unknown")
                && code[i - 3].opcode == OpCodes.Ldloc_S);
            if (secret < 0 || snapshot < 3
                || code.Count(op => op.Calls(add)) != 1 || !PlaceNameGenerationPatch.Unlabelled(code[secret + 1]))
                return code;
            var load = code[snapshot - 3];
            int reveal = village ? -1 : code.FindIndex(op => op.LoadsConstant("You discover =regionName=."));
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument));
            if (!village && (reveal < 0 || reveal + 5 >= code.Count || !code[reveal + 2].LoadsConstant("regionName")
                || !code[reveal + 5].Calls(set) || !PlaceNameGenerationPatch.Unlabelled(code[reveal + 4])))
                return code;
            code.InsertRange(secret + 1, new[] { new CodeInstruction(load.opcode, load.operand),
                new CodeInstruction(OpCodes.Ldstr, property), new CodeInstruction(OpCodes.Ldstr, village ? "Village" : "Region"),
                CodeInstruction.Call(typeof(PlaceText), nameof(PlaceText.RememberMissing)) });
            if (!village)
                code.InsertRange(reveal + 4, new[] { new CodeInstruction(load.opcode, load.operand),
                    CodeInstruction.Call(typeof(HistoricMissingLocationPatch), nameof(RegionName)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ConfusionNameDisplayPatch
    {
        // Physics caches the original alias. Keep the display alive only while that alias is in use.
        private static readonly ConditionalWeakTable<string, string> aliases = new();

        internal static void Record(string original, string syllables)
        {
            if (!string.IsNullOrEmpty(original) && !string.IsNullOrEmpty(syllables)
                && PlaceText.TryText("ConfusionName", out string template))
                aliases.GetValue(original, _ => template.StartReplace().SetArgument("name", syllables).ToString());
        }

        internal static string Present(string original)
            => QuestText.IsChinese && original != null && aliases.TryGetValue(original, out string display) ? display : original;

        [HarmonyPatch(typeof(Physics), nameof(Physics.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> ObjectName(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var cache = AccessTools.Field(typeof(Physics), nameof(Physics.ConfusedName));
            var sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i - 1].LoadsField(cache)
                && code[i].operand is MethodInfo call && call.Name == nameof(GetDisplayNameEvent.ReplaceEntirety)
                && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0], CodeInstruction.Call(typeof(ConfusionNameDisplayPatch), nameof(Present)));
            return code;
        }

        [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.ConfusedNameMaker))]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> TemplateName(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.operand is MethodInfo call && call.DeclaringType == typeof(NameMaker)
                    && call.Name == nameof(NameMaker.MakeName) && call.ReturnType == typeof(string))
                    yield return CodeInstruction.Call(typeof(ConfusionNameDisplayPatch), nameof(Present));
            }
        }
    }

    [HarmonyPatch(typeof(NameStyle), nameof(NameStyle.Generate))]
    internal static class PlaceNameGenerationPatch
    {
        private sealed class Draw
        {
            internal readonly string Style;
            internal readonly StringBuilder Raw = new StringBuilder();
            internal readonly StringBuilder Text = new StringBuilder();
            internal bool Valid = true;
            internal string Template;
            internal Dictionary<string, string> Arguments;
            internal Dictionary<string, string> GodhedWords;
            internal bool Lair;
            internal List<string> Phrase;

            internal Draw(string style) => Style = style;
        }

        private static readonly string[] Pools = { "prefixes", "infixes", "postfixes" };
        private static readonly MethodInfo Clear = AccessTools.Method(typeof(StringBuilder), nameof(StringBuilder.Clear));
        private static readonly MethodInfo AppendString = AccessTools.Method(typeof(StringBuilder), nameof(StringBuilder.Append), new[] { typeof(string) });
        private static readonly MethodInfo ApplyFormats = AccessTools.Method(typeof(NameStyle), nameof(NameStyle.ApplyFormats), new[] { typeof(string) });
        private static readonly MethodInfo ExpandSpice = AccessTools.DeclaredMethod(typeof(NameStyle), "ExpandSpice");
        private delegate string SpiceExpansion(NameStyle style, string query, GameObject entity);
        private static readonly SpiceExpansion ReadSpice = AccessTools.MethodDelegate<SpiceExpansion>(ExpandSpice);

        private static Draw Begin(NameStyle style, GameObject entity)
        {
            if (!QuestText.IsChinese)
                return null;
            if (BeginLair(style) is Draw lair)
                return lair;
            if (HeroTitleText.IsGodhed(style.Name))
                return new Draw(style.Name) { GodhedWords = new Dictionary<string, string>(StringComparer.Ordinal) };
            return entity == null && (IsConfusion(style.Name) ||
                style.Format == "TitleCase" && The.Game?.StringGameState != null
                && (style.Name is "Chiliad Qudish Site" or "Eater" or "Qudish" or "Qudish Site" || IsSettlement(style.Name)))
                ? new Draw(style.Name) : null;
        }

        private static Draw BeginLair(NameStyle style)
            => LairNameRun.Active
                ? new Draw(style.Name) { Lair = true, Phrase = style.Name == "Issachari" ? new List<string>(3) : null }
                : null;

        private static bool IsConfusion(string style) => style is "Confused" or "FuriousConfused";

        private static bool IsSettlement(string style) => style == "Goatfolk Site" || style == "Qlippoth Site";

        private static string CaptureTemplate(string template, Dictionary<string, string> arguments, Draw draw)
        {
            if (draw != null && (draw.Lair || IsSettlement(draw.Style) || draw.GodhedWords != null))
            {
                draw.Template = template;
                draw.Arguments = arguments;
            }
            return template;
        }

        private static string ExpandHeroSpice(NameStyle style, string query, GameObject entity, Draw draw)
        {
            if (draw?.GodhedWords == null || query is not ("spice.nouns.!random" or "spice.adjectives.!random")
                || HistoricSpice.root?["nativeTemplateReview"] == null)
                return ReadSpice(style, query, entity);
            var previous = ScopedSpiceDrawPatch.Annal;
            var choices = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = choices;
            try
            {
                string raw = ReadSpice(style, query, entity);
                choices.BeginReplay();
                string localized = ReadSpice(style, "spice.nativeTemplateReview." + query["spice.".Length..], entity);
                if (choices.ReplayedExactly && !string.IsNullOrEmpty(localized) && localized.Any(character => character is >= '\u3400' and <= '\u9fff')
                    && !localized.Contains("<undefined") && !localized.Contains('='))
                    draw.GodhedWords[raw] = localized;
                return raw;
            }
            finally { ScopedSpiceDrawPatch.Annal = previous; }
        }

        private static string SettlementPart(Draw draw, string key, string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('=') >= 0 || value.IndexOf('<') >= 0)
                return null;
            if (key == "name" && draw.Valid && value == draw.Raw.ToString().Trim())
                return draw.Text.ToString();
            if (PlaceText.TryText("SettlementValue:" + QuestText.Part(draw.Style) + "=" + key + "=" + value, out string reviewed))
                return reviewed;
            if (key == "name" || key == "sultan")
            {
                string displayed = PlaceText.Present(value);
                if (displayed != value)
                    return displayed;
            }
            return null;
        }

        private static string SettlementName(Draw draw, string original)
        {
            string source = draw.Template;
            if (source == null || !PlaceText.TryText("Settlement:" + QuestText.Part(draw.Style) + source, out string format))
                return null;
            // The archived settlement frames have exactly two adjacent simple parameters.
            var names = source.Split('=').Where(name => name.Length != 0).ToArray();
            if (names.Length != 2 || !draw.Arguments.TryGetValue(names[0], out string first)
                || !draw.Arguments.TryGetValue(names[1], out string second) || string.Concat(first, second).Trim() != original)
                return null;
            string shownFirst = SettlementPart(draw, names[0], first);
            string shownSecond = SettlementPart(draw, names[1], second);
            if (string.IsNullOrEmpty(shownFirst) || string.IsNullOrEmpty(shownSecond))
                return null;
            return format.StartReplace().SetArgument(names[0], shownFirst, Silent: true)
                .SetArgument(names[1], shownSecond, Silent: true).ToString();
        }

        private static StringBuilder Append(StringBuilder buffer, string piece, Draw draw, int pool)
        {
            if (draw != null && draw.Valid && !string.IsNullOrEmpty(piece))
            {
                draw.Raw.Append(piece);
                if (pool < 0)
                    draw.Text.Append('·');
                else if (draw.Lair)
                {
                    string value = LairNamePools.Styles.GetValueOrDefault(draw.Style)?.Translate(pool, piece);
                    if (value == null)
                        draw.Valid = false;
                    else if (draw.Phrase != null)
                        draw.Phrase.Add(value);
                    else
                        draw.Text.Append(value);
                }
                else if (PlaceText.TrySyllable(draw.Style, Pools[pool], piece, out string value))
                    draw.Text.Append(value);
                else
                    draw.Valid = false;
            }
            return buffer.Append(piece);
        }

        private static string LairName(Draw draw, string root)
        {
            string localized = null;
            if (draw.Valid && draw.Raw.ToString().Trim() == root)
                localized = draw.Phrase is { Count: 3 }
                    ? draw.Phrase[1].Replace("{}", draw.Phrase[2], StringComparison.Ordinal) + draw.Phrase[0]
                    : draw.Text.ToString();
            if (string.IsNullOrEmpty(localized))
                localized = LairNameRun.Localized(root);
            if (localized == null || draw.Template == null)
                return localized;

            const string prefix = "QudNativeReview Name Style ";
            string context = prefix + draw.Style;
            string frame = ClassicInterfaceText.Find(context, "Template " + draw.Template);
            if (frame == null || draw.Arguments == null)
                return null;
            var builder = frame.StartReplace().SetArgument("name", localized, Silent: true);
            foreach (var (key, raw) in draw.Arguments)
            {
                if (key == "name" || !frame.Contains("=" + key + "=", StringComparison.Ordinal))
                    continue;
                string value = LairNameRun.Localized(raw) ?? ClassicInterfaceText.Find(context, "Value =" + key + "=" + raw);
                if (value == null)
                    return null;
                builder.SetArgument(key, value, Silent: true);
            }
            return builder.ToString();
        }

        private static string Finish(NameStyle style, string name, Draw draw, string root, GameObject entity)
        {
            string original = style.ApplyFormats(name);
            if (draw?.Lair == true)
                LairNameRun.Remember(original, LairName(draw, root));
            else if (draw?.GodhedWords != null)
                HeroTitleText.Record(style, original, draw.Template, draw.Arguments, draw.GodhedWords);
            else if (draw != null && IsSettlement(draw.Style))
                PlaceText.Remember(original, SettlementName(draw, name));
            else if (draw != null && draw.Valid && string.Equals(draw.Raw.ToString().Trim(), name, StringComparison.Ordinal))
            {
                if (IsConfusion(draw.Style))
                    ConfusionNameDisplayPatch.Record(original, draw.Text.ToString());
                else
                    PlaceText.Remember(original, draw.Text.ToString());
            }
            else if (entity == null && style.Base == "Qudish Site" && style.Format == "AsIs" && QuestText.IsChinese
                && !string.IsNullOrEmpty(style.Name) && !string.IsNullOrEmpty(root) && name.EndsWith(root, StringComparison.Ordinal))
            {
                string displayedRoot = PlaceText.Present(root);
                string prefix = name.Substring(0, name.Length - root.Length);
                if (displayedRoot != root && PlaceText.TryText("Terrain:" + QuestText.Part(style.Name) + prefix, out string template))
                    PlaceText.Remember(original, template.StartReplace().SetArgument("name", displayedRoot, Silent: true).ToString());
            }
            return original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            int clear = code.FindIndex(instruction => instruction.Calls(Clear));
            int finish = code.FindIndex(instruction => instruction.Calls(ApplyFormats));
            if (clear <= 0 || clear + 1 >= code.Count || finish <= clear || code[clear + 1].opcode != OpCodes.Pop
                || !(code[clear - 1].operand is FieldInfo field) || field.DeclaringType != typeof(NameStyle) || field.Name != "SB"
                || code.Count(instruction => instruction.Calls(Clear)) != 1 || code.Count(instruction => instruction.Calls(ApplyFormats)) != 1)
                return code;

            var stores = new List<(int Index, int Pool)>();
            for (int i = clear + 2; i < finish; i++)
            {
                if (!code[i].Calls(AppendString))
                    continue;
                var before = code[i - 1].operand;
                if (before is FieldInfo separator && separator.DeclaringType == typeof(NameStyle)
                    && (separator.Name == nameof(NameStyle.HyphenSeparator) || separator.Name == nameof(NameStyle.NameSeparator)))
                    stores.Add((i, -1));
                else if (before is MethodInfo draw && draw.DeclaringType == typeof(NameElementExtensions)
                    && draw.Name == nameof(NameElementExtensions.GetRandomNameElement) && draw.IsGenericMethod)
                {
                    int pool = Array.IndexOf(new[] { typeof(NamePrefix), typeof(NameInfix), typeof(NamePostfix) }, draw.GetGenericArguments()[0]);
                    if (pool >= 0)
                        stores.Add((i, pool));
                }
            }
            int templates = code.FindIndex(instruction => instruction.operand is FieldInfo value
                && value.DeclaringType == typeof(NameStyle) && value.Name == nameof(NameStyle.Templates));
            var startReplace = AccessTools.Method(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) });
            int start = code.FindIndex(instruction => instruction.Calls(startReplace));
            int dictionary = code.FindIndex(instruction => instruction.opcode == OpCodes.Newobj
                && instruction.operand is ConstructorInfo ctor && ctor.DeclaringType == typeof(Dictionary<string, string>));
            if (!stores.Select(store => store.Pool).SequenceEqual(new[] { 0, -1, 1, -1, 2, -1, -1 })
                || stores.Any(store => !Unlabelled(code[store.Index])) || !Unlabelled(code[finish])
                || templates <= stores.Last().Index + 2 || templates >= finish
                || code[templates - 1].opcode != OpCodes.Ldarg_0 || code[templates - 1].blocks.Count != 0
                || code[templates - 2].opcode != OpCodes.Stloc_1 || code[finish - 1].opcode != OpCodes.Ldloc_1
                || dictionary <= templates || start <= dictionary + 1 || start >= finish || !Unlabelled(code[start])
                || code[dictionary + 1].opcode != OpCodes.Stloc_S || !(code[dictionary + 1].operand is LocalBuilder))
                return code;

            var local = generator.DeclareLocal(typeof(Draw));
            var baseName = generator.DeclareLocal(typeof(string));
            code[finish] = CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(Finish));
            code.InsertRange(finish, new[]
            {
                new CodeInstruction(OpCodes.Ldloc, local),
                new CodeInstruction(OpCodes.Ldloc, baseName),
                new CodeInstruction(OpCodes.Ldarg_1),
            });
            code.InsertRange(start, new[]
            {
                new CodeInstruction(OpCodes.Ldloc_S, code[dictionary + 1].operand),
                new CodeInstruction(OpCodes.Ldloc, local),
                CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(CaptureTemplate)),
            });
            // Both the raw-roll and the recursive base branch reach the original template selection here.
            var captureBase = new CodeInstruction(OpCodes.Ldloc_1);
            captureBase.labels.AddRange(code[templates - 1].labels);
            code[templates - 1].labels.Clear();
            code.InsertRange(templates - 1, new[] { captureBase, new CodeInstruction(OpCodes.Stloc, baseName) });
            foreach (var store in stores.AsEnumerable().Reverse())
            {
                code[store.Index] = CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(Append));
                code.InsertRange(store.Index, new[]
                {
                    new CodeInstruction(OpCodes.Ldloc, local),
                    new CodeInstruction(OpCodes.Ldc_I4, store.Pool),
                });
            }
            code.InsertRange(clear + 2, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(Begin)),
                new CodeInstruction(OpCodes.Stloc, local),
            });
            for (int i = code.Count - 1; i >= 0; i--)
                if (code[i].Calls(ExpandSpice))
                {
                    code[i].opcode = OpCodes.Call;
                    code[i].operand = AccessTools.DeclaredMethod(typeof(PlaceNameGenerationPatch), nameof(ExpandHeroSpice));
                    code.Insert(i, new CodeInstruction(OpCodes.Ldloc, local).MoveLabelsFrom(code[i]));
                }
            code.InsertRange(0, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(BeginLair)),
                new CodeInstruction(OpCodes.Stloc, local) });
            return code;
        }

        internal static bool Unlabelled(CodeInstruction instruction) => instruction.labels.Count == 0 && instruction.blocks.Count == 0;
    }

    [HarmonyPatch(typeof(QudHistoryFactory), nameof(QudHistoryFactory.NameRuinsSite),
        new[] { typeof(History), typeof(bool), typeof(string) },
        new[] { ArgumentType.Normal, ArgumentType.Out, ArgumentType.Out })]
    internal static class RuinsNamePatch
    {
        private sealed class NameDisplay
        {
            internal string Text;
        }

        [ThreadStatic] private static NameDisplay capturing;

        internal static string Generate(History history, out bool proper, out string root, out string display)
        {
            display = null;
            if (!QuestText.IsChinese)
                return QudHistoryFactory.NameRuinsSite(history, out proper, out root);
            var previous = capturing;
            var current = new NameDisplay();
            capturing = current;
            try
            {
                string result = QudHistoryFactory.NameRuinsSite(history, out proper, out root);
                display = current.Text;
                return result;
            }
            finally
            {
                capturing = previous;
            }
        }

        private static void Remember(string source, string display)
        {
            PlaceText.Remember(source, display);
            if (capturing != null)
                capturing.Text = display;
        }

        private static string PresentRoot(string root)
        {
            string display = PlaceText.Present(root);
            if (display != root || string.IsNullOrEmpty(root))
                return display;

            const string style = "Qudish Site";
            string source = root.ToLowerInvariant();
            string resolved = null;
            for (int prefixEnd = 1; prefixEnd < source.Length; prefixEnd++)
            {
                if (!PlaceText.TrySyllable(style, "prefixes", source[..prefixEnd], out string prefix))
                    continue;
                for (int suffixStart = prefixEnd; suffixStart < source.Length; suffixStart++)
                {
                    int start = prefixEnd;
                    int end = suffixStart;
                    string firstJoin = "", secondJoin = "", infix = "";
                    if (source[start] == '-')
                    {
                        start++;
                        firstJoin = "·";
                    }
                    if (end > start && source[end - 1] == '-')
                    {
                        end--;
                        secondJoin = "·";
                    }
                    if (end < start || start >= source.Length
                        || !PlaceText.TrySyllable(style, "postfixes", source[suffixStart..], out string suffix)
                        || (end > start && !PlaceText.TrySyllable(style, "infixes", source[start..end], out infix)))
                        continue;
                    string candidate = prefix + firstJoin + infix + secondJoin + suffix;
                    if (resolved != null && resolved != candidate)
                        return root;
                    resolved = candidate;
                }
            }
            return resolved ?? root;
        }

        private static string RememberRoot(string root)
        {
            if (QuestText.IsChinese)
                Remember(root, PresentRoot(root));
            return root;
        }

        private static bool TryModifier(HistoricEntitySnapshot snapshot, string property, string original, out string translated)
        {
            translated = null;
            return snapshot.TryGetProperty(property, out string pool)
                && TryModifier(pool, original, out translated);
        }

        private static bool TryModifier(string pool, string original, out string translated)
            => PlaceText.TryText("Ruins:" + QuestText.Part(pool) + original.ToLowerInvariant(), out translated);

        internal static string StoredName(JournalMapNote note)
        {
            string source = note.Text;
            var state = The.Game?.StringGameState;
            if (string.IsNullOrEmpty(note.ID) || string.IsNullOrEmpty(source)
                || state == null || !state.TryGetValue(note.ID + "_NameRoot", out string root)
                || string.IsNullOrEmpty(root))
                return source;
            string display = PresentRoot(root);
            if (display == root)
                return source;
            string name = source.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? source[4..]
                : source.StartsWith("该 ", StringComparison.Ordinal) ? source[2..] : source;
            if (name.Equals(root, StringComparison.OrdinalIgnoreCase))
                return display;

            IEnumerable<string> Modifiers(string table, string word)
            {
                var pools = HistoricSpice.root?[table];
                if (pools == null)
                    yield break;
                foreach (var pool in pools)
                    if (TryModifier((string)pool, word, out string value))
                        yield return value;
            }

            var candidates = new HashSet<string>(StringComparer.Ordinal);
            if (name.StartsWith(root + " ", StringComparison.OrdinalIgnoreCase))
                foreach (string word in Modifiers("@siteModifiers1", name[(root.Length + 1)..]))
                    candidates.Add(display + word);
            if (name.EndsWith(" " + root, StringComparison.OrdinalIgnoreCase))
            {
                string words = name[..^(root.Length + 1)];
                foreach (string word in Modifiers("@siteModifiers2", words))
                    candidates.Add(word + display);
                for (int space = words.IndexOf(' '); space >= 0; space = words.IndexOf(' ', space + 1))
                    foreach (string first in Modifiers("@siteModifiers2", words[..space]))
                    foreach (string second in Modifiers("@siteModifiers1", words[(space + 1)..]))
                        candidates.Add(first + second + display);
            }
            return candidates.Count == 1 ? candidates.Single() : source;
        }

        internal static string RememberName(string original, string root, HistoricEntitySnapshot parameters, string article, int roll)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(original) || parameters == null || roll < 15 || roll >= 60)
                return original;
            string name = original;
            if (roll < 45 && !string.IsNullOrEmpty(article))
            {
                if (!name.StartsWith(article + " ", StringComparison.OrdinalIgnoreCase))
                    return original;
                name = name.Substring(article.Length + 1);
            }
            string displayRoot = PresentRoot(root);
            if (!string.IsNullOrEmpty(root) && displayRoot == root)
                return original;
            if (roll < 30)
            {
                string suffix = name;
                if (!string.IsNullOrEmpty(root))
                {
                    if (!name.StartsWith(root + " ", StringComparison.OrdinalIgnoreCase))
                        return original;
                    suffix = name.Substring(root.Length + 1);
                }
                if (TryModifier(parameters, "@siteTopology1", suffix, out string modifier))
                    Remember(original, displayRoot + modifier);
                return original;
            }
            if (!string.IsNullOrEmpty(root))
            {
                if (!name.EndsWith(" " + root, StringComparison.OrdinalIgnoreCase))
                    return original;
                name = name.Substring(0, name.Length - root.Length - 1);
            }
            if (roll < 45)
            {
                if (TryModifier(parameters, "@siteTopology2", name, out string modifier))
                    Remember(original, modifier + displayRoot);
                return original;
            }
            string pair = null;
            for (int boundary = name.IndexOf(' '); boundary >= 0; boundary = name.IndexOf(' ', boundary + 1))
            {
                if (!TryModifier(parameters, "@siteTopology2", name.Substring(0, boundary), out string first)
                    || !TryModifier(parameters, "@siteTopology1", name.Substring(boundary + 1), out string second))
                    continue;
                string candidate = first + second;
                if (pair != null && pair != candidate)
                    return original;
                pair = candidate;
            }
            if (pair != null)
                Remember(original, pair + displayRoot);
            return original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int i = code.FindIndex(instruction => instruction.opcode == OpCodes.Ldstr
                && Equals(instruction.operand, "QudHistoryFactory Name Sanitize"));
            int rootReturn = code.FindIndex(instruction => instruction.opcode == OpCodes.Ret);
            var stringify = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var locals = original.GetMethodBody()?.LocalVariables;
            if (rootReturn < 2 || rootReturn >= i || code[rootReturn - 2].opcode != OpCodes.Ldarg_2
                || code[rootReturn - 1].opcode != OpCodes.Ldind_Ref || !PlaceNameGenerationPatch.Unlabelled(code[rootReturn])
                || i + 8 != code.Count - 1 || code[i + 1].opcode != OpCodes.Ldstr
                || !Equals(code[i + 1].operand, "=name|trim|slim|title=") || !code[i + 7].Calls(stringify)
                || code[i + 8].opcode != OpCodes.Ret || !PlaceNameGenerationPatch.Unlabelled(code[i + 8])
                || locals == null || locals.Count < 4 || locals[0].LocalType != typeof(HistoricEntitySnapshot)
                || locals[2].LocalType != typeof(string) || locals[3].LocalType != typeof(int))
                return code;
            // Reuse the snapshot chosen by the game and the already-formatted modifiers.
            code.InsertRange(i + 8, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Ldind_Ref),
                new CodeInstruction(OpCodes.Ldloc_0),
                new CodeInstruction(OpCodes.Ldloc_2),
                new CodeInstruction(OpCodes.Ldloc_3),
                CodeInstruction.Call(typeof(RuinsNamePatch), nameof(RememberName)),
            });
            code.Insert(rootReturn, CodeInstruction.Call(typeof(RuinsNamePatch), nameof(RememberRoot)));
            return code;
        }
    }

    [HarmonyPatch(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.BuildMutableEncounters))]
    internal static class RuinsSiteRegistrationPatch
    {
        private static string AddSecret(JoppaWorldBuilder builder, string zoneId, string name, string[] attributes,
            string category, string id, bool revealed, bool silent, string display)
        {
            string secret = builder.AddSecret(zoneId, name, attributes, category, id, revealed, silent);
            PlaceText.RememberNote(secret, name, display);
            return secret;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var name = AccessTools.DeclaredMethod(typeof(QudHistoryFactory), nameof(QudHistoryFactory.NameRuinsSite),
                new[] { typeof(History), typeof(bool).MakeByRefType(), typeof(string).MakeByRefType() });
            var add = AccessTools.DeclaredMethod(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddSecret));
            int[] routes = Enumerable.Range(0, code.Count).Where(index => code[index].Calls(name)).ToArray();
            if (routes.Length != 2)
                return code;
            int[] notes = routes.Select(index => code.FindIndex(index + 1, op => op.Calls(add))).ToArray();
            if (notes[0] < 0 || notes[0] >= routes[1] || notes[1] < 0)
                return code;
            var display = generator.DeclareLocal(typeof(string));
            for (int route = routes.Length - 1; route >= 0; route--)
            {
                var note = code[notes[route]];
                code.Insert(notes[route], new CodeInstruction(OpCodes.Ldloc, display).MoveLabelsFrom(note));
                note.opcode = OpCodes.Call;
                note.operand = AccessTools.DeclaredMethod(typeof(RuinsSiteRegistrationPatch), nameof(AddSecret));
                var site = code[routes[route]];
                code.Insert(routes[route], new CodeInstruction(OpCodes.Ldloca, display).MoveLabelsFrom(site));
                site.operand = AccessTools.DeclaredMethod(typeof(RuinsNamePatch), nameof(RuinsNamePatch.Generate));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ZoneCaptionPatch
    {
        private static readonly MethodInfo Status = AccessTools.Method(typeof(PlayerStatusBar), "BeginEndTurn");
        private static readonly MethodInfo SidebarRender = AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Status, SidebarRender }.Where(method => method != null);

        private static string StatusCaption(Zone zone) => PlaceText.ZoneCaption(zone.DisplayName, zone.ZoneID);

        private static string SidebarCaption(WorldFactory factory, string zoneId)
            => PlaceText.ZoneCaption(factory.ZoneDisplayName(zoneId), zoneId);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool modern = original == Status;
            var getter = modern ? AccessTools.PropertyGetter(typeof(Zone), nameof(Zone.DisplayName))
                : AccessTools.Method(typeof(WorldFactory), nameof(WorldFactory.ZoneDisplayName));
            var matches = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(getter)).ToArray();
            if (matches.Length != (modern ? 2 : 1) || matches.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            foreach (int i in matches)
                code[i] = CodeInstruction.Call(typeof(ZoneCaptionPatch), modern ? nameof(StatusCaption) : nameof(SidebarCaption));
            return code;
        }
    }

    [HarmonyPatch(typeof(LocationFinder), nameof(LocationFinder.TriggerFind))]
    internal static class LocationDiscoveryNamePatch
    {
        private static string Present(string original, JournalMapNote note)
        {
            if (!QuestText.IsChinese)
                return original;
            string display = PlaceText.MapName(note);
            return display == note.Text ? original : display;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getNote = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.GetMapNote), new[] { typeof(string) });
            var revealed = AccessTools.Field(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Revealed));
            int noteStore = code.FindIndex(op => op.Calls(getNote)) + 1;
            int join = code.FindIndex(op => op.LoadsField(revealed)) - 1;
            if (noteStore <= 0 || join <= noteStore || !code[noteStore].IsStloc() || !code[join].IsLdloc()
                || code[noteStore].LocalIndex() != code[join].LocalIndex() || !code[join - 1].IsStloc()
                || code[join].labels.Count == 0 || code[join].blocks.Count != 0)
                return code;

            // All native location-name branches meet here before the popup and journal use the name.
            int nameLocal = code[join - 1].LocalIndex();
            var name = CodeInstruction.LoadLocal(nameLocal);
            name.labels.AddRange(code[join].labels);
            code[join].labels.Clear();
            code.InsertRange(join, new[] { name, CodeInstruction.LoadLocal(code[noteStore].LocalIndex()),
                CodeInstruction.Call(typeof(LocationDiscoveryNamePatch), nameof(Present)), CodeInstruction.StoreLocal(nameLocal) });
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalMapNote), nameof(JournalMapNote.GetDisplayText))]
    internal static class MapNoteDisplayPatch
    {
        private static void Postfix(JournalMapNote __instance, ref string __result)
        {
            string source = __instance.Text;
            string display = PlaceText.MapName(__instance);
            if (display != source && !string.IsNullOrEmpty(source) && __result != null
                && __result.StartsWith(source, StringComparison.Ordinal))
            {
                string marker = JournalRecordText.Present(__instance) != source ? JournalRecordText.Mark : "";
                __result = display + marker + __result.Substring(source.Length);
            }
        }
    }

    [HarmonyPatch(typeof(JournalMapNote), nameof(JournalMapNote.Reveal))]
    internal static class MapNoteRevealPatch
    {
        internal static string Render(string original, JournalMapNote note, bool forgotten)
        {
            if (!QuestText.IsChinese)
                return original;
            bool ruins = forgotten && (note.Category == "Ruins" || note.Category == "Ruins with Becoming Nooks");
            string key = "Reveal:" + note.Category + (ruins ? " (forgotten)" : "");
            if (!PlaceText.TryText(key, out string template) || !PlaceText.TryText("Tab:Locations", out string tab))
                return original;
            var builder = template.StartReplace().SetArgument("tab", tab, Silent: true);
            if (!ruins)
                builder.SetArgument("place", PlaceText.MapName(note) ?? "", Silent: true);
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var message = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage));
            var forgotten = AccessTools.Method(typeof(QudHistoryFactory), nameof(QudHistoryFactory.GetForgottenRuinsName));
            int flag = code.FindIndex(instruction => instruction.Calls(forgotten));
            int i = code.FindIndex(instruction => instruction.Calls(message));
            if (flag < 0 || flag + 2 >= code.Count || code[flag + 2].opcode != OpCodes.Stloc_1
                || i < 2 || code[i - 2].opcode != OpCodes.Ldloc_2 || code[i - 1].opcode != OpCodes.Ldnull
                || code.Count(instruction => instruction.Calls(message)) != 1 || !PlaceNameGenerationPatch.Unlabelled(code[i - 1]))
                return code;
            code.InsertRange(i - 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldloc_1),
                CodeInstruction.Call(typeof(MapNoteRevealPatch), nameof(Render)),
            });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TerminalScreenDisplayPatch
    {
        private const string GritGate = "QudL10n.DialogueFaction.Terminal";
        private static readonly MethodInfo Classic = AccessTools.Method(typeof(TerminalScreen), nameof(TerminalScreen.Update));
        private static readonly MethodInfo ModernText = AccessTools.PropertyGetter(typeof(TerminalScreen), nameof(TerminalScreen.RenderedTextForModernUI));

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return Classic;
            yield return ModernText;
            var stateMachine = AccessTools.Method(typeof(CyberneticsTerminalScreen), nameof(CyberneticsTerminalScreen.GetMenuItems))
                .GetCustomAttribute<IteratorStateMachineAttribute>();
            if (stateMachine != null)
                yield return AccessTools.Method(stateMachine.StateMachineType, "MoveNext");
        }

        internal static string Translate(string raw, string scope) => QuestText.IsChinese && raw != null
            && Strings.TryGetString(scope, raw.Replace("\r\n", "\n"), out string text) && !string.IsNullOrEmpty(text) ? text : raw;

        private static string MainText(TerminalScreen screen)
        {
            if (!QuestText.IsChinese || screen.MainText == null)
                return screen.MainText;
            return screen switch
            {
                GritGateTerminalScreen => Translate(screen.MainText, GritGate),
                CyberneticsScreen => CyberneticsTerminalText.Page(screen, screen.MainText),
                _ => screen.MainText,
            };
        }

        private static string Option(TerminalScreen screen, int index)
        {
            string raw = screen.Options[index];
            if (!QuestText.IsChinese || raw == null)
                return raw;
            if (screen is CyberneticsScreen)
                return CyberneticsTerminalText.Option(screen, index, raw);
            if (screen is not GritGateTerminalScreen)
                return raw;
            const string raise = "Overclock chromelings (+10 QN, current level: {{C|";
            const string lower = "Reduce clock on chromelings (-10 QN, current level: {{C|";
            string prefix = raw.StartsWith(raise, StringComparison.Ordinal) ? raise
                : raw.StartsWith(lower, StringComparison.Ordinal) ? lower : null;
            if (prefix == null)
                return raw is "Overclock" or "ReduceClock" ? raw : Translate(raw, GritGate);
            string ending = prefix == raise ? "}}). [{{R|-22.5 amps}}]" : "}}). [{{G|+22.5 amps}}]";
            return raw.Length > prefix.Length + ending.Length && raw.EndsWith(ending, StringComparison.Ordinal)
                && int.TryParse(raw.Substring(prefix.Length, raw.Length - prefix.Length - ending.Length), out int level)
                && Strings.TryGetString(GritGate, prefix == raise ? "Overclock" : "ReduceClock", out string frame)
                ? frame.StartReplace().SetArgument("level", level, Silent: true).ToString() : raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            bool classic = __originalMethod == Classic;
            if (classic || __originalMethod == ModernText)
            {
                var main = AccessTools.Field(typeof(TerminalScreen), nameof(TerminalScreen.MainText));
                var reads = code.Where(op => op.LoadsField(main)).ToArray();
                if (reads.Length != 1)
                    return code;
                reads[0].opcode = OpCodes.Call;
                reads[0].operand = AccessTools.Method(typeof(TerminalScreenDisplayPatch), nameof(MainText));
                if (!classic)
                    return code;
            }

            var options = AccessTools.Field(typeof(TerminalScreen), nameof(TerminalScreen.Options));
            var item = AccessTools.PropertyGetter(typeof(List<string>), "Item");
            int span = classic ? 2 : 3;
            int[] sites = Enumerable.Range(0, code.Count - span).Where(i => code[i].LoadsField(options) && code[i + span].Calls(item)
                && (classic ? code[i + 1].IsLdloc() : code[i + 1].opcode == OpCodes.Ldarg_0 && code[i + 2].opcode == OpCodes.Ldfld)).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].opcode = OpCodes.Nop;
                code[sites[0]].operand = null;
                code[sites[0] + span].opcode = OpCodes.Call;
                code[sites[0] + span].operand = AccessTools.Method(typeof(TerminalScreenDisplayPatch), nameof(Option));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GritGateTerminalScreen), nameof(GritGateTerminalScreen.BeforeRender))]
    internal static class GritGateTerminalPowerPatch
    {
        private static string Power(string raw)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            if (raw == "[{{R|!!! ERROR: POWER SYSTEMS HAVE FAILED !!!}}]")
                return TerminalScreenDisplayPatch.Translate(raw, "ScriptCallToArms Power Fail");
            if (raw == "[{{W|!!! WARNING: INSUFFICIENT POWER !!!}}]")
                return TerminalScreenDisplayPatch.Translate(raw, "ScriptCallToArms Power Insufficient");
            const string prefix = " Available power: ";
            const string suffix = " amps ";
            return raw.Length > prefix.Length + suffix.Length && raw.StartsWith(prefix, StringComparison.Ordinal)
                && raw.EndsWith(suffix, StringComparison.Ordinal)
                && Strings.TryGetString("ScriptCallToArms Power Available", " Available power: =available= amps ", out string frame)
                ? frame.StartReplace().SetArgument("available", raw.Substring(prefix.Length, raw.Length - prefix.Length - suffix.Length), Silent: true).ToString()
                : raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var display = AccessTools.Field(typeof(GritGateAmperageImposter), nameof(GritGateAmperageImposter.display));
            int[] footers = Enumerable.Range(0, code.Count).Where(i => code[i].opcode == OpCodes.Stind_Ref).ToArray();
            int overlay = code.FindIndex(op => op.opcode == OpCodes.Stsfld && Equals(op.operand, display));
            if (footers.Length != 3 || overlay < 0 || footers.Append(overlay).Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            foreach (int index in footers.Append(overlay).OrderByDescending(i => i))
                code.Insert(index, CodeInstruction.Call(typeof(GritGateTerminalPowerPatch), nameof(Power)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TerminalInsightPatch
    {
        private const string Header = "Ereshkigal delivers insight from the Thin World:\n\n";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var callback = FixedNoticePatch.FindCaller(0x0600D487, "XRL.UI.GritGateTerminalScreenKnowledge::<.ctor>b__3_0");
            if (callback != null)
                yield return callback;
        }

        internal static string Render(string header, string detail, IBaseJournalEntry note)
        {
            if (!QuestText.IsChinese || !PlaceText.TryText("Insight:Header", out string title)
                || !PlaceText.TryText(note is JournalMapNote ? "Insight:Map" : "Insight:Entry", out string template))
                return string.Concat(header, detail);
            string text = note is JournalMapNote map ? PlaceText.MapName(map) : note.GetShortText();
            return template.StartReplace().SetArgument("header", title, Silent: true)
                .SetArgument("detail", text ?? "", Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var pick = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetRandomUnrevealedNote));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int note = code.FindIndex(instruction => instruction.Calls(pick));
            if (note < 0 || note + 1 >= code.Count || code[note + 1].opcode != OpCodes.Stloc_0)
                return code;
            var match = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(concat)
                && code[i - 1].opcode == OpCodes.Ldloc_1 && code[i - 2].opcode == OpCodes.Ldstr
                && (code[i - 2].operand as string)?.Replace("\r\n", "\n") == Header
                && i + 8 < code.Count && code[i + 8].Calls(popup)
                && Enumerable.Range(i + 1, 7).All(k => FixedNoticePatch.SimpleArgument(code[k])))
                .ToArray();
            if (match.Length != 1 || !PlaceNameGenerationPatch.Unlabelled(code[match[0]]))
                return code;
            int index = match[0];
            code[index] = CodeInstruction.Call(typeof(TerminalInsightPatch), nameof(Render));
            code.Insert(index, new CodeInstruction(OpCodes.Ldloc_0));
            return code;
        }
    }
}
