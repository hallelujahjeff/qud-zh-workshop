namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Qud.API;
    using XRL;
    using XRL.Blueprints;
    using XRL.Liquids;
    using XRL.Rules;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;
    using Strings = XRL.Language.Strings;

    [HasVariableReplacer(Lang = "zh")]
    public static class NativeParameterReplacers
    {
        internal const string VillageActionScope = "QudL10n.RightPanelLog.VillageQuestAction";

        [VariableReplacer(new[] { "reviewZhNavigationDelta" })]
        public static string NavigationDelta(VariableContext context, int first, int last)
        {
            // These are the original template arguments, which the increase branch has already negated.
            bool negated = context.HasParameter("negated");
            bool increase = negated ? last >= 0 : last <= 0;
            long lower = negated ? Math.Min(first, last) : -(long)last;
            long upper = negated ? Math.Max(first, last) : -(long)first;
            string range = lower == upper ? lower.ToString() : lower + "～" + upper;
            string phrase = ClassicInterfaceText.Compact("QudL10n.WorldExploration.NavigationDelta", increase ? "Increase" : "Adjustment");
            return phrase.StartReplace().SetArgument("range", range, Silent: true).ToString();
        }

        [VariablePostProcessor(new[] { "reviewZhOpeningZone" })]
        public static string OpeningZone(VariableContext context)
        {
            string source = context.Value.ToString();
            Zone zone = The.Player?.CurrentZone;
            var game = The.Game;
            // The general village-name replacer may already have projected the stored name.
            if (QuestText.IsChinese && zone?.ZoneID is string zoneId && game?.GetBooleanGameState("ZoneNamedByPlayer_" + zoneId, false) == true)
                return game.GetStringGameState("villageZeroName", source);
            return OpeningStoryCaptionPatch.Caption(source, zone);
        }

        [VariableReplacer(new[] { "statCapDisplayName" }, Override = true)]
        public static string StatCapDisplayName(VariableContext context, string stat)
        {
            if (!context.HasParameter("reviewZh"))
                return StringReplacers.StatCapDisplayName(context, stat);
            if (string.IsNullOrEmpty(stat))
                return stat;
            if (!StatisticBlueprint.TryGet(stat, out var blueprint))
            {
                // The compact skill list passes the stock short title to this display slot.
                blueprint = BlueprintFactory<StatisticBlueprint>.Values.FirstOrDefault(item =>
                    string.Equals(item.ShortTitle, stat, StringComparison.Ordinal)
                    || string.Equals(item.ShortName, stat, StringComparison.Ordinal));
            }
            return blueprint?.DisplayTitle ?? stat;
        }

        [VariablePostProcessor(new[] { "reviewZhLoadable" })]
        public static string Loadable(VariableContext context)
        {
            string original = context.Value.ToString();
            const string scope = "Popup DisplayLoadError Loadable";
            return Strings.TryGetString(scope, original, out string name) ? StripRoundMarks(name) : original;
        }

        internal static string MarkCombinedNotice(string message)
            => QuestText.IsChinese && message.Contains(CombatNoticeText.Mark, StringComparison.Ordinal)
                ? StripRoundMarks(message) + CombatNoticeText.Mark : message;

        [VariablePostProcessor(new[] { "reviewZhQuestVerb" })]
        public static string QuestVerb(VariableContext context)
        {
            string verb = StripRoundMarks(context.Value.ToString());
            bool suffix = context.HasParameter("suffix");
            string key = verb switch
            {
                "开" => "open", "关" => "close", "进入" => "enter", "坐于" => "sit on",
                "卧于" or "睡到自然醒" => "sleep in", "躺上去睡" => "sleep on",
                "放入物品" => "put something in", "放上东西" => "put something on",
                "饮于" => "drink from", "炊于" => "cook at", "吸于" => "smoke from",
                "祈祷" or "祈祷于" => "pray at", "亵渎" => "desecrate", _ => verb,
            };
            const string target = "=target=";
            string scope = context.HasParameter("completed") ? VillageActionScope + ".Completed" : VillageActionScope;
            if (Strings.TryGetString(scope, key, out string frame))
            {
                int index = frame.IndexOf(target, StringComparison.Ordinal);
                if (index >= 0)
                    return suffix ? frame[(index + target.Length)..] : frame[..index];
            }
            return suffix || verb.Length == 0 ? "" : verb + " ";
        }

        private const string BodySlots = "HallelujahJeff.QudZh.BodySlots";

        internal static string Material(string source, string kind)
        {
            string original = StripRoundMarks(source);
            return Strings.TryGetString("QudNativeReview Annal " + kind, original, out string text) ? text : original;
        }

        [VariablePostProcessor(new[] { "reviewZhHardMaterial" })]
        public static string HardMaterial(VariableContext context) => Material(context.Value.ToString(), "hard-material");

        internal static string TravelAction(string verb) => verb switch
        {
            "appear" or "出现" or "出现了" => "出现了",
            "disappear" or "消失" or "vanish" or "fade away" => "消失了",
            "leave" or "depart" => "离开了",
            "arrive" => "抵达了",
            "teleport" => "传送了",
            _ => null,
        };

        [VariablePostProcessor(new[] { "reviewZhBuildingMaterial" })]
        public static string BuildingMaterial(VariableContext context) => Material(context.Value.ToString(), "building-material");

        [VariablePostProcessor(new[] { "reviewZhAction" })]
        public static string Action(VariableContext context)
        {
            string action = context.Value.ToString();
            return (context.GetParameter(0), action) switch
            {
                ("appear", "appear" or "出现" or "出现了") => "出现了",
                ("move", _) => TravelAction(action) ?? action,
                ("leak", "leak" or "泄漏" or "漏出") => "漏出了",
                ("pickup", "found" or "发现" or "已发现") => "发现了",
                ("jump", "jump" or "leap") => "跳跃",
                ("jump", "hop") => "跳",
                ("deployInfrastructure", "deploy" or "部署") => "布设",
                ("deployInfrastructureNoun", "wiring") => "线路",
                ("deployInfrastructureNoun", "tech" or "科技") => "装置",
                ("vehicleNoun", "vehicle") => ClassicInterfaceText.Compact("QudL10n.ItemEquipment.StockDeviceAction", "vehicle"),
                ("vehicleNoun", "golem") when context.Invocation.Subject is GameObject { Blueprint: "Reshaping Nook" }
                    => ClassicInterfaceText.Compact("QudL10n.ItemEquipment.StockDeviceAction", "golem"),
                ("harvest", "harvest" or "采集" or "收获") => "采到",
                ("harvest", "break down" or "故障") => "拆取",
                ("boot", "buzz" or "hum" or "嗡" or "嗡鸣") => "嗡嗡作响",
                ("boot", "clack" or "click" or "咔" or "咔哒") => "咔哒一声",
                ("boot", "sputter" or "喷溅") => "噗噗作响",
                ("boot", "bloop" or "beep" or "哔" or "嘟" or "嘀") => "哔了一声",
                ("boot", "whirl" or "whir" or "回旋" or "呼啸") => "呼呼转动",
                ("boot", "cough" or "咳") => "咳了一声",
                ("boot", "fwoosh") => "呼地响了一声",
                ("boot", "pop" or "砰") => "砰地响了一声",
                ("boot", "whine" or "尖啸") => "发出尖啸",
                ("boot", "thunk" or "闷响") => "发出一声闷响",
                ("boot", "vibrate" or "振动") => "振动起来",
                ("boot", "chime" or "钟音") => "发出一声钟鸣",
                ("boot", "still" or "静寂") => "静了下来",
                _ => action,
            };
        }

        [VariablePostProcessor(new[] { "reviewZhEndMark" })]
        public static string EndMark(VariableContext context) => context.Value.ToString() switch
        {
            "" or "." => "。", "!" => "！", "?" => "？", string mark => mark,
        };

        [VariableReplacer(new[] { "reviewZhOptionalString" })]
        public static string OptionalString(VariableContext context)
        {
            string alias = context.GetParameter(0);
            var invocation = context.Invocation;
            if (invocation.Aliases != null && invocation.Aliases.TryGetValue(alias, out int index)
                && index >= 0 && index < invocation.Arguments.Count)
                return invocation.Arguments[index] as string ?? "";
            return "";
        }

        [VariablePostProcessor(new[] { "reviewZhWithoutMark" })]
        public static string WithoutMark(VariableContext context) => StripRoundMarks(context.Value.ToString());

        internal static string StripRoundMarks(string text)
            => text?.Replace("〔本轮〕", "").Replace("〔第2轮〕", "").Replace("〔第3轮〕", "") ?? "";

        [VariablePostProcessor(new[] { "reviewZhQuillName" })]
        public static string QuillName(VariableContext context) => TranslateQuillName(context.Value.ToString());

        internal static string TranslateQuillName(string value)
        {
            string name = StripRoundMarks(value);
            return Strings.TryGetString("QudL10n.RightPanelLog.Quills", name, out string text) ? text : name;
        }

        [VariablePostProcessor(new[] { "reviewZhRunningAction" })]
        public static string RunningAction(VariableContext context) => context.Value.ToString() switch
        {
            "sprinting" => Strings._S("Sprinting DisplayName", "sprinting"),
            "power skating" => Strings._S("RocketSkates GetRunningBehavior MessageName", "power skating"),
            string action => action,
        };

        [VariablePostProcessor(new[] { "reviewZhBleedingAction" })]
        public static string BleedingAction(VariableContext context)
            => context.Value.ToString() is "bleeding" ? "流血" : context.Value.ToString();

        [VariablePostProcessor(new[] { "reviewZhLightVerb" })]
        public static string LightAction(VariableContext context) => context.Value.ToString() switch
        {
            "reflect" => "反射", "refract" => "折射", "deflect" => "偏转", string action => action,
        };

        [VariablePostProcessor(new[] { "reviewZhSaveStat" })]
        public static string SaveStat(VariableContext context) => SaveStatName(context.Value.ToString());

        internal static string SaveStatName(string id)
            => !string.IsNullOrEmpty(id) && StatisticBlueprint.TryGet(id, out var stat) ? stat.DisplayName ?? id : id;

        [VariablePostProcessor(new[] { "reviewZhSaveCause" })]
        public static string SaveCause(VariableContext context)
        {
            string cause = context.Value.ToString();
            return cause.Length != 0 && ScopedStringLoadPatch.TryGet("QudL10n.DebugTools.SavingThrowCause", cause, out string text)
                ? text : cause;
        }

        [VariableReplacer(new[] { "reviewZhEquipmentStat" })]
        public static string EquipmentStat(VariableContext context, StatisticBlueprint stat)
            => CharacterSheetText.StatName(stat.Name) ?? stat.DisplayName;

        [VariablePostProcessor(new[] { "reviewZhBookTitle" })]
        public static string BookTitle(VariableContext context)
        {
            string title = context.Value.ToString().Trim();
            return title.Length > 1 && title[0] == '《' && title[title.Length - 1] == '》'
                ? title.Substring(1, title.Length - 2) : title;
        }

        [VariablePostProcessor(new[] { "reviewZhFallPath" })]
        public static string FallPath(VariableContext context) => context.Value.ToString() switch
        {
            "down" or "off" or "out of" or "into" => "从",
            "through" => "穿过",
            string path => path.TrimEnd() + " ",
        };

        [VariablePostProcessor(new[] { "reviewZhHologramOf" })]
        public static string HologramName(VariableContext context)
            => Reference(context);

        [VariablePostProcessor(new[] { "reviewZhReference" })]
        public static string Reference(VariableContext context)
            => NarrativeDisplayPatch.Reference(context.Value.ToString()) switch
            {
                "it" or "It" => "它", "you" or "You" => "你",
                "he" or "He" or "him" or "Him" => "他", "she" or "She" or "her" or "Her" => "她",
                "they" or "They" or "them" or "Them" => "对方",
                "yourself" or "yourselves" or "itself" or "himself" or "herself" or "themself" or "themselves" => "自己",
                string reference => reference,
            };

        [VariablePostProcessor(new[] { "reviewZhPossessive" })]
        public static string Possessive(VariableContext context)
        {
            string text = context.Value.ToString().Trim();
            return text.ToLowerInvariant() is "a" or "an" or "the" ? "" : NarrativeDisplayPatch.OwnedReference(text);
        }

        [VariablePostProcessor(new[] { "reviewZhOwnedReference" })]
        public static string OwnedReference(VariableContext context) => NarrativeDisplayPatch.OwnedReference(context.Value.ToString());

        [VariableReplacer(new[] { "reviewZhEntryName" }, Capitalization = true)]
        public static void ZoneEntryName(VariableContext context, Zone zone)
        {
            context.Value.Append(ZoneEntryNamePatch.Render(zone));
            if (context.Capitalize)
                context.Value.InitUpper();
        }

        [VariableReplacer(new[] { "reviewZhMapNotes" })]
        public static string MapNotes(VariableContext context, IReadOnlyList<JournalMapNote> notes)
            => string.Join("、", notes.Select(note => Grammar.InitLowerIfArticle(StripRoundMarks(PlaceText.MapName(note)))));

        [VariableReplacer(new[] { "reviewZhMapNotes" })]
        public static string MapNotes(VariableContext context, IReadOnlyList<string> notes)
            => string.Join("、", notes);

        [VariableReplacer(new[] { "reviewZhList" })]
        public static string List(VariableContext context, IReadOnlyList<string> entries)
        {
            if (entries.Count < 2)
                return entries.Count == 1 ? entries[0] : "";
            return string.Join("、", entries.Take(entries.Count - 1)) + "与" + entries[entries.Count - 1];
        }

        [VariableReplacer(new[] { "reviewZhList" })]
        public static string List(VariableContext context, IReadOnlyList<GameObject> entries)
            => List(context, entries.Select(item => context.HasParameter("noSecondPerson")
                ? item.GetDisplayName(Short: true, WithoutTitles: true, SecondPerson: false)
                : NativeChineseReplacers.Name(context, item)).ToArray());

        [VariableReplacer(new[] { "reviewZhEitherList" })]
        public static string EitherList(VariableContext context, IReadOnlyList<string> entries)
        {
            if (entries.Count < 2)
                return entries.Count == 1 ? StripRoundMarks(entries[0]) : "";
            return string.Join("、", entries.Take(entries.Count - 1).Select(StripRoundMarks))
                + "或" + StripRoundMarks(entries[entries.Count - 1]);
        }

        [VariableReplacer(new[] { "reviewZhAggregatedList" })]
        public static string AggregatedList(VariableContext context, IReadOnlyList<GameObject> entries)
        {
            if (entries == null || entries.Count == 0)
                return "";
            var names = entries.GroupBy(item => Strings._T("AggregatedAndList replacer - aggregate key", "=subject.shortname:withTitles=")
                .SetSubject(item).ToString());
            return List(context, names.Select(group => Strings._T("AggregatedAndList replacer - =aggregate= list item",
                "=count.a.or.cardinal.names:withTitles#item=").SetArgument("count", group.Count())
                .SetArgument("item", group.First()).ToString()).ToArray());
        }

        [VariableReplacer(new[] { "reviewZhMonthDay" })]
        public static string MonthDay(VariableContext context, int timeOfYear)
        {
            int day = Calendar.GetDateOfMonth(timeOfYear);
            return day == 15 ? FormatDay(Strings._S("Calendar Day 15", "Ides")) : day + "日";
        }

        [VariableReplacer(new[] { "reviewZhMonthDay" })]
        public static string MonthDay(VariableContext context, long time)
            => MonthDay(context, Calendar.GetTimeOfYear(time));

        [VariablePostProcessor(new[] { "reviewZhDateSuffix" })]
        public static string DateSuffix(VariableContext context) => FormatDay(context.Value.ToString());

        private static string FormatDay(string day)
        {
            if (day == Strings._S("Calendar Day 15", "Ides"))
                return "的" + day;
            return day.Length > 0 && day.All(char.IsDigit) ? day + "日" : day;
        }

        [VariableReplacer(new[] { "reviewZhQuills" })]
        public static string Quills(VariableContext context, int count, string singular, string plural)
            => count + " 根" + (count == 1 ? singular : plural);

        [VariableReplacer(new[] { "maybeConfused" }, Capitalization = true, Override = true)]
        public static void MaybeConfused(VariableContext context)
        {
            VariableReplacers.ConfusedNameMaker(context);
            if (!context.HasParameter("reviewZh") || The.Player?.IsConfused != true)
                return;
            context.Value.Clear();
            if (The.Player.GetFuriousConfusion() > 0)
                context.Value.AppendColored("R", "一个认不出的东西");
            else
                context.Value.Append("一个认不出的东西");
        }

        internal static string Place(string direction) => direction?.ToUpperInvariant() switch
        {
            "." => "", "U" or "<" => "上方", "D" or ">" => "下方",
            "N" or "S" or "E" or "W" or "NE" or "NW" or "SE" or "SW" => Directions.GetExpandedDirection(direction) + "边",
            _ => "某处",
        };

        private static string Toward(string direction, bool here)
        {
            string place = Place(direction);
            return place.Length == 0 ? (here ? "此处" : "") : place.EndsWith("边", StringComparison.Ordinal) ? "朝" + place : place;
        }

        internal static string AttributedPlace(string direction)
        {
            string place = Place(direction);
            return place.Length > 0 ? place + "的" : "";
        }

        [VariablePostProcessor(new[] { "reviewZhSnapshotDirection" })]
        public static string SnapshotDirection(VariableContext context)
        {
            string raw = context.Value.ToString();
            string text = raw.Trim().ToLowerInvariant();
            var words = text.Split(' ');
            if (words.Length == 3 && words[0] == "to" && words[1] is "your" or "his" or "her" or "its" or "their")
                text = "to the " + words[2];
            string direction = text switch
            {
                "to the north" or "northward" => "N", "to the northeast" or "northeastward" => "NE",
                "to the east" or "eastward" => "E", "to the southeast" or "southeastward" => "SE",
                "to the south" or "southward" => "S", "to the southwest" or "southwestward" => "SW",
                "to the west" or "westward" => "W", "to the northwest" or "northwestward" => "NW",
                "above" or "up" or "upward" => "U", "below" or "down" or "downward" => "D",
                _ => null,
            };
            if (direction == null)
            {
                // The native direction template can render a relationship before the object is removed.
                string plain = ConsoleLib.Console.Markup.Strip(raw).Trim();
                int separator = plain.LastIndexOf('的');
                int end = plain.StartsWith("往", StringComparison.Ordinal) && plain.EndsWith("方向", StringComparison.Ordinal) ? plain.Length - 2
                    : plain.StartsWith("朝", StringComparison.Ordinal) && plain.EndsWith("边", StringComparison.Ordinal) ? plain.Length - 1 : 0;
                if (separator > 0 && separator + 1 < end)
                    direction = plain[(separator + 1)..end].Trim() switch
                    {
                        "北" => "N", "东北" => "NE", "东" => "E", "东南" => "SE",
                        "南" => "S", "西南" => "SW", "西" => "W", "西北" => "NW", _ => null,
                    };
            }
            return direction == null ? raw : Toward(direction, here: false);
        }

        [VariableReplacer(new[] { "reviewZhArcOrigin" })]
        public static string ArcOrigin(VariableContext context, GameObject target, GameObject source)
        {
            if (target == null || source == null)
                return "";
            string direction = Place(target.GetDirectionToward(source));
            string name = StripRoundMarks(NativeChineseReplacers.Name(context, target));
            return direction.Length > 0 ? "从" + name + "的" + direction : "";
        }

        [VariableReplacer(new[] { "reviewZhSpatialLocation" })]
        public static string SpatialLocation(VariableContext context, string place, string relation)
            => StripRoundMarks(place) + ((relation ?? "").Trim().ToLowerInvariant() switch
            {
                "in" or "inside" or "into" or "在里面" or "里面" or "里" => "里",
                "on" or "onto" or "上面" or "上" => "上",
                "above" or "over" => "上方", "under" or "beneath" or "below" => "下方",
                "behind" => "后面", "in front of" => "前面",
                "by" or "near" or "beside" or "next to" => "旁边",
                "outside" => "外面", "around" => "周围", _ => "处",
            });

        [VariableReplacer(new[] { "reviewZhContainerPosition" })]
        public static string ContainerPosition(VariableContext context, string position)
            => position switch { "in" or "里" => "里面", "on" or "上" => "上面", _ => "这里" };

        [VariablePostProcessor(new[] { "reviewZhStuckAdjective" })]
        public static string StuckAdjective(VariableContext context) => RestraintAdjective(context.Value.ToString());

        internal static string RestraintAdjective(string source)
        {
            string adjective = StripRoundMarks(source);
            return adjective.ToLowerInvariant() switch
            {
                "stuck" or "困住" or "被困" => "被困",
                "grabbed" or "抓取" or "被擒住" or "被抓住" => "被抓住",
                _ => adjective,
            };
        }

        [VariableReplacer(new[] { "reviewZhLiquidPrefix" })]
        public static string LiquidPrefix(VariableContext context, string position)
            => position is "of" or "with" or "containing" ? "装有" : position;

        [VariablePostProcessor(new[] { "reviewZhLiquidName" })]
        public static string LiquidName(VariableContext context)
            => LiquidVolume.GetLiquid(context.Value.AsSpan()) is BaseLiquid liquid
                ? StripRoundMarks(ConsoleLib.Console.Markup.Strip(liquid.GetName())) : context.Value.ToString();

        [VariablePostProcessor(new[] { "reviewZhServing" })]
        public static string Serving(VariableContext context) => ServingMeasure(context, context.Value.ToString());

        [VariableReplacer(new[] { "reviewZhServingMeasure" })]
        public static string ServingMeasure(VariableContext context, string serving)
            => serving switch
            {
                "drop" or "drops" => "滴", "serving" or "servings" or "一份" => "份",
                _ => serving,
            };

        [VariablePostProcessor(new[] { "reviewZhGolemElement" })]
        public static string GolemElement(VariableContext context)
        {
            string attribute = context.Value.ToString();
            return attribute.ToLowerInvariant() switch
            {
                "heat" => "高温", "acid" => "酸蚀", "poison" => "毒素", _ => attribute,
            };
        }

        [VariableReplacer(new[] { "reviewZhCharges" })]
        public static string Charges(VariableContext context, int amount) => amount > 0 ? "（剩余" + amount + "次）" : "";

        [VariablePostProcessor(new[] { "reviewZhChanceColor" })]
        public static string ChanceColor(VariableContext context)
        {
            string color = context.Value.ToString();
            return color.Length == 2 && color[0] == '&' ? color.Substring(1) : color;
        }

        [VariablePostProcessor(new[] { "reviewZhFieldLabel" })]
        public static string FieldLabel(VariableContext context)
        {
            string label = StripRoundMarks(context.Value.ToString());
            string plain = ConsoleLib.Console.Markup.Strip(label);
            string localized = plain.ToLowerInvariant() switch
            {
                "wall" => "墙体", "field" => "力场", "exclusion" => "隔离区", "wiring" => "线路",
                _ => plain,
            };
            return localized == plain ? label : label.Replace(plain, localized);
        }

        [VariablePostProcessor(new[] { "reviewZhWireUnits" })]
        public static string WireUnits(VariableContext context)
        {
            string units = StripRoundMarks(context.Value.ToString());
            return units.Trim() is "' of wire" or "的金属丝" ? " 英尺金属丝" : units;
        }

        [VariableReplacer(new[] { "reviewZhImportant" })]
        public static string ImportantAction(VariableContext context, string verb, string extra)
        {
            verb = StripRoundMarks(verb);
            extra = StripRoundMarks(extra);
            if ((verb is "use" or "使用") && (extra is "up" or "掉"))
                return "用完它";
            if ((verb is "throw" or "投掷" or "投入") && (extra is "down" or "向下"))
                return "把它扔进井里";
            string action = verb switch
            {
                "use" => "使用", "trade" => "交易", "transfer" => "转移", "donate" => "捐赠",
                "preserve" => "加工保存", "butcher" => "屠宰", "harvest" => "采集",
                "break down" or "disassemble" => "拆解", "load" => "装填", "throw" => "投掷", _ => verb,
            };
            return extra.Length == 0 ? action + "它" : action + "它（" + extra + "）";
        }

        [VariableReplacer(new[] { "to.the.direction" }, Default = "somewhere", Capitalization = true, Override = true)]
        public static void DirectionTo(VariableContext context, GameObject item)
        {
            bool place = context.HasParameter("reviewZhPlace");
            bool location = context.HasParameter("reviewZhLocation");
            bool toward = context.HasParameter("reviewZhToward");
            if (!place && !location && !toward)
            {
                GameObjectReplacers.Direction(context, item);
                return;
            }
            GameObject player = The.Player;
            if (player == null || item == null || item == player)
                return;
            string direction = player.GetDirectionToward(item, context.HasParameter("general"));
            if ((context.HasParameter("notHeld") && item.IsHeldByPlayer())
                || (context.HasParameter("noHere") && (string.IsNullOrEmpty(direction) || direction == ".")))
                return;
            context.Value.Append(place ? Place(direction) : location ? AttributedPlace(direction) : Toward(direction, here: true));
        }

        [VariableReplacer(new[] { "reviewZhStackChoice" })]
        public static string StackChoice(VariableContext context, GameObject item)
            => context.FetchParameter(item.Count > 1 ? 0 : 1);

        [VariableReplacer(new[] { "to.its.direction" }, Default = "somewhere", Capitalization = true, Override = true)]
        public static string RelativeDirectionTo(VariableContext context, GameObject subject, GameObject item)
        {
            if (context.HasParameter("reviewZhLocation"))
                return AttributedPlace(subject.GetDirectionToward(item, context.HasParameter("general")));
            if (context.HasParameter("reviewZhToward"))
                return Toward(subject.GetDirectionToward(item, context.HasParameter("general")), here: false);
            return GameObjectReplacers.Direction(context, subject, item);
        }

        [VariableReplacer(new[] { "formatDirection" }, Default = "", Override = true)]
        public static void FormatDirection(VariableContext context, GameObject subject, string direction)
        {
            if (!context.HasParameter("reviewZhLocation"))
                GameObjectReplacers.Direction(context, subject, direction);
            else if (!string.IsNullOrEmpty(direction) && (!context.HasParameter("ifAny") || direction is not ("." or "?")))
                context.Value.Append(AttributedPlace(direction));
        }

        [VariableReplacer(new[] { "from.its.direction", "incomingDirection", "incomingDirectionDescription" },
            Default = "from somewhere", Override = true)]
        public static string RelativeDirectionFrom(VariableContext context, GameObject actor, string direction)
            => context.HasParameter("reviewZhSource")
                ? FromDirection(context, direction) : GameObjectReplacers.GetIncomingDirectionDescription(context, actor, direction);

        [VariableReplacer(new[] { "reviewZhFromDirection" })]
        public static string FromDirection(VariableContext context, string direction)
            => string.IsNullOrEmpty(direction) || (context.HasParameter("ifAny") && direction is "." or "?")
                ? "" : direction == "." ? "从附近" : "从" + Place(direction);

        [VariableReplacer(new[] { "reviewZhToward" })]
        public static string TowardDirection(VariableContext context, string direction) => Toward(direction, here: true);

        [VariableReplacer(new[] { "from.container.direction" }, Override = true)]
        public static void FromLiquidContainer(VariableContext context, GameObject actor, LiquidVolume liquid, string direction = null)
        {
            if (!context.HasParameter("reviewZh") || liquid.ParentObject == null)
            {
                LiquidReplacers.DescribeCollectLiquidFrom(context, actor, liquid, direction);
                return;
            }
            var container = liquid.ParentObject;
            if (liquid.IsOpenVolume())
            {
                string toward = actor.GetDirectionToward(container);
                context.Value.Append(FromDirection(context, toward == "?" && direction != null ? direction : toward));
            }
            else if (actor == container)
                context.Value.Append("从自己身上");
            else
            {
                context.Value.Append("从");
                if (container.CurrentCell != null)
                    context.Value.Append(AttributedPlace(actor.GetDirectionToward(container)));
                context.Value.Append(NativeChineseReplacers.Name(context, container)).Append("里");
            }
        }

        [VariableReplacer(new[] { "reviewZhLiquidModifiers" })]
        public static string LiquidModifiers(VariableContext context, IReadOnlyList<string> modifiers)
        {
            if (modifiers.Count == 0)
                return "";
            using var text = TextBuilder.Get();
            foreach (string modifier in modifiers)
            {
                if (text.Length > 0)
                    text.Append('、');
                if (modifier.EndsWith("的}}", StringComparison.Ordinal))
                    text.Append(modifier.Remove(modifier.Length - 3, 1));
                else
                    text.Append(modifier.TrimEnd('的'));
            }
            return text.Append('的').ToString();
        }

        private static bool TrySlot(string source, out string text)
            => Strings.TryGetString(BodySlots, BodySlots + ":" + source.ToLowerInvariant(), out text);

        [VariablePostProcessor(new[] { "reviewZhSlot", "reviewZhBodySlot" })]
        public static string BodySlot(VariableContext context)
        {
            string source = context.Value.ToString();
            if (!QuestText.IsChinese)
                return source;
            string plain = ConsoleLib.Console.Markup.Strip(source);
            return !string.IsNullOrEmpty(plain) && DescribePart(plain, context.HasParameter("concise"), out string text)
                ? source.Replace(plain, text) : source;
        }

        [VariablePostProcessor(new[] { "reviewZhChimericGroup" })]
        public static string ChimericGroup(VariableContext context)
        {
            string name = context.Value.ToString();
            return (name.StartsWith("双", StringComparison.Ordinal) ? "一" : "一组") + name;
        }

        [VariableReplacer(new[] { "reviewZhSinglePart" })]
        public static string SinglePart(VariableContext context, IReadOnlyList<BodyPart> parts)
        {
            if (parts.Count == 0)
                return "";
            string name = parts[0].GetOrdinalName();
            return NarrativeDisplayPatch.ConkPart(name) ?? name;
        }

        [VariableReplacer(new[] { "reviewZhPartTypeList" })]
        public static string PartTypeList(VariableContext context, IReadOnlyList<BodyPart> parts) =>
            NarrativeDisplayPatch.ConkParts(parts) ?? string.Join("或", parts.Select(part => part.GetOrdinalName()).Distinct());

        [VariableReplacer(new[] { "descriptiveCategory" }, Capitalization = true, Override = true)]
        public static void DescriptiveCategory(VariableContext context, GameObject item)
        {
            if (!QuestText.IsChinese || !context.HasParameter("reviewZhClassifier"))
            {
                GameObjectReplacers.DescriptiveCategory(context, item);
                return;
            }
            string category = StripRoundMarks(item.GetDescriptiveCategory());
            string classifier = item.GetPlurality() ? "这些" : category switch
            {
                "生物" or "有机体" => "这种",
                "植入体" => "这枚",
                "盾牌" => "这面",
                "物体" => "这个",
                _ => "这件",
            };
            context.Value.Append(classifier).Append(category);
        }

        [VariableReplacer(new[] { "this.category" }, Capitalization = true, Override = true)]
        public static void ThisObjectCategory(VariableContext context, GameObject item)
        {
            if (QuestText.IsChinese && item.IsPlayer() && XRL.Language.Grammar.AllowSecondPerson)
                context.Value.Append("你");
            else
                GameObjectReplacers.ThisObjectCategory(context, item);
        }

        [VariableReplacer(new[] { "exactDefiniteName" })]
        public static string ExactDefiniteName(VariableContext context, GameObject item) =>
            item.t(Single: context.HasParameter("single"), Stripped: context.HasParameter("stripped"));

        [VariablePostProcessor(new[] { "reviewZhEquippedHand" })]
        public static string EquippedHand(VariableContext context)
            => QuestText.IsChinese && context.Value.ToString() == "spotted claw" ? "斑纹爪" : BodySlot(context);

        [VariablePostProcessor(new[] { "reviewZhFactionTerm" })]
        public static string FactionTerm(VariableContext context)
        {
            string source = context.Value.ToString();
            if (!QuestText.IsChinese)
                return source;
            string plain = ConsoleLib.Console.Markup.Strip(source).Trim();
            string content = plain.ToLowerInvariant();
            string replacement = content == "resheph" ? Strings._S("Last Sultan Name", "Resheph")
                : Strings.TryGetString("HallelujahJeff.QudZh.FactionTerm", content, out string translated) ? translated : null;
            return replacement == null ? source : source.Trim().Replace(plain, replacement);
        }

        [VariablePostProcessor(new[] { "reviewZhPronounLabel" })]
        public static string PronounLabel(VariableContext context)
        {
            string source = context.Value.ToString();
            return QuestText.IsChinese ? source switch {
                "pronoun set" => "代词组", "gender" => "性别", _ => source,
            } : source;
        }

        [VariableReplacer(new[] { "reviewZhConversationPronouns" })]
        public static string ConversationPronouns(VariableContext context, GameObject speaker)
        {
            var pronouns = speaker.GetPronounSet();
            return pronouns == null ? "" : StripRoundMarks(LegacyPronounText.PronounChoice(pronouns));
        }

        [VariablePostProcessor(new[] { "reviewZhFactionParagraph" })]
        public static string FactionParagraph(VariableContext context)
        {
            string source = context.Value.ToString();
            return QuestText.IsChinese && !string.IsNullOrWhiteSpace(source) ? source + "〔第2轮〕" : source;
        }

        [VariableReplacer(new[] { "ordinalName" }, Capitalization = true, Override = true)]
        public static string OrdinalPart(VariableContext context, BodyPart part)
        {
            if (!context.HasParameter("reviewZh") || !DescribePart(part.Name, concise: true, out string name))
                return BodyPartReplacers.OrdinalName(context, part);
            if (!part.IgnorePosition && part.GetPartNameCount(part.Name) != 1)
                name = $"第{part.GetNamePosition()}处{name}";
            return PartColor(part, name);
        }

        [VariableReplacer(new[] { "cardinal" }, Capitalization = true, Override = true)]
        public static void CardinalPart(VariableContext context, BodyPart part)
        {
            string prefix = part.DescriptionPrefix switch
            {
                null or "" => "", "Worn on" => "佩戴于", "Worn across" => "横披于",
                "Worn as" => "用作", "Worn about" => "穿戴于", _ => null,
            };
            if (!context.HasParameter("reviewZh") || prefix == null || !DescribePart(part.Description, concise: false, out string name))
            {
                BodyPartReplacers.CardinalDescription(context, part);
                return;
            }
            int position = part.IgnorePosition ? 1 : part.GetDescriptionPosition();
            context.Value.Append(PartColor(part, prefix + name + (position == 1 ? "" : $"（{position}）")));
        }

        private static string PartColor(BodyPart part, string description)
        {
            string color = part.Abstract ? null : BodyPartCategory.GetColor(part.Category);
            return color == null ? description : "{{" + color + "|" + description + "}}";
        }

        internal static bool DescribePart(string source, bool concise, out string localized)
        {
            localized = null;
            if (string.IsNullOrEmpty(source))
                return false;

            using var prefix = TextBuilder.Get();
            string name;
            while (!TrySlot(source, out name))
            {
                int end = source.IndexOf(' ');
                string lower = source.ToLowerInvariant();
                if (end < 0)
                    end = lower.StartsWith("mid-fore", StringComparison.Ordinal) || lower.StartsWith("mid-hind", StringComparison.Ordinal) ? 8
                        : lower.StartsWith("fore", StringComparison.Ordinal) || lower.StartsWith("hind", StringComparison.Ordinal) ? 4
                        : lower.StartsWith("mid", StringComparison.Ordinal) ? 3 : -1;
                if (end <= 0 || end >= source.Length)
                    return false;
                string side = lower.Substring(0, end) switch
                {
                    "left" => concise ? "左" : "左侧", "right" => concise ? "右" : "右侧",
                    "upper" => "上方", "lower" => "下方", "inner" or "inside" => "内侧", "outer" or "outside" => "外侧",
                    "fore" => "前侧", "hind" => "后侧", "mid" => "中间", "mid-fore" => "中前侧", "mid-hind" => "中后侧",
                    _ => null,
                };
                if (side == null)
                    return false;
                prefix.Append(side);
                source = source.Substring(end).TrimStart();
            }
            if (concise && name == "头部" && prefix.Length > 0 && prefix[prefix.Length - 1] is '左' or '右')
                prefix.Append('侧');
            localized = prefix.Append(concise && name == "手部" ? "手" : name).ToString();
            return true;
        }
    }
}
