"""Compile all mod scripts with the Roslyn assemblies bundled with the game."""

import argparse
from pathlib import Path
import sys
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview", type=Path, required=True, help="Mod folder to compile.")
    args = parser.parse_args()
    sources = sorted(args.preview.resolve().rglob("*.cs"))
    if not sources:
        parser.error("The mod directory does not contain C# scripts.")

    research = ROOT.parent / "LocalizationResearch/LocalizationResearch/TemplateGeneration/TemplatePatch-2.0.212.32"
    sys.path.insert(0, str(research))
    import build_patch as build
    from verify_runtime import native_run

    names = ("mscorlib.dll", "System.dll", "System.Core.dll", "netstandard.dll", "System.Collections.Immutable.dll",
             "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll")
    workspace = ROOT / "local"
    workspace.mkdir(exist_ok=True)
    with TemporaryDirectory(prefix="game-compiler-", dir=workspace) as directory:
        exe = Path(directory) / "GameCompilerProbe.exe"
        build.run([build.DOTNET, build.CSC, "/nologo", "/nostdlib+", "/utf8output", f"/out:{exe}",
                   *(f"/reference:{build.MANAGED / name}" for name in names), Path(__file__).with_name("GameCompilerProbe.cs")])
        stock = build.STOCK_BACKUP
        return native_run(exe, [build.MANAGED, stock, "VERSION_1_1", "BUILD_2_0_212", *sources], stage=stock.parent)


if __name__ == "__main__":
    sys.exit(main())
