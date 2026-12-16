using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using XRL.World;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // 补丁源码里写死的方法编号（MethodDef token）只当作代号使用。游戏每次重新编译，真实编号都会整体顺移，
    // 所以运行时按 GameMethodTable.cs 里的“类型|方法名|泛型参数个数|static/inst|参数类型简名|返回类型简名”在当前游戏里找方法，
    // 再把真实编号换回代号（QudId），原有的比较和查表写法因此不用改。
    // 新写的补丁请直接用 AccessTools 按名字找方法；确实要写编号时，改完源码运行 tools/GameMethodTable 更新表。
    internal static partial class GameMethods
    {
        internal static readonly Module GameModule = typeof(GameObject).Module;
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static readonly object Gate = new object();
        private static volatile Dictionary<int, MethodBase> byId;
        private static Dictionary<int, int> idByToken;

        // 记录找不到或不唯一的代号，便于跟版时排查。
        internal static readonly Dictionary<int, string> Unresolved = new Dictionary<int, string>();

        internal static MethodBase Resolve(int id)
        {
            Build();
            return byId.TryGetValue(id, out var method) ? method : null;
        }

        // 游戏里的方法返回它的代号；表外的方法和别的程序集的方法返回按位取反的真实编号，不会和任何代号相等
        internal static int QudId(this MemberInfo member)
        {
            Build();
            int token = member.MetadataToken;
            return member.Module == GameModule && idByToken.TryGetValue(token, out int id) ? id : ~token;
        }

        // 方法体指纹：逐条指令记下操作码和操作数，调用的方法、字段、类型写成名字，跳转写成目标指令序号。
        // 不含任何编号，所以游戏重新编译后，只要方法本身没改，指纹就不变（直接对 IL 字节求哈希做不到这一点）。
        internal static string BodyHash(MethodBase method)
        {
            var code = PatchProcessor.GetOriginalInstructions(method);
            var labels = new Dictionary<Label, int>();
            for (int i = 0; i < code.Count; i++)
                foreach (var label in code[i].labels)
                    labels[label] = i;
            var text = new StringBuilder();
            foreach (var op in code)
            {
                text.Append(op.opcode.Name).Append(' ');
                switch (op.operand)
                {
                    case MethodBase callee:
                        text.Append(callee.DeclaringType?.FullName).Append("::").Append(callee.Name).Append('(')
                            .Append(string.Join(",", callee.GetParameters().Select(p => p.ParameterType.Name))).Append(')');
                        break;
                    case FieldInfo field:
                        text.Append(field.DeclaringType?.FullName).Append("::").Append(field.Name);
                        break;
                    case Type type:
                        text.Append(type.FullName);
                        break;
                    case Label label:
                        text.Append('@').Append(labels.TryGetValue(label, out int at) ? at : -1);
                        break;
                    case Label[] targets:
                        text.Append(string.Join(",", targets.Select(t => "@" + (labels.TryGetValue(t, out int to) ? to : -1))));
                        break;
                    case LocalBuilder local:
                        text.Append('V').Append(local.LocalIndex);
                        break;
                    case IFormattable number:
                        text.Append(number.ToString(null, CultureInfo.InvariantCulture));
                        break;
                    default:
                        text.Append(op.operand);
                        break;
                }
                text.Append('\n');
            }
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "");
        }

        private static void Build()
        {
            if (byId != null)
                return;
            lock (Gate)
            {
                if (byId != null)
                    return;
                var methods = new Dictionary<int, MethodBase>();
                var ids = new Dictionary<int, int>();
                foreach (var (id, key) in Table)
                {
                    var found = Find(key);
                    if (found.Count == 1)
                    {
                        methods[id] = found[0];
                        ids[found[0].MetadataToken] = id;
                    }
                    else
                    {
                        Unresolved[id] = (found.Count == 0 ? "not found: " : "ambiguous: ") + key;
                    }
                }
                foreach (var entry in Unresolved)
                    UnityEngine.Debug.LogWarning($"[QudZh] Unresolved method 0x{entry.Key:X8}: {entry.Value}");
                idByToken = ids;
                byId = methods;
            }
        }

        private static List<MethodBase> Find(string key)
        {
            string[] part = key.Split('|');
            var type = GameModule.Assembly.GetType(part[0], false);
            if (type == null)
                return new List<MethodBase>();
            string name = part[1];
            int arity = int.Parse(part[2]);
            bool isStatic = part[3] == "static";
            string parameters = part[4];
            string returns = part[5];
            IEnumerable<MethodBase> candidates = name == ".ctor" || name == ".cctor"
                ? type.GetConstructors(All)
                : type.GetMethods(All).Where(method => method.Name == name);
            return candidates.Where(method => method.IsStatic == isStatic
                    && (method.IsGenericMethodDefinition ? method.GetGenericArguments().Length : 0) == arity
                    && string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name)) == parameters
                    && ((method as MethodInfo)?.ReturnType.Name ?? "Void") == returns)
                .ToList();
        }
    }
}
