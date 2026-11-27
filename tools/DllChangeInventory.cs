using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class DllChangeInventory
{
    private sealed record Entry(string Kind, string Key, string Owner, string Body, string Metadata, int Instructions);

    private static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));
    private static string TextHash(params object[] values) =>
        Hash(Encoding.UTF8.GetBytes(string.Concat(values.Select(value =>
        {
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            return text.Length.ToString(CultureInfo.InvariantCulture) + ":" + text;
        }))));

    private static string Attrs(Mono.Cecil.ICustomAttributeProvider item) => TextHash(item.CustomAttributes
        .Select(attr => TextHash(attr.Constructor.FullName, Hash(attr.GetBlob()))).Cast<object>().ToArray());

    private static string Generics(IGenericParameterProvider item) => TextHash(item.GenericParameters.Select(parameter =>
        TextHash(parameter.Name, parameter.Attributes, Attrs(parameter),
            TextHash(parameter.Constraints.Select(c => TextHash(c.ConstraintType.FullName, Attrs(c))).Cast<object>().ToArray())))
        .Cast<object>().ToArray());

    private static string Members(IEnumerable<IMemberDefinition> members) =>
        TextHash(members.Select(member => member?.FullName ?? "").Cast<object>().ToArray());

    private static IEnumerable<Entry> Read(ModuleDefinition module, Func<MethodDefinition, string> fingerprint)
    {
        foreach (var type in module.GetTypes())
        {
            yield return new("type", type.FullName, type.DeclaringType?.FullName ?? type.Namespace, "",
                TextHash(type.Attributes, type.BaseType?.FullName, type.PackingSize, type.ClassSize, Attrs(type), Generics(type),
                    TextHash(type.Interfaces.Select(item => TextHash(item.InterfaceType.FullName, Attrs(item))).Cast<object>().ToArray())), 0);
            foreach (var method in type.Methods)
            {
                string name = method.FullName + "!" + method.GenericParameters.Count;
                yield return new("method", name, type.FullName, fingerprint(method),
                    TextHash(method.Attributes, method.ImplAttributes, method.CallingConvention, method.SemanticsAttributes,
                        method.PInvokeInfo?.EntryPoint, method.PInvokeInfo?.Module?.Name, method.PInvokeInfo?.Attributes,
                        Attrs(method), Attrs(method.MethodReturnType), method.MethodReturnType.Attributes,
                        Generics(method), TextHash(method.Overrides.Select(o => o.FullName).Cast<object>().ToArray()),
                        TextHash(method.Parameters.Select(p => TextHash(p.Name, p.Attributes, p.HasConstant ? p.Constant : null,
                            p.HasMarshalInfo ? (object)p.MarshalInfo.NativeType : null, Attrs(p))).Cast<object>().ToArray())),
                    method.HasBody ? method.Body.Instructions.Count : 0);
            }
            foreach (var field in type.Fields)
                yield return new("field", field.FullName, type.FullName, "",
                    TextHash(field.Attributes, field.Offset, field.HasConstant ? field.Constant : null,
                        field.HasMarshalInfo ? (object)field.MarshalInfo.NativeType : null, Attrs(field), Hash(field.InitialValue)), 0);
            foreach (var property in type.Properties)
                yield return new("property", property.FullName, type.FullName, "",
                    TextHash(property.Attributes, property.GetMethod?.FullName, property.SetMethod?.FullName,
                        property.HasConstant ? property.Constant : null, Members(property.OtherMethods), Attrs(property)), 0);
            foreach (var ev in type.Events)
                yield return new("event", ev.FullName, type.FullName, "",
                    TextHash(ev.Attributes, ev.AddMethod?.FullName, ev.RemoveMethod?.FullName, ev.InvokeMethod?.FullName,
                        Members(ev.OtherMethods), Attrs(ev)), 0);
        }
        foreach (var reference in module.AssemblyReferences)
            yield return new("assembly-reference", reference.FullName, "", "", TextHash(reference.Attributes), 0);
        foreach (var reference in module.ModuleReferences)
            yield return new("module-reference", reference.Name, "", "", "", 0);
        foreach (var resource in module.Resources)
            yield return new("resource", resource.Name, "", "",
                TextHash(resource.Attributes, resource.ResourceType, resource is EmbeddedResource embedded
                    ? Hash(embedded.GetResourceData()) : resource is LinkedResource linked ? linked.File
                    : resource is AssemblyLinkedResource assembly ? assembly.Assembly?.FullName : ""), 0);
    }

    private static string Csv(params object[] values) => string.Join(",", values.Select(value =>
        "\"" + (value?.ToString() ?? "").Replace("\"", "\"\"") + "\""));

    private static IEnumerable<(string Kind, string First, string Second, int Offset)> LanguageOperands(MethodDefinition method)
    {
        if (!method.HasBody)
            yield break;
        var instructions = method.Body.Instructions;
        string previous = null;
        foreach (var instruction in instructions)
        {
            if (instruction.OpCode.Code == Code.Nop)
                continue;
            if (instruction.OpCode.Code == Code.Ldstr && instruction.Operand is string value)
            {
                yield return ("literal", value, "", instruction.Offset);
                if (previous != null)
                    yield return ("adjacent-literals", previous, value, instruction.Offset);
                previous = value;
            }
            else
            {
                previous = null;
                if (instruction.Operand is MethodReference called && instruction.OpCode.FlowControl == FlowControl.Call)
                    yield return ("call", called.FullName, "", instruction.Offset);
            }
        }
    }

    private static void WriteLanguageChanges(TextWriter output, MethodDefinition stock, MethodDefinition archived)
    {
        var before = LanguageOperands(stock).ToLookup(item => (item.Kind, item.First, item.Second));
        var after = LanguageOperands(archived).ToLookup(item => (item.Kind, item.First, item.Second));
        string token = stock.MetadataToken.ToInt32().ToString("X8");
        foreach (var item in before.Select(group => group.Key).Union(after.Select(group => group.Key)))
        {
            int oldCount = before[item].Count();
            int archiveCount = after[item].Count();
            if (oldCount == archiveCount)
                continue;
            string offsets = string.Join(" ", after[item].Select(value => value.Offset.ToString("X4")));
            output.WriteLine(Csv(token, item.Kind, item.First, item.Second, oldCount, archiveCount, offsets));
        }
    }

    private static readonly HashSet<string> LiteralLookups = new[] { "RightPanelLiteral", "RightPanelLiteralUnmarked", "NativeReviewDisplay", "_S" }
        .Select(name => $"System.String XRL.Language.Strings::{name}(System.String,System.String)")
        .ToHashSet(StringComparer.Ordinal);

    private const string EffectProjection = "System.String XRL.World.Effect::QudL10nLocalizeDisplayText(System.String)";

    private static IEnumerable<Instruction> ReferencedInstructions(MethodDefinition method)
        => method.Body.Instructions.SelectMany(instruction => instruction.Operand switch
        {
            Instruction branch => new[] { branch }, Instruction[] branches => branches, _ => Array.Empty<Instruction>()
        }).Concat(method.Body.ExceptionHandlers.SelectMany(handler => new[] { handler.TryStart, handler.TryEnd,
            handler.HandlerStart, handler.HandlerEnd, handler.FilterStart }));

    private static string CheckEffectProjection(MethodDefinition stock, MethodDefinition archive, string stockHash,
        Func<MethodDefinition, string> normalizedFingerprint)
    {
        int token = stock.MetadataToken.ToInt32();
        string route = token switch
        {
            0x0600D0B5 => "variable-name", 0x0600D0B6 => "variable-description",
            0x06002AF4 => "list-name", 0x06002D71 => "stage-after-raw-visibility",
            _ => null,
        };
        if (route == null || !archive.HasBody || !stock.HasBody)
            return null;
        var code = archive.Body.Instructions;
        var calls = code.Where(op => op.OpCode.Code == Code.Callvirt && (op.Operand as MethodReference)?.FullName == EffectProjection).ToArray();
        if (calls.Length != 1)
            return null;
        int at = code.IndexOf(calls[0]);
        int[] removals = token switch
        {
            0x0600D0B5 or 0x0600D0B6 when at == 3 && code[0].OpCode.Code == Code.Ldarg_1 && code[1].OpCode.Code == Code.Ldarg_1
                => new[] { 0, at },
            0x06002AF4 when at >= 5 && code[at - 5].OpCode.Code == Code.Ldloc_0 && code[at - 3].OpCode.Code == Code.Ldloc_0
                && code[at - 4].OpCode.Code == Code.Ldfld && code[at - 2].OpCode.Code == Code.Ldfld
                && (code[at - 4].Operand as FieldReference)?.FullName == (code[at - 2].Operand as FieldReference)?.FullName
                => new[] { at - 5, at - 4, at },
            0x06002D71 when at >= 3 && at + 1 < code.Count && code[at - 3].OpCode.Code is Code.Brtrue or Code.Brtrue_S
                && code[at - 2].OpCode.Code == Code.Ldloc_3 && code[at - 1].OpCode.Code == Code.Ldloc_S
                && code[at + 1].OpCode.Code == Code.Stloc_S && ReferenceEquals(code[at - 1].Operand, code[at + 1].Operand)
                => new[] { at - 2, at - 1, at, at + 1 },
            _ => Array.Empty<int>(),
        };
        Instruction stageBranch = null;
        if (token == 0x06002D71 && removals.Length != 0 && code.Count == stock.Body.Instructions.Count + removals.Length + 1
            && at + 5 < code.Count && code[^2].OpCode.Code == Code.Endfinally && code[^1].OpCode.Code == Code.Ret)
        {
            // The archive spells the stock unchanged-text exit as a branch over an early return.
            int[] earlyReturns = Enumerable.Range(at + 2, code.Count - at - 5).Where(i =>
                code[i].OpCode.Code == Code.Call && (code[i].Operand as MethodReference)?.FullName == "System.Boolean System.String::op_Inequality(System.String,System.String)"
                && code[i + 1].OpCode.Code == Code.Brtrue_S && code[i + 2].OpCode.Code == Code.Ret
                && code[i + 3].OpCode.Code == Code.Ldarg_0 && ReferenceEquals(code[i + 1].Operand, code[i + 3])).ToArray();
            if (earlyReturns.Length == 1)
            {
                stageBranch = code[earlyReturns[0] + 1];
                removals = removals.Append(earlyReturns[0] + 2).ToArray();
            }
        }
        if (removals.Length == 0 || code.Count - removals.Length != stock.Body.Instructions.Count)
            return null;
        var removed = removals.Select(index => (Index: index, Op: code[index])).ToArray();
        var removedOps = removed.Select(item => item.Op).ToHashSet();
        if (ReferencedInstructions(archive).Any(removedOps.Contains))
            return null;
        var previousBranch = (stageBranch?.OpCode, stageBranch?.Operand);
        if (stageBranch != null)
        {
            stageBranch.OpCode = OpCodes.Brfalse_S;
            stageBranch.Operand = code[^1];
        }
        foreach (int index in removals.Reverse())
            code.RemoveAt(index);
        try
        {
            return normalizedFingerprint(archive) == stockHash ? route : null;
        }
        finally
        {
            foreach (var item in removed)
                code.Insert(item.Index, item.Op);
            if (stageBranch != null)
            {
                stageBranch.OpCode = previousBranch.Item1.Value;
                stageBranch.Operand = previousBranch.Item2;
            }
        }
    }

    private static bool CheckDrinkLookups(MethodDefinition stock, MethodDefinition archive, string stockHash,
        Func<MethodDefinition, string> normalizedFingerprint)
    {
        if (stock.MetadataToken.ToInt32() != 0x06003C24 || !stock.HasBody || !archive.HasBody)
            return false;
        var code = archive.Body.Instructions;
        if (code.Count != stock.Body.Instructions.Count + 4 || code[0].OpCode.Code != Code.Ldstr
            || !Equals(code[0].Operand, "QudNativeReview MessageOnDrink Message") || code[1].OpCode.Code != Code.Ldstr
            || !Equals(code[1].Operand, "QudL10n.RightPanelLog.DrinkMessage") || code[2].OpCode.Code != Code.Ldarg_1
            || code[3].OpCode.Code != Code.Call || (code[3].Operand as MethodReference)?.FullName
                != "System.String XRL.Language.Strings::RightPanelLiteral(System.String,System.String)"
            || code[4].OpCode.Code != Code.Call || (code[4].Operand as MethodReference)?.FullName
                != "System.String XRL.Language.Strings::NativeReviewDisplay(System.String,System.String)")
            return false;
        int[] removals = { 0, 1, 3, 4 };
        var removed = removals.Select(index => (Index: index, Op: code[index])).ToArray();
        var removedOps = removed.Select(item => item.Op).ToHashSet();
        if (ReferencedInstructions(archive).Any(removedOps.Contains))
            return false;
        foreach (int index in removals.Reverse())
            code.RemoveAt(index);
        try
        {
            return normalizedFingerprint(archive) == stockHash;
        }
        finally
        {
            foreach (var item in removed)
                code.Insert(item.Index, item.Op);
        }
    }

    private static (string Scope, string Text) CheckFixedMutationGuard(MethodDefinition stock, MethodDefinition archive)
    {
        if (stock.DeclaringType.Namespace != "XRL.World.Parts.Mutation" || !stock.HasBody || !archive.HasBody
            || stock.ReturnType.FullName != "System.String")
            return default;
        string field = stock.Name switch
        {
            "GetDescription" when stock.Parameters.Count == 0 => "Description",
            "GetLevelText" when stock.Parameters.Count == 1 && stock.Parameters[0].ParameterType.FullName == "System.Int32" => "LevelText",
            _ => null,
        };
        if (field == null)
            return default;
        var code = archive.Body.Instructions;
        string scope = "QudNativeReview Mutation " + stock.DeclaringType.Name + " " + field;
        if (code.Count <= 8 || stock.Body.Instructions.Count == 0
            || code[0].OpCode.Code != Code.Call || (code[0].Operand as MethodReference)?.FullName
                != "System.String XRL.Language.LanguageLoader::get_ActiveLanguage()"
            || code[1].OpCode.Code != Code.Ldstr || !Equals(code[1].Operand, "zh")
            || code[2].OpCode.Code != Code.Call || (code[2].Operand as MethodReference)?.FullName
                != "System.Boolean System.String::op_Equality(System.String,System.String)"
            || code[3].OpCode.Code is not (Code.Brfalse or Code.Brfalse_S) || !ReferenceEquals(code[3].Operand, code[8])
            || code[4].OpCode.Code != Code.Ldstr || !Equals(code[4].Operand, scope)
            || code[5].OpCode.Code != Code.Ldstr || code[5].Operand is not string text
            || code[6].OpCode.Code != Code.Call || (code[6].Operand as MethodReference)?.FullName
                != "System.String XRL.Language.Strings::_S(System.String,System.String)"
            || code[7].OpCode.Code != Code.Ret)
            return default;
        var removed = code.Take(8).ToArray();
        if (ReferencedInstructions(archive).Any(removed.Contains))
            return default;
        return ConstantStringResult(stock.Body.Instructions) == text && ConstantStringResult(code.Skip(8)) == text ? (scope, text) : default;
    }

    private static string ConstantStringResult(IEnumerable<Instruction> body)
    {
        var values = new List<string>();
        var code = body.ToArray();
        if (code.Length == 0 || code[^1].OpCode.Code != Code.Ret)
            return null;
        foreach (var op in code.Take(code.Length - 1))
        {
            if (op.OpCode.Code == Code.Ldstr && op.Operand is string text)
                values.Add(text);
            else if (op.OpCode.Code == Code.Call && op.Operand is MethodReference method
                && method.DeclaringType.FullName == "System.String" && method.Name == "Concat"
                && method.Parameters.Count >= 2 && method.Parameters.Count <= values.Count
                && method.Parameters.All(parameter => parameter.ParameterType.FullName == "System.String"))
            {
                int start = values.Count - method.Parameters.Count;
                string value = string.Concat(values.Skip(start));
                values.RemoveRange(start, method.Parameters.Count);
                values.Add(value);
            }
            else
                return null;
        }
        return values.Count == 1 ? values[0] : null;
    }

    private static void WriteLiteralInsertions(TextWriter output, MethodDefinition stock, MethodDefinition archived,
        string stockHash, Func<MethodDefinition, string> normalizedFingerprint)
    {
        if (!stock.HasBody || !archived.HasBody)
            return;
        var instructions = archived.Body.Instructions.ToArray();
        var stockCalls = stock.Body.Instructions.Where(instruction => instruction.OpCode.Code == Code.Call)
            .Select(instruction => (instruction.Operand as MethodReference)?.FullName).ToHashSet(StringComparer.Ordinal);
        var removals = new HashSet<Instruction>();
        var labels = new Dictionary<Instruction, Instruction>();
        var wrappers = new List<(Instruction Literal, string Scope, string Lookup)>();
        for (int i = 2; i < instructions.Length; i++)
        {
            if (instructions[i].OpCode.Code != Code.Call || instructions[i].Operand is not MethodReference call
                || !LiteralLookups.Contains(call.FullName) || stockCalls.Contains(call.FullName))
                continue;
            var context = instructions[i - 2];
            var literal = instructions[i - 1];
            if (context.OpCode.Code != Code.Ldstr || context.Operand is not string scope || literal.OpCode.Code != Code.Ldstr)
                return;
            removals.Add(context);
            removals.Add(instructions[i]);
            labels.Add(context, literal);
            wrappers.Add((literal, scope, call.Name));
        }
        if (wrappers.Count == 0 || instructions.Length - removals.Count != stock.Body.Instructions.Count)
            return;

        var handlers = archived.Body.ExceptionHandlers;
        IEnumerable<Instruction> targets = ReferencedInstructions(archived);
        // A jump into the middle of a lookup is not equivalent to the original literal load.
        var literalTargets = wrappers.Select(wrapper => wrapper.Literal).ToHashSet();
        if (targets.Any(target => target != null && (literalTargets.Contains(target)
            || removals.Contains(target) && !labels.ContainsKey(target))))
            return;

        Instruction Redirect(Instruction instruction) => instruction != null && labels.TryGetValue(instruction, out var literal)
            ? literal : instruction;
        foreach (var instruction in instructions)
        {
            if (instruction.Operand is Instruction branch)
                instruction.Operand = Redirect(branch);
            else if (instruction.Operand is Instruction[] branches)
                instruction.Operand = branches.Select(Redirect).ToArray();
        }
        foreach (var handler in handlers)
        {
            handler.TryStart = Redirect(handler.TryStart);
            handler.TryEnd = Redirect(handler.TryEnd);
            handler.HandlerStart = Redirect(handler.HandlerStart);
            handler.HandlerEnd = Redirect(handler.HandlerEnd);
            handler.FilterStart = Redirect(handler.FilterStart);
        }
        var body = archived.Body.Instructions;
        for (int i = body.Count - 1; i >= 0; i--)
            if (removals.Contains(body[i]))
                body.RemoveAt(i);
        if (normalizedFingerprint(archived) != stockHash)
            return;

        string token = stock.MetadataToken.ToInt32().ToString("X8");
        foreach (var (literal, scope, lookup) in wrappers)
        {
            var original = stock.Body.Instructions[body.IndexOf(literal)];
            output.WriteLine(Csv(token, original.Offset.ToString("X4"), scope, (string)literal.Operand, stockHash, lookup));
        }
    }

    private static void WriteEffectDisplayLiterals(TextWriter output, ModuleDefinition archive, Func<MethodDefinition, string> fingerprint)
    {
        var method = archive.GetType("XRL.World.Effect")?.Methods.SingleOrDefault(method =>
            method.FullName == "System.String XRL.World.Effect::QudL10nLocalizeDisplayText(System.String)");
        output.WriteLine("archive_method,archive_body_sha256,offset,effect_type,scope,key");
        if (method?.HasBody != true)
            return;
        var code = method.Body.Instructions;
        string hash = fingerprint(method);
        for (int i = 0; i + 11 < code.Count; i++)
        {
            // Both mismatch branches must skip exactly one literal lookup and its return.
            bool FallsThrough(int instruction) => (code[instruction].OpCode.Code is Code.Brfalse or Code.Brfalse_S)
                && ReferenceEquals(code[instruction].Operand, code[i + 11]);
            if (code[i].OpCode.Code != Code.Ldarg_0 || code[i + 1].OpCode.Code != Code.Isinst
                || code[i + 1].Operand is not TypeReference effect || !effect.FullName.StartsWith("XRL.World.Effects.", StringComparison.Ordinal)
                || !FallsThrough(i + 2) || code[i + 3].OpCode.Code != Code.Ldarg_1
                || code[i + 4].OpCode.Code != Code.Ldstr || code[i + 4].Operand is not string key
                || code[i + 5].OpCode.Code != Code.Call || (code[i + 5].Operand as MethodReference)?.FullName
                    != "System.Boolean System.String::op_Equality(System.String,System.String)"
                || !FallsThrough(i + 6) || code[i + 7].OpCode.Code != Code.Ldstr || code[i + 7].Operand is not string scope
                || code[i + 8].OpCode.Code != Code.Ldstr || !Equals(code[i + 8].Operand, key)
                || code[i + 9].OpCode.Code != Code.Call || (code[i + 9].Operand as MethodReference)?.FullName
                    != "System.String XRL.Language.Strings::_S(System.String,System.String)" || code[i + 10].OpCode.Code != Code.Ret)
                continue;
            output.WriteLine(Csv(method.FullName, hash, code[i].Offset.ToString("X4"), effect.FullName, scope, key));
        }
    }

    private static int Main(string[] args)
    {
        if (args.Length < 4 || args.Length > 7)
            throw new ArgumentException("Usage: DllChangeInventory stock.dll patched.dll PatchBuilder.dll output.csv [method-operands.csv [fixed-literal-insertions.csv [effect-display-literals.csv]]]");
        var builder = Assembly.LoadFrom(Path.GetFullPath(args[2]));
        var type = builder.GetType("BodyFingerprint", throwOnError: true);
        var body = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { false }, CultureInfo.InvariantCulture);
        var get = type.GetMethod("Get");
        var fingerprint = (Func<MethodDefinition, string>)get.CreateDelegate(typeof(Func<MethodDefinition, string>), body);
        var normalizedBody = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { false }, CultureInfo.InvariantCulture);
        var normalizedFingerprint = (Func<MethodDefinition, string>)get.CreateDelegate(typeof(Func<MethodDefinition, string>), normalizedBody);
        using var stock = ModuleDefinition.ReadModule(args[0]);
        using var patched = ModuleDefinition.ReadModule(args[1]);
        var before = Read(stock, fingerprint).ToDictionary(entry => (entry.Kind, entry.Key));
        var after = Read(patched, fingerprint).ToDictionary(entry => (entry.Kind, entry.Key));
        var stockMethods = stock.GetTypes().SelectMany(type => type.Methods)
            .ToDictionary(method => method.FullName + "!" + method.GenericParameters.Count);
        using var operands = args.Length >= 5 ? new StreamWriter(args[4], false, new UTF8Encoding(false)) : null;
        using var insertions = args.Length >= 6 ? new StreamWriter(args[5], false, new UTF8Encoding(false)) : null;
        using var effectDisplay = args.Length == 7 ? new StreamWriter(args[6], false, new UTF8Encoding(false)) : null;
        if (effectDisplay != null)
            WriteEffectDisplayLiterals(effectDisplay, patched, fingerprint);
        var archiveMethods = operands == null ? null : patched.GetTypes().SelectMany(item => item.Methods)
            .ToDictionary(method => method.FullName + "!" + method.GenericParameters.Count);
        operands?.WriteLine("stock_token,kind,first,second,stock_count,archive_count,archive_offsets");
        insertions?.WriteLine("stock_token,stock_offset,scope,key,stock_body_sha256,lookup");
        using var output = new StreamWriter(args[3], false, new UTF8Encoding(false));
        output.WriteLine("kind,change,declaring_type,signature,stock_body_sha256,patched_body_sha256,stock_metadata_sha256,patched_metadata_sha256,stock_il_count,patched_il_count,stock_token,effect_projection_change,drink_lookup_only,mutation_lookup_scope,mutation_lookup_key_base64");
        int written = 0;
        foreach (var key in before.Keys.Union(after.Keys).OrderBy(key => key.Kind, StringComparer.Ordinal)
                     .ThenBy(key => key.Key, StringComparer.Ordinal))
        {
            before.TryGetValue(key, out var original);
            after.TryGetValue(key, out var result);
            if (original == result)
                continue;
            string change = original == null ? "added" : result == null ? "removed"
                : original.Body != result.Body && original.Metadata != result.Metadata ? "body-and-metadata"
                : original.Body != result.Body ? "body" : "metadata";
            string token = null;
            string effectProjection = null;
            string drinkLookup = null;
            (string Scope, string Text) mutation = default;
            if (key.Kind == "method" && stockMethods.TryGetValue(key.Key, out var method))
            {
                token = method.MetadataToken.ToInt32().ToString("X8");
                if (operands != null && result != null && original.Body != result.Body)
                    WriteLanguageChanges(operands, method, archiveMethods[key.Key]);
                if (insertions != null && change == "body")
                {
                    effectProjection = CheckEffectProjection(method, archiveMethods[key.Key], original.Body, normalizedFingerprint);
                    if (CheckDrinkLookups(method, archiveMethods[key.Key], original.Body, normalizedFingerprint))
                        drinkLookup = "right-panel-then-native-review";
                    mutation = CheckFixedMutationGuard(method, archiveMethods[key.Key]);
                    if (effectProjection == null && drinkLookup == null && mutation.Scope == null)
                        WriteLiteralInsertions(insertions, method, archiveMethods[key.Key], original.Body, normalizedFingerprint);
                }
            }
            output.WriteLine(Csv(key.Kind, change, (result ?? original).Owner, key.Key, original?.Body, result?.Body,
                original?.Metadata, result?.Metadata, original?.Instructions, result?.Instructions, token, effectProjection, drinkLookup,
                mutation.Scope, mutation.Text == null ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(mutation.Text))));
            written++;
        }
        Console.WriteLine($"Inventory covers {before.Count} stock and {after.Count} patched records. Wrote {written} differences.");
        return 0;
    }
}
