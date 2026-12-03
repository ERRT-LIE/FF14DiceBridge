"""把仓库里的版本号字符串从 1.0.0.0 统一升到 1.1.0.0，保留原有编码（BOM 有无）。"""

import sys
from pathlib import Path

ROOT = Path(r"E:\TEXTS\deepseek-harness\default-workspace\FF14DiceBridge")

TARGETS = [
    "src/FF14DiceBridge.csproj",
    "FF14DiceBridge.json",
    "repo.json",
    "pack.ps1",
    "install.ps1",
    "make-release.ps1",
    "diagnose.ps1",
    "README.md",
    "docs/操作手册.md",
]

OLD = "1.0.0.0"
NEW = "1.1.0.0"


def read_text(path: Path):
    raw = path.read_bytes()
    has_bom = raw.startswith(b"\xef\xbb\xbf")
    return raw.decode("utf-8-sig"), has_bom


def write_text(path: Path, text: str, has_bom: bool):
    data = text.encode("utf-8")
    path.write_bytes((b"\xef\xbb\xbf" + data) if has_bom else data)


for rel in TARGETS:
    p = ROOT / rel
    if not p.exists():
        print(f"跳过（不存在）：{rel}")
        continue
    text, bom = read_text(p)
    count = text.count(OLD)
    if count == 0:
        print(f"无需修改：{rel}")
        continue
    write_text(p, text.replace(OLD, NEW), bom)
    print(f"已更新 {rel}：{count} 处，BOM={bom}")
