using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class GameCompilerProbe
{
    private static int Main(string[] args)
    {
        var managed = Directory.EnumerateFiles(args[0], "*.dll")
            .Where(path => Path.GetFileName(path) != "Assembly-CSharp.dll"
                && !path.Contains("UIElements") && !path.Contains("UnityEditor.") && !path.Contains("ExCSS"))
            .Append(args[1]);
        var options = new CSharpParseOptions().WithPreprocessorSymbols(args[2], args[3]);
        var sources = args.Skip(4).Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path)).ToArray();
        var compilation = CSharpCompilation.Create("QudZhCompilerProbe", sources,
            managed.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        var errors = result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        var warnings = result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning).ToArray();
        foreach (var diagnostic in errors.Concat(warnings.Where(warning => warning.Id != "CS0618")))
            Console.WriteLine(diagnostic);
        Version version = typeof(CSharpCompilation).Assembly.GetName().Version;
        Console.WriteLine($"Game Roslyn {version}: {sources.Length} source files, {errors.Length} errors, {warnings.Length} warnings ({warnings.Count(warning => warning.Id == "CS0618")} CS0618).");
        return result.Success ? 0 : 1;
    }
}
