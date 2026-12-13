#!/usr/bin/env python3
"""Audit native-command implementation gaps in a focused SBIN2 script set.

Direct statistics count static CALL_NATIVE sites in every object of each named
SBN2.  The optional closure follows DISPATCH_TOKEN64 targets by entry selector,
then counts each additional reachable instruction site once.  It is therefore
a potential-path audit, not a dynamic playthrough count.
"""

from __future__ import annotations

import argparse
import csv
import html
import json
import struct
import sys
from collections import Counter, defaultdict, deque
from pathlib import Path
from typing import Iterable


TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))
import LovePlusScriptDisassembler as disassembler  # noqa: E402


# The focused opening demo already installs scene-local Android adapters for
# these commands.  They intentionally do not count as general runtime handlers:
# several are approximations or logging-only shims, and only exist while the
# opening scene is being assembled by LovePlusDemoBootstrap.
OPENING_ADAPTER_ASSESSMENT = {
    1: (
        "同步返回，不实际等待",
        "困难",
        "必须定义动作、淡入淡出、语音与 UI 的完成集合，并让 VM 挂起后可靠恢复。",
    ),
    66: (
        "已有 Unity 黑幕淡出协程",
        "中等",
        "还需确认 mode/层语义，并把淡出完成状态接入 cmdAllWait。",
    ),
    67: (
        "已有 Unity 黑幕淡入协程",
        "中等",
        "还需确认 mode/层语义，并把淡入完成状态接入 cmdAllWait。",
    ),
    33: (
        "开场中启用 characterRoot",
        "中等偏难",
        "当前开场可用，但 on 名称过于宽泛；升为通用 handler 前必须确认原机副作用。",
    ),
    34: (
        "开场中停用 characterRoot",
        "中等偏难",
        "当前开场可用，但不能仅凭名称断定它只负责隐藏人物。",
    ),
    69: (
        "仅隐藏 3D 人物并记录 selector",
        "中等偏难",
        "真正的 event sprite 资源解析、显示层、位置和生命周期仍未实现。",
    ),
    70: (
        "仅保持人物隐藏",
        "中等",
        "需要与 startEventSprite 成对清理真实 sprite，并确认是否还会恢复其他状态。",
    ),
    302: (
        "仅校验角色并写日志",
        "中等偏难",
        "需要还原 encounter log 的数据结构、去重规则和存档时机。",
    ),
    31: (
        "固定 0.45 秒横向相机偏移",
        "中等",
        "视觉近似已有；还需解析参数、原始曲线以及完成/打断语义。",
    ),
    128: (
        "按游戏日每 90 天返回 0..3",
        "容易",
        "纯状态查询已存在；剩余工作主要是用原机证据确认季节边界。",
    ),
    45: (
        "仅记录 equip 参数",
        "中等",
        "需要确定 MP3 装备槽、角色状态、对应资源及是否进入存档。",
    ),
    103: (
        "已写入并保存 room_style 0..2",
        "容易",
        "通用注册和测试很直接；仍应确认三个数值对应的房间含义。",
    ),
    102: (
        "已写入并保存 first_person_style 0..1",
        "容易",
        "状态与对话人称替换已接通；剩余是验证原始枚举含义。",
    ),
    30: (
        "固定 0.24 秒相机抖动",
        "中等偏难",
        "语料里存在多种参数个数，需要还原振幅、频率、时长和叠加规则。",
    ),
    292: (
        "已有三人中文选择 UI、挂起/恢复及 0-based 返回",
        "中等",
        "开场流程已能用；若追求原版一致，还需还原原 UI、音效和边界状态。",
    ),
}


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--script", action="append", required=True)
    parser.add_argument("--functions", type=Path)
    parser.add_argument("--implementation-coverage", type=Path, required=True)
    parser.add_argument("--json-output", type=Path, required=True)
    parser.add_argument("--tsv-output", type=Path, required=True)
    parser.add_argument("--html-output", type=Path, required=True)
    return parser.parse_args()


def load_status(path: Path) -> dict[int, dict]:
    document = json.loads(path.read_text(encoding="utf-8"))
    if document.get("schema") != "loveplus-sbin2-instruction-implementation-audit-v1":
        raise ValueError(f"unsupported implementation coverage: {path}")
    return {row["function_id"]: row for row in document["native_commands"]}


def script_path(root: Path, name: str) -> Path:
    normalized = name[:-6] if name.endswith(".sbin2") else name
    path = root / f"{normalized}.sbin2"
    if not path.is_file():
        raise FileNotFoundError(path)
    return path


def read_route_records(path: Path) -> list[tuple[int, int]]:
    data = path.read_bytes()
    if data[:4] != b"SBN2":
        raise disassembler.FormatError(f"not an SBN2 container: {path}")
    header = disassembler.xor_crypt(data, 8, 16)
    entry_count, object_count = struct.unpack_from(">2I", header, 8)
    if entry_count != object_count:
        raise disassembler.FormatError(f"entry/object count mismatch: {path}")
    end = 16 + entry_count * 16
    if end > len(data):
        raise disassembler.FormatError(f"truncated SBN2 records: {path}")
    return [
        struct.unpack_from(">2I", data, 16 + index * 16)
        for index in range(entry_count)
    ]


def build_route_index(root: Path) -> dict[tuple[int, int], tuple[Path, int]]:
    routes: dict[tuple[int, int], tuple[Path, int]] = {}
    for path in sorted(root.glob("*.sbin2")):
        if path.name.startswith("._"):
            continue
        for object_index, route in enumerate(read_route_records(path)):
            if route in routes:
                other, other_index = routes[route]
                raise disassembler.FormatError(
                    f"duplicate route {route}: {other}:{other_index}, {path}:{object_index}"
                )
            routes[route] = (path, object_index)
    return routes


def successors(block: dict) -> Iterable[str]:
    terminator = block["terminator"]
    operation = terminator["op"]
    if operation in {"jump", "fallthrough"}:
        yield terminator["target"]
    elif operation == "jump_if":
        yield terminator["target"]
        yield terminator["fallthrough"]


def reachable_operations(object_ir: dict, selector: int) -> list[dict]:
    entries = {entry["selector"]: entry["target"] for entry in object_ir["entry_points"]}
    if selector not in entries:
        raise disassembler.FormatError(
            f'object {object_ir["index"]} has no entry selector {selector}'
        )
    blocks = {block["label"]: block for block in object_ir["blocks"]}
    pending = [entries[selector]]
    seen = set()
    operations: list[dict] = []
    while pending:
        label = pending.pop()
        if label in seen:
            continue
        seen.add(label)
        block = blocks[label]
        operations.extend(block["operations"])
        pending.extend(successors(block))
    return operations


def operation_offset(operation: dict) -> int:
    offsets = operation.get("source_offsets") or []
    if not offsets:
        raise disassembler.FormatError(f'operation {operation.get("op")} has no source offset')
    return int(offsets[0])


def token_target(operation: dict) -> tuple[int, int, int]:
    return (
        int(operation["target_route_high"]),
        int(operation["target_route_low"]),
        int(operation["entry_selector"]),
    )


def call_site(
    scope: str,
    path: Path,
    object_index: int,
    offset: int,
    function_id: int,
    function_name: str,
) -> dict:
    return {
        "scope": scope,
        "script": path.stem,
        "object": object_index,
        "offset": offset,
        "offset_hex": f"0x{offset:x}",
        "function_id": function_id,
        "name": function_name,
    }


def build_report(args: argparse.Namespace) -> dict:
    root = args.root.resolve()
    registry_path = args.functions or root / "lp2_scriptsys_funclist.bin"
    registry = disassembler.FunctionRegistry.read(registry_path)
    implementation = load_status(args.implementation_coverage)
    direct_names = [name[:-6] if name.endswith(".sbin2") else name for name in args.script]
    direct_set = set(direct_names)
    containers: dict[str, disassembler.Sbn2File] = {}

    def load(path: Path) -> disassembler.Sbn2File:
        key = str(path.resolve())
        if key not in containers:
            containers[key] = disassembler.Sbn2File.read(path, registry)
        return containers[key]

    direct_sites: list[dict] = []
    direct_token_operations: list[tuple[Path, int, dict]] = []
    opcode_counts = Counter()
    file_stats = {}
    for name in direct_names:
        path = script_path(root, name)
        container = load(path)
        file_sites = []
        file_opcodes = Counter()
        for sob2 in container.objects:
            for instruction in sob2.instructions:
                opcode_key = (instruction.opcode, instruction.mnemonic)
                opcode_counts[opcode_key] += 1
                file_opcodes[opcode_key] += 1
            object_ir = disassembler.build_scenario_object_ir(sob2)
            for block in object_ir["blocks"]:
                for operation in block["operations"]:
                    if operation["op"] == "call_native":
                        function_id = int(operation["function_id"])
                        site = call_site(
                            "direct", path, sob2.object_index,
                            operation_offset(operation), function_id,
                            registry.by_id[function_id].name,
                        )
                        direct_sites.append(site)
                        file_sites.append(site)
                    elif operation["op"] == "dispatch_token64":
                        direct_token_operations.append((path, sob2.object_index, operation))
        missing = [
            site for site in file_sites
            if implementation[site["function_id"]]["status"] == "unimplemented"
        ]
        file_stats[name] = {
            "objects": len(container.objects),
            "instructions": sum(file_opcodes.values()),
            "vm_opcodes_used": len(file_opcodes),
            "native_call_sites": len(file_sites),
            "native_commands_used": len({site["function_id"] for site in file_sites}),
            "unimplemented_call_sites": len(missing),
            "unimplemented_commands": len({site["function_id"] for site in missing}),
        }

    route_index = build_route_index(root)
    pending = deque()
    token_edges = []
    for source_path, source_object, operation in direct_token_operations:
        high, low, selector = token_target(operation)
        target_path, target_object = route_index[(high, low)]
        token_edges.append(
            {
                "source_script": source_path.stem,
                "source_object": source_object,
                "source_offset_hex": f'0x{operation_offset(operation):x}',
                "target_script": target_path.stem,
                "target_object": target_object,
                "entry_selector": selector,
            }
        )
        if target_path.stem not in direct_set:
            pending.append((target_path, target_object, selector))

    indirect_sites_by_key: dict[tuple[str, int, int, int], dict] = {}
    visited_targets = set()
    indirect_targets = []
    while pending:
        target_path, object_index, selector = pending.popleft()
        state = (str(target_path.resolve()), object_index, selector)
        if state in visited_targets:
            continue
        visited_targets.add(state)
        indirect_targets.append(
            {"script": target_path.stem, "object": object_index, "entry_selector": selector}
        )
        container = load(target_path)
        sob2 = container.objects[object_index]
        object_ir = disassembler.build_scenario_object_ir(sob2)
        for operation in reachable_operations(object_ir, selector):
            if operation["op"] == "call_native":
                function_id = int(operation["function_id"])
                offset = operation_offset(operation)
                key = (target_path.stem, object_index, offset, function_id)
                indirect_sites_by_key[key] = call_site(
                    "indirect", target_path, object_index, offset, function_id,
                    registry.by_id[function_id].name,
                )
            elif operation["op"] == "dispatch_token64":
                high, low, nested_selector = token_target(operation)
                nested_path, nested_object = route_index[(high, low)]
                if nested_path.stem not in direct_set:
                    pending.append((nested_path, nested_object, nested_selector))

    indirect_sites = list(indirect_sites_by_key.values())

    def ranked(sites: list[dict]) -> list[dict]:
        grouped: dict[int, list[dict]] = defaultdict(list)
        for site in sites:
            grouped[site["function_id"]].append(site)
        rows = []
        for function_id, command_sites in grouped.items():
            coverage = implementation[function_id]
            rows.append(
                {
                    "function_id": function_id,
                    "name": command_sites[0]["name"],
                    "calls": len(command_sites),
                    "status": coverage["status"],
                    "handler_line": coverage["handler_line"],
                    "sites": sorted(
                        command_sites,
                        key=lambda site: (site["script"], site["object"], site["offset"]),
                    ),
                }
            )
        return sorted(rows, key=lambda row: (-row["calls"], row["function_id"]))

    direct_commands = ranked(direct_sites)
    indirect_commands = ranked(indirect_sites)
    missing_direct = [row for row in direct_commands if row["status"] == "unimplemented"]
    missing_indirect = [row for row in indirect_commands if row["status"] == "unimplemented"]
    return {
        "schema": "loveplus-focused-script-implementation-audit-v1",
        "scope": {
            "bank": root.name,
            "scripts": direct_names,
            "counting": "static call sites across all direct objects; indirect closure sites deduplicated",
        },
        "summary": {
            "direct_instructions": sum(item["instructions"] for item in file_stats.values()),
            "direct_vm_opcodes_used": len(opcode_counts),
            "direct_native_call_sites": len(direct_sites),
            "direct_native_commands_used": len(direct_commands),
            "direct_unimplemented_call_sites": sum(row["calls"] for row in missing_direct),
            "direct_unimplemented_commands": len(missing_direct),
            "direct_implemented_call_sites": sum(
                row["calls"] for row in direct_commands if row["status"] == "implemented"
            ),
            "indirect_targets": len(indirect_targets),
            "indirect_native_call_sites": len(indirect_sites),
            "indirect_unimplemented_call_sites": sum(row["calls"] for row in missing_indirect),
            "indirect_unimplemented_commands": len(missing_indirect),
        },
        "files": file_stats,
        "opcode_counts": [
            {"opcode": f"0x{opcode:02x}", "name": name, "calls": calls, "status": "implemented"}
            for (opcode, name), calls in opcode_counts.most_common()
        ],
        "direct_commands": direct_commands,
        "indirect_commands": indirect_commands,
        "token_edges": token_edges,
        "indirect_targets": indirect_targets,
    }


def write_json(report: dict, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def compact_sites(sites: list[dict]) -> str:
    grouped: dict[tuple[str, int], list[str]] = defaultdict(list)
    for site in sites:
        grouped[(site["script"], site["object"])].append(site["offset_hex"])
    return "; ".join(
        f"{script}.object[{object_index}]:{','.join(offsets)}"
        for (script, object_index), offsets in sorted(grouped.items())
    )


def write_tsv(report: dict, path: Path) -> None:
    direct = {
        row["function_id"]: row for row in report["direct_commands"]
        if row["status"] == "unimplemented"
    }
    indirect = {
        row["function_id"]: row for row in report["indirect_commands"]
        if row["status"] == "unimplemented"
    }
    ids = sorted(set(direct) | set(indirect), key=lambda fid: (-(direct.get(fid, {}).get("calls", 0)), fid))
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream, delimiter="\t", lineterminator="\n")
        writer.writerow(
            ["rank", "function_id", "name", "direct_calls", "indirect_calls", "direct_sites", "indirect_sites"]
        )
        for rank, function_id in enumerate(ids, 1):
            drow = direct.get(function_id)
            irow = indirect.get(function_id)
            row = drow or irow
            writer.writerow(
                [
                    rank, function_id, row["name"], drow["calls"] if drow else 0,
                    irow["calls"] if irow else 0,
                    compact_sites(drow["sites"]) if drow else "",
                    compact_sites(irow["sites"]) if irow else "",
                ]
            )


def command_rows(report: dict) -> str:
    rows = [row for row in report["direct_commands"] if row["status"] == "unimplemented"]
    rendered = []
    for rank, row in enumerate(rows, 1):
        per_file = Counter(site["script"] for site in row["sites"])
        distribution = " · ".join(f"{name}: {count}" for name, count in per_file.items())
        rendered.append(
            "<tr><td>{rank}</td><td class='num'>{calls}</td><td><code>{fid}</code></td>"
            "<td><code>{name}</code></td><td>{dist}</td><td><details><summary>对象与偏移</summary>"
            "<code>{sites}</code></details></td></tr>".format(
                rank=rank, calls=row["calls"], fid=row["function_id"],
                name=html.escape(row["name"]), dist=html.escape(distribution),
                sites=html.escape(compact_sites(row["sites"])),
            )
        )
    return "\n".join(rendered)


def file_cards(report: dict) -> str:
    return "\n".join(
        "<article><h3>{name}.sbin2</h3><b>{missing} / {calls}</b>"
        "<p>未实现调用点 · {commands} 种命令<br>{objects} 个 object · {instructions:,} 条指令</p></article>".format(
            name=html.escape(name), missing=item["unimplemented_call_sites"],
            calls=item["native_call_sites"], commands=item["unimplemented_commands"],
            objects=item["objects"], instructions=item["instructions"],
        )
        for name, item in report["files"].items()
    )


def indirect_rows(report: dict) -> str:
    rows = [row for row in report["indirect_commands"] if row["status"] == "unimplemented"]
    if not rows:
        return "<tr><td colspan='4'>没有新增未实现调用点。</td></tr>"
    return "\n".join(
        "<tr><td class='num'>{calls}</td><td><code>{fid}</code></td><td><code>{name}</code></td>"
        "<td><code>{sites}</code></td></tr>".format(
            calls=row["calls"], fid=row["function_id"], name=html.escape(row["name"]),
            sites=html.escape(compact_sites(row["sites"])),
        )
        for row in rows
    )


def adapter_assessment_rows(report: dict) -> str:
    rows = [row for row in report["direct_commands"] if row["status"] == "unimplemented"]
    rendered = []
    for row in rows:
        current, difficulty, remaining = OPENING_ADAPTER_ASSESSMENT[row["function_id"]]
        difficulty_class = {
            "容易": "easy",
            "中等": "medium",
            "中等偏难": "medium-hard",
            "困难": "hard",
        }[difficulty]
        rendered.append(
            "<tr><td><code>{fid}</code></td><td><code>{name}</code></td>"
            "<td>{current}</td><td><span class='badge {klass}'>{difficulty}</span></td>"
            "<td>{remaining}</td></tr>".format(
                fid=row["function_id"],
                name=html.escape(row["name"]),
                current=html.escape(current),
                klass=difficulty_class,
                difficulty=html.escape(difficulty),
                remaining=html.escape(remaining),
            )
        )
    return "\n".join(rendered)


def write_html(report: dict, path: Path) -> None:
    summary = report["summary"]
    template = r'''<!doctype html><html lang="zh-CN"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>LovePlus+ · p000 / t000 / k000 / a000 实现缺口</title>
<style>
:root{--bg:#081018;--panel:#101c28;--line:#26384a;--text:#e8f1f7;--muted:#9bb0bf;--cyan:#62d5ff;--mint:#6ee7b7;--pink:#fb7185;--amber:#fbbf24}*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:15px/1.65 ui-sans-serif,-apple-system,"Segoe UI",sans-serif}main{width:min(1240px,calc(100% - 32px));margin:32px auto 72px}.hero,.callout,.tablebox,.cards article{background:var(--panel);border:1px solid var(--line);border-radius:20px}.hero{padding:clamp(24px,5vw,52px)}h1{font-size:clamp(30px,5vw,56px);line-height:1.08;margin:10px 0}h2{margin:42px 0 12px}.lead{font-size:18px;color:#bfd0db;max-width:900px}.eyebrow,code{color:var(--cyan)}.summary{display:grid;grid-template-columns:repeat(4,1fr);gap:12px;margin-top:24px}.summary div{padding:16px;border-radius:15px;background:#0c1721}.summary b{display:block;font-size:28px;color:var(--mint)}.cards{display:grid;grid-template-columns:repeat(4,1fr);gap:12px}.cards article{padding:18px}.cards b{font-size:27px;color:var(--pink)}.cards p,.muted{color:var(--muted)}.callout{padding:18px 22px;border-left:4px solid var(--amber)}.tablebox{overflow:auto}table{width:100%;border-collapse:collapse;min-width:900px}th,td{padding:11px 12px;border-bottom:1px solid #203242;text-align:left;vertical-align:top}th{background:#172534}.num{text-align:right;font-variant-numeric:tabular-nums}details code{display:block;white-space:normal;margin-top:8px}.badge{display:inline-block;padding:2px 9px;border-radius:999px;font-weight:700;white-space:nowrap}.easy{color:#052e22;background:#6ee7b7}.medium{color:#332006;background:#fbbf24}.medium-hard{color:#3f171d;background:#fb7185}.hard{color:#fff;background:#be123c}footer{margin-top:32px;color:var(--muted)}@media(max-width:850px){.summary,.cards{grid-template-columns:1fr 1fr}}@media(max-width:520px){.summary,.cards{grid-template-columns:1fr}}
</style></head><body><main>
<section class="hero"><div class="eyebrow">LovePlus+ · bank 2 = script · focused audit</div>
<h1>开场四个 SBIN2，还有哪些命令没实现？</h1>
<p class="lead">35 种 VM opcode 没有缺口；真正阻塞执行的是 <code>CALL_NATIVE</code> 后面的游戏命令。以下统计覆盖四个文件的所有 object 和所有静态分支，因此是“可能遇到的调用点”，不是一次固定选择下的动态次数。</p>
<div class="summary"><div><b>__INSTRUCTIONS__</b>四文件 VM 指令</div><div><b>__CALLS__</b>CALL_NATIVE 调用点</div><div><b>__MISSING__</b>未实现调用点</div><div><b>__COMMANDS__</b>未实现命令种类</div></div></section>
<h2>逐文件结果</h2><div class="cards">__FILE_CARDS__</div>
<h2>15 种直接缺口，按调用点排序</h2>
<div class="tablebox"><table><thead><tr><th>排行</th><th>调用点</th><th>ID</th><th>命令</th><th>文件分布</th><th>精确位置</th></tr></thead><tbody>__COMMAND_ROWS__</tbody></table></div>
<h2>这些命令容易实现吗？</h2>
<div class="callout"><strong>先区分两层：</strong>上表的“未实现”专指 <code>LovePlusNativeCommands.CreateDefault</code> 没有通用正式 handler；开场 Demo 启动器实际上已经注册了 15 条场景局部适配。它们足以让当前演示继续执行，但其中有同步 no-op、日志占位和视觉近似，不能据此宣称与原游戏等价。</div>
<div class="tablebox"><table><thead><tr><th>ID</th><th>命令</th><th>当前开场 Demo 已有</th><th>可靠实现难度</th><th>还缺什么</th></tr></thead><tbody>__ASSESSMENT_ROWS__</tbody></table></div>
<h2>间接调用闭包</h2>
<div class="callout"><code>p000</code> 会进入 <code>t000/k000/a000</code> 和 <code>p900.object[0]/selector 1</code>；<code>t000</code> 还会进入 <code>p800.object[0]</code>。按入口选择器做静态可达分析后，只有 <code>p800.object[0]</code> 新增原生命令调用点，<code>p900 selector 1</code> 只有 SceneData dispatch 和 return。</div>
<div class="tablebox"><table><thead><tr><th>新增调用点</th><th>ID</th><th>命令</th><th>位置</th></tr></thead><tbody>__INDIRECT_ROWS__</tbody></table></div>
<h2>实现边界</h2><div class="callout"><strong><code>cmdAllWait</code> 不是普通延时。</strong> 烟雾测试里曾用同步 stub 让代表场景通行，但默认生产注册表没有 handler。若直接把它当 no-op，会让淡入淡出、动画、声音或 UI 尚未完成时脚本继续执行。</div>
<footer>直接范围：<code>script/p000.sbin2</code>、<code>t000.sbin2</code>、<code>k000.sbin2</code>、<code>a000.sbin2</code>。实现状态只承认 <code>LovePlusNativeCommands.CreateDefault</code> 的正式 handler；Schema、测试 stub 和开发 no-op 不算。</footer>
</main></body></html>'''
    rendered = (
        template.replace("__INSTRUCTIONS__", f'{summary["direct_instructions"]:,}')
        .replace("__CALLS__", f'{summary["direct_native_call_sites"]:,}')
        .replace("__MISSING__", f'{summary["direct_unimplemented_call_sites"]:,}')
        .replace("__COMMANDS__", f'{summary["direct_unimplemented_commands"]:,}')
        .replace("__FILE_CARDS__", file_cards(report))
        .replace("__COMMAND_ROWS__", command_rows(report))
        .replace("__ASSESSMENT_ROWS__", adapter_assessment_rows(report))
        .replace("__INDIRECT_ROWS__", indirect_rows(report))
    )
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(rendered, encoding="utf-8")


def main() -> None:
    args = parse_args()
    report = build_report(args)
    write_json(report, args.json_output)
    write_tsv(report, args.tsv_output)
    write_html(report, args.html_output)
    summary = report["summary"]
    print(
        f'audited {summary["direct_native_call_sites"]} direct native call sites; '
        f'{summary["direct_unimplemented_call_sites"]} sites / '
        f'{summary["direct_unimplemented_commands"]} commands are unimplemented'
    )


if __name__ == "__main__":
    main()
