"""打 Diaspora 适配版的 Release 包。

python tools/release/pack.py
输出 dist/qud-zh-diaspora-<版本>.zip，里面是一个 Coq_zh_Ehekatl/ 文件夹，玩家整个复制到游戏的 Mods 文件夹即可。

只在包里改的东西（仓库里的模组保持原样，方便以后合回原作者仓库）：
- manifest.json 的 Title、Description：标明是 Diaspora 适配版，反馈地址指向本 fork
- preview.png：换成 tools/release/preview-diaspora.png
不带 workshop.json（那是原作者工坊条目的 ID）。模组 ID 不变，与工坊版相同，README 里要求先停用工坊版。
"""
import json
import shutil
import sys
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MOD = ROOT / "Mods" / "Coq_zh_Ehekatl"
HERE = Path(__file__).resolve().parent
DIST = ROOT / "dist"

TITLE = "卡德洞窟简体中文化（Diaspora 适配版）"
DESCRIPTION = ("适用 Caves of Qud 2.0.213（Steam diaspora 测试分支）。基于 Ehekatl 的卡德洞窟简体中文化移植，"
               "补译 213 新增文本和 Diaspora DLC 角色创建内容；测试中。请将语言改为中文并启用本模组，"
               "并停用创意工坊版。问题反馈：https://github.com/willxudallas/qud-zh-workshop/issues")


def main():
    manifest = json.loads((MOD / "manifest.json").read_text(encoding="utf-8"))
    version = manifest["Version"]
    with tempfile.TemporaryDirectory() as tmp:
        target = Path(tmp) / MOD.name
        shutil.copytree(MOD, target, ignore=shutil.ignore_patterns("workshop.json", "__pycache__"))
        manifest["Title"] = TITLE
        manifest["Description"] = DESCRIPTION
        (target / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        shutil.copy2(HERE / "preview-diaspora.png", target / "preview.png")
        DIST.mkdir(exist_ok=True)
        out = DIST / f"qud-zh-diaspora-{version}.zip"
        with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
            for f in sorted(target.rglob("*")):
                z.write(f, f.relative_to(tmp).as_posix())
    print(out, out.stat().st_size // 1024, "KB")


if __name__ == "__main__":
    sys.exit(main())
