"""Group remaining archive methods by their changed output calls without running the game."""

import argparse
from collections import Counter, defaultdict
import csv
from hashlib import sha256
import json
from pathlib import Path


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def batch_for(method, added, removed, fixed):
    caller = method["原版方法"]
    if any(call.startswith(("QudL10nDie", "QudL10nTakeDamage", "QudL10nDamage")) for call in added):
        return "伤害与死亡"
    if "AddAccomplishment" in added | removed or any("Journal" in call for call in added):
        return "纪事与历史"
    if "GetDisplayName" in caller or "GetDescription" in caller or any("RightPanelName" in call for call in added):
        return "名称与描述"
    if fixed:
        return "有固定查表坐标"
    if {"DidX", "DidXToY", "EmitMessage", "AddPlayerMessage"} & (added | removed):
        return "右侧日志组句"
    if {"_T", "_S", "TryRightPanel", "SetArgument"} & added:
        return "新增模板查表"
    if any("QudL10n" in call for call in added):
        return "归档自定义显示函数"
    return "需对照方法体"


def assign_pending(path, methods, reservations, rebalance=False):
    owners = ("主 Agent", "子 Agent 1", "子 Agent 2")
    previous = {row["原版方法令牌"]: (row["负责人"], row["状态"])
                for row in rows(path)} if path.exists() else {}
    tokens = {row["原版方法令牌"] for row in methods}
    assignments = {token: value for token, value in previous.items() if token in tokens}
    for reservation in reservations:
        owner, separator, reserved = reservation.partition("=")
        if not separator or owner not in owners or not reserved:
            raise ValueError(f"Invalid owner reservation: {reservation}")
        for token in reserved.split(","):
            if token not in tokens or (token in assignments and assignments[token][0] != owner):
                raise ValueError(f"Method is unavailable for reservation: {token}")
            assignments[token] = owner, "核对中"
    if any(owner not in owners for owner, _ in assignments.values()):
        raise ValueError("Previous assignments contain an unknown owner.")
    if rebalance:
        assignments = {token: value for token, value in assignments.items() if value[1] != "排队"}

    counts = Counter(owner for owner, _ in assignments.values())
    for method in methods:
        token = method["原版方法令牌"]
        if token not in assignments:
            owner = min(owners, key=lambda name: counts[name])
            counts[owner] += 1
            assignments[token] = owner, "排队"

    fields = ("原版方法令牌", "负责人", "状态", "核对顺序", "原版方法", "待核对 LOC", "候选待核对 LOC")
    with path.open("w", encoding="utf-8-sig", newline="") as stream:
        output = csv.DictWriter(stream, fieldnames=fields, extrasaction="ignore")
        output.writeheader()
        for method in methods:
            owner, state = assignments[method["原版方法令牌"]]
            output.writerow({**method, "负责人": owner, "状态": state})
    print("当前分工 " + "，".join(f"{owner} {counts[owner]} 个" for owner in owners))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("methods", type=Path)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("--group", help="Show only this group.")
    parser.add_argument("--limit", type=int, default=4, help="Rows to show per group.")
    parser.add_argument("--assign", type=Path, help="Save evenly assigned methods with stable ownership.")
    parser.add_argument("--reserve", action="append", default=[], help="Record in-progress methods as OWNER=TOKEN,TOKEN.")
    parser.add_argument("--rebalance", action="store_true", help="Evenly redistribute queued methods while retaining all in-progress reservations.")
    args = parser.parse_args()
    if (args.reserve or args.rebalance) and args.assign is None:
        parser.error("--reserve and --rebalance require --assign.")

    operands = args.inventory / "方法IL调用与文本差异.csv"
    insertions = args.inventory / "归档固定查表原始调用.csv"
    manifest = json.loads((args.inventory / "inventory.json").read_text(encoding="utf-8-sig"))
    for path, key in ((operands, "method_operands_sha256"), (insertions, "literal_insertions_sha256")):
        if sha256(path.read_bytes()).hexdigest() != manifest[key]:
            raise ValueError(f"Archive inventory check failed: {path}")

    queued = args.methods.with_name("Harmony待统一验证.csv")
    staged = {row["原版方法令牌"] for row in rows(queued)} if queued.exists() else set()
    fixed = {row["stock_token"] for row in rows(insertions)}
    added = defaultdict(set)
    removed = defaultdict(set)
    for row in rows(operands):
        if row["kind"] != "call":
            continue
        token = row["stock_token"]
        change = int(row["archive_count"]) - int(row["stock_count"])
        call = row["first"].split("::", 1)[-1].split("(", 1)[0]
        if change > 0:
            added[token].add(call)
        if change < 0:
            removed[token].add(call)

    groups = defaultdict(list)
    waiting = 0
    remaining = []
    for method in rows(args.methods):
        token = method["原版方法令牌"]
        if method["核对顺序"].startswith("4 "):
            continue
        if token in staged:
            waiting += 1
            continue
        remaining.append(method)
        groups[batch_for(method, added[token], removed[token], token in fixed)].append(method)

    print(f"候选待最终验证 {waiting} 个方法，尚待静态审查 {sum(map(len, groups.values()))} 个方法。")
    if args.assign is not None:
        assign_pending(args.assign, remaining, args.reserve, args.rebalance)
    for group, methods in sorted(groups.items(), key=lambda pair: -len(pair[1])):
        if args.group and args.group != group:
            continue
        methods.sort(key=lambda method: (not bool(method["待核对 LOC"]), not bool(method["中文挂钩线索"])))
        print(f"\n{group}　{len(methods)} 个")
        for method in methods[:args.limit]:
            token = method["原版方法令牌"]
            signature = method["原版方法"].partition("(")[0].split()[-1]
            calls = sorted(added[token], key=lambda call: (not ("QudL10n" in call or "RightPanel" in call), call))
            remainder = f" 等 {len(calls)} 处调用" if len(calls) > 6 else ""
            print(f"  {token} {signature}  {' / '.join(calls[:6])}{remainder}")


if __name__ == "__main__":
    main()
