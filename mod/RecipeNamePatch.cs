namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HistoryKit;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Conversations.Parts;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Parts.Skill;
    using XRL.World.Skills;
    using XRL.World.Skills.Cooking;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch]
    internal static class CookingFearSkillDisplayArchivePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(CookingDomainFear_UnitIntimidate), nameof(CookingDomainFear_UnitIntimidate.GetDescription)),
            AccessTools.DeclaredMethod(typeof(CookingDomainFear_UnitIntimidate), nameof(CookingDomainFear_UnitIntimidate.GetTemplatedDescription)),
        };

        private static string Display(string source)
            => QuestText.IsChinese && SkillFactory.Factory.PowersByClass.TryGetValue(nameof(Persuasion_Intimidate), out var entry)
                && source == entry.Name ? entry.GetDisplayName() : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var getName = AccessTools.DeclaredPropertyGetter(typeof(ProceduralCookingEffectUnitSkill<Persuasion_Intimidate>), "SkillDisplayName");
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(getName)).ToArray();
            int expected = original.Name == nameof(CookingDomainFear_UnitIntimidate.GetDescription) ? 1 : 2;
            if (sites.Length == expected && sites.All(i => PlaceNameGenerationPatch.Unlabelled(code[i + 1])))
                foreach (int i in sites.Reverse())
                    code.Insert(i + 1, CodeInstruction.Call(typeof(CookingFearSkillDisplayArchivePatch), nameof(Display)));
            return code;
        }
    }

    internal static class RecipeNames
    {
        internal const string Scope = "HallelujahJeff.QudZh.Recipes";
        internal const string Original = "=spice:cooking.recipeNames.$ingredientCount.!random|title=";
        internal const string Reviewed = "=spice:nativeTemplateReview.cooking.recipeNames.$ingredientCount.!random=";
        internal const string NativeScope = "CookingRecipe Name Generator";
        internal const string CategoryPool = "spice.cooking.recipeNames.categorizedFoods";
        private const string Review = "nativeTemplateReview.cooking.recipeNames.";
        private const string StatePrefix = "QudL10n.Recipe.Display.";
        private const string IngredientLabels = Scope + ".IngredientLabel";

        [ThreadStatic] internal static NameDraws Active;
        [ThreadStatic] internal static bool TileName;

        internal sealed class NameDraws
        {
            internal readonly SpiceDraws Choices = new SpiceDraws();
            internal readonly string Template;
            internal string Category;
            internal string Raw;
            internal string Display;
            internal bool Reading;

            internal NameDraws(string template) => Template = template;

            internal void Render(string raw, IReadOnlyList<(string Aggregate, string Label)> parts, IReadOnlyList<string> liquids)
            {
                if (!Reading || !Choices.Recorded)
                    return;
                Reading = false;
                var words = HistoricSpice.root["nativeTemplateReview"]?["cooking"]?["recipeNames"];
                if (parts.Count < 1 || parts.Count > 3 || words?["categorizedFoods"]?[Category] == null
                    || parts.Any(part => part.Aggregate == null || words["ingredients"]?[part.Aggregate] == null))
                    return;

                var replay = Choices.BeginReplay();
                Reading = true;
                try
                {
                    var history = new History(0, replay);
                    string dish = ("=spice:" + Review + "categorizedFoods." + Category + ".!random=").StartReplace()
                        .AddSpiceHistory(history).ToString();
                    var recipe = Template.StartReplace().AddSpiceHistory(history).SetArgument("dishName", dish)
                        .AddSpiceVariable("$ingredientCount", parts.Count switch
                        {
                            3 => "threeIngredientMeal",
                            2 => "twoIngredientMeal",
                            _ => "oneIngredientMeal",
                        });
                    string revisedLabel = null;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        var (aggregate, label) = parts[i];
                        if (label == aggregate && liquids.Contains(aggregate)
                            && LiquidVolume.GetLiquid(aggregate)?.Blueprint?.DisplayName is string liquidName)
                            label = ColorUtility.StripFormatting(liquidName);
                        label = NativeParameterReplacers.StripRoundMarks(label);
                        if (Strings.TryGetString(IngredientLabels, aggregate + ":" + label, out string reviewedLabel))
                        {
                            label = NativeParameterReplacers.StripRoundMarks(reviewedLabel);
                            revisedLabel = label;
                        }
                        recipe.AddSpiceVariable("$ingredient" + (i + 1), aggregate)
                            .AddSpiceVariable("$" + aggregate + "DisplayName", label)
                            .SetArgument("ingredientDisplay" + (i + 1), label, Silent: true);
                    }
                    string display = recipe.ToString().Replace("- ", "-");
                    if (!string.IsNullOrWhiteSpace(display) && !display.Contains("=") && !display.Contains("<"))
                    {
                        Raw = raw;
                        bool revised = revisedLabel != null && display.Contains(revisedLabel)
                            || parts.Any(part => part.Aggregate == "Amaranthine Dust");
                        Display = revised ? display + CombatNoticeText.Mark : display;
                    }
                }
                finally
                {
                    Reading = false;
                }
            }
        }

        internal static NameDraws Begin()
            => QuestText.IsChinese && The.Game?.StringGameState != null
                && (!Strings.TryGetString(NativeScope, Original, out string configured)
                    || configured == Original || configured == Reviewed)
                && ScopedStringLoadPatch.TryGet(Scope, Original, out string template) && !string.IsNullOrEmpty(template)
                ? new NameDraws(template) : null;

        private static string Key(CookingRecipe recipe, string raw)
            => StatePrefix + QuestText.Part(raw) + string.Concat(recipe.Components.Select(component =>
                QuestText.Part(component.getIngredientId() ?? "")));

        internal static void Remember(CookingRecipe recipe, NameDraws meal)
        {
            if (meal?.Display != null && recipe?.OriginalName == meal.Raw)
                The.Game?.StringGameState?.TryAdd(Key(recipe, meal.Raw), meal.Display);
        }

        internal static string Present(CookingRecipe recipe, string output)
        {
            string raw = recipe.OriginalName;
            if (TileName || !QuestText.IsChinese || string.IsNullOrEmpty(raw) || recipe.DisplayName != raw
                || string.IsNullOrEmpty(output) || The.Game?.StringGameState is not Dictionary<string, string> state
                || !state.TryGetValue(Key(recipe, raw), out string display))
                return output;
            int index = output.LastIndexOf(raw, StringComparison.Ordinal);
            return index < 0 ? output : output.Substring(0, index) + display + output.Substring(index + raw.Length);
        }
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.FromIngredients),
        new[] { typeof(ReadOnlySpan<GameObject>), typeof(ProceduralCookingEffect), typeof(string), typeof(string) })]
    internal static class RecipeCreationPatch
    {
        private static void Prefix(out RecipeNames.NameDraws __state)
        {
            __state = RecipeNames.Active;
            RecipeNames.Active = RecipeNames.Begin();
        }

        private static void Postfix(CookingRecipe __result) => RecipeNames.Remember(__result, RecipeNames.Active);

        private static void Finalizer(RecipeNames.NameDraws __state) => RecipeNames.Active = __state;
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GenerateRecipeName))]
    internal static class RecipeGenerationPatch
    {
        private static readonly FieldInfo Parts = AccessTools.Field(typeof(CookingRecipe), "_recipieNameParts");

        private static string ExpandCategory(string[] query)
        {
            if (RecipeNames.Active is RecipeNames.NameDraws meal
                && query.Length == 3 && query[0] == RecipeNames.CategoryPool && query[2] == "!random")
            {
                meal.Category = query[1];
                meal.Reading = true;
            }
            return HistoricStringExpander.Expand(query);
        }

        private static ReplaceBuilder ReadOriginalTemplate(string context, string source)
            => QuestText.IsChinese && Strings.TryGetString(context, source, out string configured)
                && configured == RecipeNames.Reviewed ? source.StartReplace() : Strings._T(context, source);

        private static void Postfix(string __result, List<string> liquids)
        {
            if (RecipeNames.Active is RecipeNames.NameDraws meal && meal.Reading)
                meal.Render(__result, (List<(string, string)>)Parts.GetValue(null), liquids);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.Expand), new[] { typeof(string[]) });
            var calls = code.Where((instruction, i) => i >= 3 && instruction.Calls(expand)
                && code[i - 1].opcode == OpCodes.Stelem_Ref && code[i - 2].LoadsConstant("!random")).ToArray();
            if (calls.Length == 1)
                calls[0].operand = AccessTools.Method(typeof(RecipeGenerationPatch), nameof(ExpandCategory));

            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            int template = code.FindIndex(op => op.LoadsConstant(RecipeNames.NativeScope));
            if (template >= 0 && template + 2 < code.Count
                && code[template + 1].LoadsConstant(RecipeNames.Original) && code[template + 2].Calls(lookup))
                code[template + 2].operand = AccessTools.DeclaredMethod(typeof(RecipeGenerationPatch), nameof(ReadOriginalTemplate));
            return code;
        }
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GetDisplayName))]
    internal static class RecipeDisplayPatch
    {
        private static void Postfix(CookingRecipe __instance, ref string __result)
            => __result = RecipeNames.Present(__instance, __result);
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GenerateRecipeTile))]
    internal static class RecipeTilePatch
    {
        private static void Prefix(out bool __state)
        {
            __state = RecipeNames.TileName;
            RecipeNames.TileName = true;
        }

        private static void Finalizer(bool __state) => RecipeNames.TileName = __state;
    }

    [HarmonyPatch(typeof(PreparedCookingIngredient), nameof(PreparedCookingIngredient.HandleEvent),
        new[] { typeof(GetShortDescriptionEvent) })]
    internal static class PreparedCookingIngredientDescriptionPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Crafting.SavedIngredient";
        private const string OriginalContext = "PreparedCookingIngredient Description Postfix";
        private const string OriginalFrame = "Adds =ingredientTypes.orList= effects to cooked meals.";

        private static string Describe(PreparedCookingIngredient part)
        {
            string description = part.descriptionPostfix;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(description) || string.IsNullOrEmpty(part.type))
                return description;

            var source = new List<string>();
            var reviewed = new List<string>();
            foreach (string domain in part.type.CachedCommaExpansion())
            {
                if (!Strings.TryGetString(Scope + ".Source", domain, out string english)
                    || !Strings.TryGetString(Scope + ".Term", domain, out string chinese))
                    return description;
                if (!source.Contains(english))
                    source.Add(english);
                if (!reviewed.Contains(chinese))
                    reviewed.Add(chinese);
            }

            if (description != "Adds " + Grammar.MakeOrList(source) + " effects to cooked meals."
                && !MatchesBundledFrame(description, source, reviewed))
                return description;
            if (reviewed.Count == 0)
                return Strings.TryGetString(Scope, "EmptyEffects", out string empty) ? empty : description;
            if (!Strings.TryGetString(Scope, "SavedEffects", out string template))
                return description;
            return template.StartReplace().SetArgument("effects", NativeParameterReplacers.EitherList(null, reviewed)).ToString();
        }

        private static bool MatchesBundledFrame(string description, List<string> source, List<string> reviewed)
        {
            if (!Strings.TryGetString(OriginalContext, OriginalFrame, out string frame)
                || frame is not ("为烹饪的饭菜添加 =ingredientTypes.orList= 效果。"
                    or "用于烹饪时，可为食物附加=ingredientTypes.orList=类效果。"))
                return false;

            string Format(List<string> terms) => frame.StartReplace().SetArgument("ingredientTypes", terms).ToString();
            return description == Format(source) || description == Format(reviewed);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = AccessTools.Field(typeof(PreparedCookingIngredient), nameof(PreparedCookingIngredient.descriptionPostfix));
            var loads = code.Where(instruction => instruction.LoadsField(field)).ToArray();
            if (loads.Length == 1)
                FixedRecipeDisplayPatch.Replace(loads[0], typeof(PreparedCookingIngredientDescriptionPatch), nameof(Describe));
            return code;
        }
    }

    internal static class FixedRecipeText
    {
        private const string Names = "QudL10n.RightPanelLog.FixedRecipe";
        private const string Descriptions = "QudL10n.RightPanelLog.RecipeDescription";
        private const string LiquidName = "QudL10n.RightPanelLog.RecipeLiquid";
        internal const string Lessons = "QudL10n.RightPanelLog.RecipeLesson";
        internal const string Mark = "〔第2轮〕";

        private static bool IsStockSpecialty(CookingRecipe recipe)
            => QuestText.IsChinese && recipe.GetType() != typeof(CookingRecipe)
                && recipe.GetType().Assembly == typeof(CookingRecipe).Assembly;

        internal static string Name(CookingRecipe recipe, string original)
            => IsStockSpecialty(recipe) && Strings.TryGetString(Names, original, out string text) ? text : original;

        internal static string Title(CookingRecipe recipe)
        {
            string original = recipe.GetDisplayName();
            string name = Name(recipe, original);
            return name == original ? PresentArchivedLiquids(recipe, original) : name + Mark;
        }

        internal static string PresentArchivedLiquids(CookingRecipe recipe, string output)
        {
            string stored = recipe.DisplayName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(stored) || (recipe.OriginalName != null && recipe.OriginalName != stored)
                || recipe.Components == null || string.IsNullOrEmpty(output) || !stored.Contains('（'))
                return output;

            int start = output.LastIndexOf(stored, StringComparison.Ordinal);
            if (start < 0 || !ScopedStringLoadPatch.TryGet(LiquidName, "Name", out string frame))
                return output;

            string display = stored;
            foreach (var component in recipe.Components.OfType<PreparedCookingRecipieComponentLiquid>())
            {
                string liquid = component.liquid;
                if (string.IsNullOrEmpty(liquid) || !display.Contains(liquid + "（"))
                    continue;
                string liquidName = LiquidVolume.GetLiquid(liquid)?.Blueprint?.DisplayName;
                if (string.IsNullOrEmpty(liquidName))
                    continue;
                string label = NativeParameterReplacers.StripRoundMarks(frame.StartReplace().SetArgument("name", liquidName)
                    .StripColors(true).ToString());
                if (string.IsNullOrEmpty(label))
                    continue;
                string pattern = "(?<![a-zA-Z0-9_])" + Regex.Escape(liquid) + "(?:（" + Regex.Escape(label) + "）|(?=（))";
                display = Regex.Replace(display, pattern, _ => label);
            }
            return display != stored ? output[..start] + display + output[(start + stored.Length)..] : output;
        }

        internal static string Description(CookingRecipe recipe)
        {
            string original = recipe.GetDescription();
            return IsStockSpecialty(recipe) ? TranslateDescription(original) : original;
        }

        internal static string TranslateDescription(string original)
            => ClassicInterfaceText.Find(Descriptions, original) is string text ? text + Mark : original;

        internal static string CampfireDetails(CookingRecipe recipe) => Block(recipe, recipe.GetCampfireDescription());

        internal static string JournalDetails(IBaseJournalEntry entry)
        {
            string text = entry.GetDisplayText();
            return entry is JournalRecipeNote note ? Block(note.Recipe, text) : text;
        }

        internal static string Block(CookingRecipe recipe, string text)
        {
            if (recipe == null || string.IsNullOrEmpty(text) || !IsStockSpecialty(recipe))
                return text;
            string original = recipe.GetDisplayName();
            if (!Strings.TryGetString(Names, original, out string name))
                return text;
            string plain = ColorUtility.StripFormatting(original);
            int nameAt = text.IndexOf(plain, StringComparison.Ordinal);
            int firstLine = text.IndexOf('\n');
            if (nameAt < 0 || firstLine < nameAt + plain.Length)
                return text;

            string originalDescription = recipe.GetDescription();
            if (!string.IsNullOrEmpty(originalDescription) && Strings.TryGetString(Descriptions, originalDescription, out string description))
            {
                int at = text.IndexOf("\n\n" + originalDescription, firstLine, StringComparison.Ordinal);
                int end = at + 2 + originalDescription.Length;
                if (at >= 0 && (end == text.Length || text[end] == '\n'))
                    text = text[..(at + 2)] + description + Mark + text[end..];
            }
            return text[..nameAt] + ColorUtility.StripFormatting(name) + Mark + text[(nameAt + plain.Length)..];
        }
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GetCampfireDescription))]
    internal static class CampfireRecipeDescriptionArchivePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var describe = AccessTools.DeclaredMethod(typeof(CookingRecipe), nameof(CookingRecipe.GetDescription));
            int site = code.FindIndex(op => op.Calls(describe));
            if (site >= 0 && site + 1 < code.Count && code.Count(op => op.Calls(describe)) == 1
                && PlaceNameGenerationPatch.Unlabelled(code[site + 1]))
                code.Insert(site + 1, CodeInstruction.Call(typeof(FixedRecipeText), nameof(FixedRecipeText.TranslateDescription)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class FixedRecipeDisplayPatch
    {
        private static readonly MethodInfo Name = AccessTools.Method(typeof(CookingRecipe), nameof(CookingRecipe.GetDisplayName));
        private static readonly MethodInfo Description = AccessTools.Method(typeof(CookingRecipe), nameof(CookingRecipe.GetDescription));
        private static readonly MethodInfo CampfireDescription = AccessTools.Method(typeof(CookingRecipe), nameof(CookingRecipe.GetCampfireDescription));
        private static readonly MethodInfo MenuArray = AccessTools.Method(typeof(TupleUtilities<string, JournalRecipeNote>), "GetFirstArray");
        private static readonly MethodInfo JournalDisplay = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.GetDisplayText));

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CookingReplacers), nameof(CookingReplacers.Name),
                new[] { typeof(VariableContext), typeof(CookingRecipe) });
            yield return AccessTools.Method(typeof(CookingReplacers), nameof(CookingReplacers.NameRecolor));
            yield return AccessTools.Method(typeof(Cookbook), nameof(Cookbook.HandleEvent), new[] { typeof(InventoryActionEvent) });
            yield return AccessTools.Method(typeof(Campfire), nameof(Campfire.CookFromRecipe));
            yield return AccessTools.Method(typeof(JournalScreen), nameof(JournalScreen.UpdateEntries));
        }

        private static string[] MenuOptions(List<Tuple<string, JournalRecipeNote>> options)
        {
            var display = TupleUtilities<string, JournalRecipeNote>.GetFirstArray(options);
            if (QuestText.IsChinese)
                for (int i = 0; i < options.Count; i++)
                    if (options[i].Item2?.Recipe is CookingRecipe recipe)
                        display[i] = FixedRecipeText.Block(recipe, display[i]);
            return display;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType == typeof(Campfire))
            {
                var menus = code.Where(x => x.Calls(MenuArray)).ToArray();
                var descriptions = code.Where(x => x.Calls(CampfireDescription)).ToArray();
                if (menus.Length == 1 && descriptions.Length == 2 && code.IndexOf(descriptions[0]) < code.IndexOf(menus[0])
                    && code.IndexOf(menus[0]) < code.IndexOf(descriptions[1]))
                {
                    Replace(menus[0], typeof(FixedRecipeDisplayPatch), nameof(MenuOptions));
                    Replace(descriptions[1], typeof(FixedRecipeText), nameof(FixedRecipeText.CampfireDetails));
                }
            }
            else if (original.DeclaringType == typeof(JournalScreen))
            {
                ReplaceSingle(code, JournalDisplay, nameof(FixedRecipeText.JournalDetails));
            }
            else
            {
                ReplaceSingle(code, Name, nameof(FixedRecipeText.Title));
                if (original.DeclaringType == typeof(Cookbook))
                    ReplaceSingle(code, Description, nameof(FixedRecipeText.Description));
            }
            return code;
        }

        private static void ReplaceSingle(List<CodeInstruction> code, MethodInfo original, string name)
        {
            var sites = code.Where(x => x.Calls(original)).ToArray();
            if (sites.Length == 1)
                Replace(sites[0], typeof(FixedRecipeText), name);
        }

        internal static void Replace(CodeInstruction instruction, Type owner, string name)
        {
            instruction.opcode = OpCodes.Call;
            instruction.operand = AccessTools.Method(owner, name);
        }
    }

    [HarmonyPatch]
    internal static class RecipeLessonPatch
    {
        private const string OfferKey = "{{=lowlight=|[learn to cook {{W|=recipeName=}}: {{=numeric=|=cost=}} reputation]}}";
        private const string ForgetScope = "QudL10n.QuestJournal.Journal";
        private const string LearnPrefix = "You learn to cook ";
        private const string ForgetPrefix = "Are you sure you want to forget this recipe?\n\n{{y|";
        private const string ShareInfix = " the recipe for {{W|";
        private static readonly MethodInfo Name = AccessTools.Method(typeof(CookingRecipe), nameof(CookingRecipe.GetDisplayName));

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(JournalRecipeNote), nameof(JournalRecipeNote.Reveal));
            yield return AccessTools.Method(typeof(JournalScreen), nameof(JournalScreen.HandleDelete));
            yield return AccessTools.Method(typeof(WaterRitualCookingRecipe), "HandleEvent", new[] { typeof(GetChoiceTagEvent) });
            yield return AccessTools.Method(typeof(WaterRitualCookingRecipe), "HandleEvent", new[] { typeof(EnteredElementEvent) });
        }

        private static string DisplayedName(CookingRecipe recipe, string name)
            => NativeParameterReplacers.StripRoundMarks(FixedRecipeText.PresentArchivedLiquids(recipe, FixedRecipeText.Name(recipe, name)));

        private static string Learned(string prefix, string name, string suffix, JournalRecipeNote note)
            => QuestText.IsChinese && Strings.TryGetString(FixedRecipeText.Lessons, "Learned", out string frame)
                ? frame.StartReplace().SetArgument("recipe", DisplayedName(note.Recipe, name)).ToString()
                : string.Concat(prefix, name, suffix);

        private static string Forget(string prefix, string name, string suffix, IBaseJournalEntry entry)
            => QuestText.IsChinese && entry is JournalRecipeNote note && Strings.TryGetString(ForgetScope, "ForgetRecipe", out string frame)
                ? frame.StartReplace().SetArgument("recipe", FixedRecipeText.Name(note.Recipe, name)).ToString()
                : string.Concat(prefix, name, suffix);

        private static string Shared(string actorAndVerb, string infix, string name, string suffix, WaterRitualCookingRecipe ritual)
            => QuestText.IsChinese && Strings.TryGetString(FixedRecipeText.Lessons, "Shared", out string frame)
                ? frame.StartReplace().SetArgument("speaker",
                    NativeParameterReplacers.StripRoundMarks(The.Speaker.GetDisplayName(WithoutTitles: true, Short: true)))
                    .SetArgument("recipe", DisplayedName(ritual.Recipe, name)).ToString()
                : string.Concat(actorAndVerb, infix, name, suffix);

        private static string Offer(string[] parts, WaterRitualCookingRecipe ritual)
        {
            if (!QuestText.IsChinese || parts.Length != 9 || parts[2] != "|[learn to cook {{W|"
                || parts[4] != "}}: {{" || parts[8] != "}} reputation]}}"
                || !Strings.TryGetString("QudL10n.LOC-010933", OfferKey, out string frame))
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("lowlight", parts[1])
                .SetArgument("recipeName", DisplayedName(ritual.Recipe, parts[3]))
                .SetArgument("numeric", parts[5]).SetArgument("cost", parts[7]).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.GetParameters()[0].ParameterType == typeof(GetChoiceTagEvent))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
                var tag = AccessTools.Field(typeof(GetChoiceTagEvent), nameof(GetChoiceTagEvent.Tag));
                var at = code.FindIndex(x => x.StoresField(tag));
                if (at >= 3 && code[at - 1].Calls(concat) && code[at - 3].LoadsConstant("}} reputation]}}")
                    && PlaceNameGenerationPatch.Unlabelled(code[at - 1]))
                    Bind(code, at - 1, OpCodes.Ldarg_0, nameof(Offer));
                return code;
            }

            bool learn = original.DeclaringType == typeof(JournalRecipeNote);
            bool forget = original.DeclaringType == typeof(JournalScreen);
            string prefix = learn ? LearnPrefix : forget ? ForgetPrefix : ShareInfix;
            var concatStrings = AccessTools.Method(typeof(string), nameof(string.Concat), learn || forget
                ? new[] { typeof(string), typeof(string), typeof(string) }
                : new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var sites = Enumerable.Range(5, Math.Max(0, code.Count - 5)).Where(i => code[i].Calls(concatStrings)
                && code[i - 2].Calls(Name) && code[i - 5].LoadsConstant(prefix)
                && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 1)
                Bind(code, sites[0], forget ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0, learn ? nameof(Learned) : forget ? nameof(Forget) : nameof(Shared));

            return code;
        }

        private static void Bind(List<CodeInstruction> code, int index, OpCode argument, string name)
        {
            FixedRecipeDisplayPatch.Replace(code[index], typeof(RecipeLessonPatch), name);
            code.Insert(index, new CodeInstruction(argument));
        }
    }
}
