#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Unity 工程合并对比工具

用法：
    python3 merge_helper.py <主工程路径> <组员工程路径> [-o 报告.md]

示例：
    python3 merge_helper.py ~/Desktop/主工程 ~/Desktop/B的工程

输出：
    1. 只在组员工程里的文件  → 可直接复制（连同 .meta）
    2. 两边都有但内容不同    → 冲突，按类型处理
    3. 只在主工程里的文件    → 保留

说明：
    - 只扫描 Assets 目录，自动跳过 Library/Temp/Builds/obj
    - .meta 文件参与对比，GUID 决定资源引用，不能丢
"""

import hashlib
import os
import sys

SKIP_DIRS = {"Library", "Temp", "Builds", "obj", "Logs", "UserSettings", ".git"}


def file_hash(path):
    h = hashlib.md5()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def scan(root):
    assets = os.path.join(root, "Assets")
    if not os.path.isdir(assets):
        sys.exit(f"[错误] 找不到 Assets 目录：{assets}")
    result = {}
    for dirpath, dirnames, filenames in os.walk(assets):
        dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
        for name in filenames:
            if name in (".DS_Store",):
                continue
            full = os.path.join(dirpath, name)
            rel = os.path.relpath(full, assets)
            try:
                result[rel] = file_hash(full)
            except OSError:
                pass
    return result


def classify(rel):
    ext = os.path.splitext(rel)[1].lower()
    if ext == ".cs":
        return "手工合并（保留双方逻辑）"
    if ext in (".unity", ".prefab", ".asset", ".mat", ".controller", ".anim"):
        return "⚠ 不要手工解，取所有者版本，另一方重做"
    if ext == ".meta":
        return "取一方，但要确认 GUID 未变（否则引用断裂）"
    if ext in (".png", ".jpg", ".psd", ".tga", ".wav", ".mp3", ".ogg"):
        return "直接取新版本（注意 .meta 一起）"
    return "人工确认"


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("-")]
    out_path = None
    if "-o" in sys.argv:
        out_path = sys.argv[sys.argv.index("-o") + 1]

    if len(args) < 2:
        print(__doc__)
        sys.exit(1)

    main_root, other_root = args[0], args[1]
    print(f"主工程: {main_root}")
    print(f"组员:   {other_root}\n")

    main_files = scan(main_root)
    other_files = scan(other_root)

    only_other = sorted(set(other_files) - set(main_files))
    only_main = sorted(set(main_files) - set(other_files))
    both = sorted(set(main_files) & set(other_files))
    differ = [f for f in both if main_files[f] != other_files[f]]

    lines = []
    lines.append("# Unity 工程合并报告\n")
    lines.append(f"- 主工程：`{os.path.abspath(main_root)}`")
    lines.append(f"- 组员：`{os.path.abspath(other_root)}`")
    lines.append(f"- 主工程文件数：{len(main_files)}")
    lines.append(f"- 组员文件数：{len(other_files)}\n")

    lines.append(f"## 一、新增（组员有、主工程没有）：{len(only_other)} 个\n")
    lines.append("> 处理：连同同名 `.meta` 一起复制到主工程对应位置。\n")
    for f in only_other:
        lines.append(f"- `{f}`")
    if not only_other:
        lines.append("（无）")

    lines.append(f"\n## 二、冲突（两边都有但内容不同）：{len(differ)} 个\n")
    lines.append("> 处理：按类型分别对待，见每条建议。\n")
    for f in differ:
        lines.append(f"- `{f}` → {classify(f)}")
    if not differ:
        lines.append("（无）")

    lines.append(f"\n## 三、完全相同的文件：{len(both) - len(differ)} 个（无需处理）\n")

    lines.append(f"\n## 四、主工程独有：{len(only_main)} 个（保留）\n")
    for f in only_main[:20]:
        lines.append(f"- `{f}`")
    if len(only_main) > 20:
        lines.append(f"- …… 其余 {len(only_main) - 20} 个")
    if not only_main:
        lines.append("（无）")

    lines.append("\n---\n")
    lines.append("## 合并顺序建议\n")
    lines.append("1. 先复制「新增」文件（含 .meta）")
    lines.append("2. 再处理「冲突」里的 .cs（手工合并）")
    lines.append("3. 场景/.prefab 冲突 → 由该资源所有者决定版本，另一方重做")
    lines.append("4. 打开 Unity，看 Console 是否有引用丢失（粉色材质/空引用）")
    lines.append("5. 跑一次出包验证：纸灵 → 构建 → 构建 macOS 版")

    report = "\n".join(lines)
    print(report)

    if out_path:
        with open(out_path, "w", encoding="utf-8") as f:
            f.write(report)
        print(f"\n[已保存] {out_path}")


if __name__ == "__main__":
    main()
