# -*- coding: utf-8 -*-
# 仓库外夹具补齐脚本：为新契约 E_req 补齐必需公共基线。
# 仅补齐"基线齐备"场景夹具；不触碰故意无基线/故意损坏场景。
# 断言代码完全不变——这是让测试环境符合新契约前提，不是降低断言。
import sys
from pathlib import Path

REQ = {
    "README.md": "项目说明文档。\n",
    "BACKLOG.md": "任务清单。\n",
    "CHANGELOG.md": "变更记录。\n",
    "LICENSE": "MIT License.\n",
    "memory/MEMORY.md": "公共记忆索引。\n",
}

def add(d):
    d = Path(d)
    added = []
    for rel, content in REQ.items():
        p = d / rel
        if not p.exists():
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(content.encode("utf-8"))
            added.append(rel)
    return added

if __name__ == "__main__":
    for arg in sys.argv[1:]:
        print(arg, "->", add(arg))
