using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;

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

    private static int Main(string[] args)
    {
        if (args.Length != 4)
            throw new ArgumentException("Usage: DllChangeInventory stock.dll patched.dll PatchBuilder.dll output.csv");
        var builder = Assembly.LoadFrom(Path.GetFullPath(args[2]));
        var type = builder.GetType("BodyFingerprint", throwOnError: true);
        var body = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { false }, CultureInfo.InvariantCulture);
        var get = type.GetMethod("Get");
        var fingerprint = (Func<MethodDefinition, string>)get.CreateDelegate(typeof(Func<MethodDefinition, string>), body);
        using var stock = ModuleDefinition.ReadModule(args[0]);
        using var patched = ModuleDefinition.ReadModule(args[1]);
        var before = Read(stock, fingerprint).ToDictionary(entry => (entry.Kind, entry.Key));
        var after = Read(patched, fingerprint).ToDictionary(entry => (entry.Kind, entry.Key));
        var stockTokens = stock.GetTypes().SelectMany(type => type.Methods)
            .ToDictionary(method => method.FullName + "!" + method.GenericParameters.Count,
                method => method.MetadataToken.ToInt32().ToString("X8"));
        using var output = new StreamWriter(args[3], false, new UTF8Encoding(false));
        output.WriteLine("kind,change,declaring_type,signature,stock_body_sha256,patched_body_sha256,stock_metadata_sha256,patched_metadata_sha256,stock_il_count,patched_il_count,stock_token");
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
            if (key.Kind == "method")
                stockTokens.TryGetValue(key.Key, out token);
            output.WriteLine(Csv(key.Kind, change, (result ?? original).Owner, key.Key, original?.Body, result?.Body,
                original?.Metadata, result?.Metadata, original?.Instructions, result?.Instructions, token));
            written++;
        }
        Console.WriteLine($"Inventory covers {before.Count} stock and {after.Count} patched records. Wrote {written} differences.");
        return 0;
    }
}
