// 维护 Mods/Coq_zh_Ehekatl/GameMethodTable.cs：模组源码里写死的方法编号（MethodDef token）→“按名字找”的键。
//
//   dotnet run --project tools/GameMethodTable -- table <模组目录> <Assembly-CSharp.dll>
//     扫描模组 *.cs 里的编号字面量（0x06xxxxxx 和十进制写法）。表里已有的保持不变；新出现的编号按给定程序集解析成键；
//     源码里不再出现的编号从表里删掉。给定的程序集必须是写下这些新编号时所用的游戏版本。
//   dotnet run --project tools/GameMethodTable -- check <模组目录> <Assembly-CSharp.dll>
//     用给定的（通常是新的）游戏程序集核对表里每个键能否唯一找到方法。游戏更新后先跑这个。
//
// 键 = 声明类型全名(嵌套用 +)|方法名|泛型参数个数|static 或 inst|参数类型简名(逗号分隔)|返回类型简名。
// 简名和运行时 System.Type.Name 一致（List`1、Int32&、String[]、T），GameMethods.cs 在游戏里按同样的规则匹配。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;

static class Program
{
    const string TableFile = "GameMethodTable.cs";
    // 十进制写法：0x06000000..0x0602FFFF 即 100663296..100859903
    static readonly Regex Literal = new(@"\b(0x06[0-9A-Fa-f]{6}|10[0-9]{7})\b");
    static bool IsMethodId(int value) => value >= 0x06000000 && value <= 0x0602FFFF;
    static readonly Regex Entry = new(@"\(0x([0-9A-F]{8}), ""([^""]*)""\)");

    static string Key(MethodDefinition m) => string.Join("|",
        m.DeclaringType.FullName.Replace('/', '+'), m.Name, m.GenericParameters.Count, m.IsStatic ? "static" : "inst",
        string.Join(",", m.Parameters.Select(p => p.ParameterType.Name)), m.ReturnType.Name);

    static IEnumerable<TypeDefinition> All(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(All));

    static int Main(string[] args)
    {
        if (args.Length != 3 || (args[0] != "table" && args[0] != "check"))
        {
            Console.Error.WriteLine("usage: table|check <模组目录> <Assembly-CSharp.dll>");
            return 2;
        }
        string tablePath = Path.Combine(args[1], TableFile);
        var table = File.Exists(tablePath)
            ? Entry.Matches(File.ReadAllText(tablePath)).ToDictionary(m => Convert.ToInt32(m.Groups[1].Value, 16), m => m.Groups[2].Value)
            : new Dictionary<int, string>();
        var module = ModuleDefinition.ReadModule(args[2]);
        var methods = module.Types.SelectMany(All).SelectMany(t => t.Methods).ToList();
        var byKey = methods.GroupBy(Key).ToDictionary(g => g.Key, g => g.ToList());
        return args[0] == "check" ? Check(table, byKey) : Table(args[1], tablePath, table, module, byKey);
    }

    static int Check(Dictionary<int, string> table, Dictionary<string, List<MethodDefinition>> byKey)
    {
        int bad = 0;
        // 附带写出“代号,该版本里的真实编号”，给测试驱动的 methodids 命令在游戏里逐个比对
        using var expect = new StreamWriter(Path.Combine(Path.GetTempPath(), "qudzh-methodids.csv"));
        foreach (var (id, key) in table.OrderBy(e => e.Key))
        {
            int hits = byKey.TryGetValue(key, out var list) ? list.Count : 0;
            if (hits == 1)
                expect.WriteLine($"0x{id:X8},0x{list[0].MetadataToken.ToInt32():X8}");
            if (hits != 1)
            {
                bad++;
                Console.WriteLine($"0x{id:X8}\t{(hits == 0 ? "找不到" : "不唯一")}\t{key}");
            }
        }
        Console.WriteLine($"{table.Count} 个编号，{bad} 个找不到或不唯一");
        return bad == 0 ? 0 : 1;
    }

    static int Table(string modDir, string tablePath, Dictionary<int, string> table, ModuleDefinition module,
        Dictionary<string, List<MethodDefinition>> byKey)
    {
        var used = new SortedSet<int>();
        foreach (var file in Directory.GetFiles(modDir, "*.cs").Where(f => Path.GetFileName(f) != TableFile))
            foreach (Match m in Literal.Matches(File.ReadAllText(file)))
            {
                int value = m.Value.StartsWith("0x") ? Convert.ToInt32(m.Value, 16) : int.Parse(m.Value);
                if (IsMethodId(value))
                    used.Add(value);
            }

        int added = 0, failed = 0;
        foreach (int id in used.Where(id => !table.ContainsKey(id)))
        {
            if (module.LookupToken(id) is not MethodDefinition method)
            {
                Console.WriteLine($"0x{id:X8}\t这个程序集里不是方法");
                failed++;
                continue;
            }
            string key = Key(method);
            if (byKey[key].Count != 1)
            {
                Console.WriteLine($"0x{id:X8}\t键不唯一\t{key}");
                failed++;
                continue;
            }
            table[id] = key;
            added++;
        }
        int removed = table.Keys.Where(id => !used.Contains(id)).ToList().Count(id => table.Remove(id));
        if (failed > 0)
        {
            Console.WriteLine($"{failed} 个编号无法生成键，没有写入");
            return 1;
        }

        var sb = new StringBuilder();
        sb.AppendLine("// 自动生成，不要手改：dotnet run --project tools/GameMethodTable -- table Mods/Coq_zh_Ehekatl <Assembly-CSharp.dll>");
        sb.AppendLine("// 源码里写死的方法编号只是代号（多数取自 2.0.213.18），GameMethods.cs 在运行时按右边的键找方法。");
        sb.AppendLine("namespace HallelujahJeff.QudZhWorkshopProbe");
        sb.AppendLine("{");
        sb.AppendLine("    internal static partial class GameMethods");
        sb.AppendLine("    {");
        sb.AppendLine("        private static readonly (int Id, string Key)[] Table =");
        sb.AppendLine("        {");
        foreach (var (id, key) in table.OrderBy(e => e.Key))
            sb.AppendLine($"            (0x{id:X8}, \"{key}\"),");
        sb.AppendLine("        };");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        File.WriteAllText(tablePath, sb.ToString(), new UTF8Encoding(true));
        Console.WriteLine($"{table.Count} 个编号：新增 {added}，删除 {removed}");
        return 0;
    }
}
