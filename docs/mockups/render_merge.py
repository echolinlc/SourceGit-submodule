"""Render the 'merge source browsing into the repository-management page' comparison."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import (new, rrect, txt, tw, chip, get, btn, F,
                    INK, INK2, INK3, BORDER, BORDER2, PANEL,
                    ACCENT, ACCENT_L, GREEN, GREEN_L, AMBER, AMBER_L,
                    RED, RED_L, CARD, TITLEBG, BG)
from PIL import Image

OUT = os.path.dirname(os.path.abspath(__file__))


def folder_icon(d, x, y):
    d.rectangle((x, y + 2, x + 6, y + 7), fill="#E8B84B")
    d.rectangle((x, y + 4, x + 14, y + 13), fill="#F0C75E")


def repo_icon(d, x, y, col=INK2):
    d.rectangle((x, y + 2, x + 13, y + 14), outline=col, width=1)
    for i, w in enumerate((7, 7, 4)):
        d.line((x + 3, y + 6 + i * 3, x + 3 + w, y + 6 + i * 3), fill=col, width=1)


def cloud_icon(d, x, y, col=INK2):
    d.ellipse((x + 1, y + 5, x + 8, y + 12), outline=col, width=1)
    d.ellipse((x + 6, y + 2, x + 14, y + 12), outline=col, width=1)
    d.ellipse((x + 11, y + 6, x + 17, y + 12), outline=col, width=1)


def tbtn(d, x, y, label, w=None, h=24, primary=False, small=True):
    font = F["xs"] if small else F["sm"]
    w = w or (tw(d, label, font) + 16)
    rrect(d, (x, y, x + w, y + h), r=5, fill=ACCENT if primary else "#FFFFFF",
          outline=ACCENT if primary else BORDER)
    txt(d, (x + w / 2, y + h / 2), label, font, "#FFFFFF" if primary else INK, anchor="mm")
    return x + w


def tabbar_small(d, x, y, w, tabs):
    rrect(d, (x, y, x + w, y + 30), r=7, fill="#E3E7EC")
    cx = x + 6
    for label, icon, active in tabs:
        wd = tw(d, label, F["sm"]) + (30 if icon else 20)
        rrect(d, (cx, y + 4, cx + wd, y + 26), r=5,
              fill="#FFFFFF" if active else "#DFE3E9", outline=BORDER if active else None)
        ix = cx + 8
        if icon == "folder":
            folder_icon(d, ix, y + 10); ix += 18
        elif icon == "repo":
            repo_icon(d, ix, y + 9); ix += 18
        elif icon == "cloud":
            cloud_icon(d, ix, y + 10); ix += 20
        txt(d, (ix, y + 15), label, F["sm"], ACCENT if active else INK2, anchor="lm")
        cx += wd + 5


def tree_row(d, x0, y, width, depth, kind, name, branch=None, badge=None, selected=False):
    cx = x0 + depth * 16
    if selected:
        rrect(d, (cx - 6, y, x0 + width, y + 24), r=4, fill=ACCENT_L, outline=ACCENT)
    if kind in ("folder", "expanded"):
        d.polygon([(cx, y + 8), (cx + 7, y + 8), (cx + 3.5, y + 13 if kind == "expanded" else y + 3)], fill=INK2)
    cx += 14
    if kind in ("folder", "expanded"):
        folder_icon(d, cx, y + 4)
    elif kind == "repo":
        repo_icon(d, cx, y + 4)
    elif kind == "cloud":
        cloud_icon(d, cx, y + 5)
    cx += 22
    txt(d, (cx, y + 12), name, F["uib"], INK if kind != "group" else INK2, anchor="lm")
    cx += tw(d, name, F["uib"]) + 12
    if branch:
        txt(d, (cx, y + 12), branch, F["mono"], INK2, anchor="lm")
        cx += 56
    if badge:
        chip(d, cx, y + 4, badge[0], badge[1], badge[2])
    return y + 26


def panel(d, x, y, w, h, title, subtitle, color):
    rrect(d, (x, y, x + w, y + h), r=10, fill=CARD, outline=color)
    rrect(d, (x, y, x + w, y + 32), r=10, fill=color)
    d.rectangle((x, y + 22, x + w, y + 32), fill=color)
    txt(d, (x + 14, y + 16), title, F["uib"], "#FFFFFF", anchor="lm")
    txt(d, (x + 14, y + 46), subtitle, F["xs"], INK3)


def main():
    w, h = 1240, 700
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "能不能融合 —— 仓库管理页本身就支持文件夹嵌套", F["uib"], "#FFFFFF")

    pw = (w - 60) // 2
    ly, ry = 54, 54
    ph = 400

    # ---------------- left: merged into the repository-management page
    panel(d, 20, ly, pw, ph, "方案 A：融合（仓库管理页内联文件夹嵌套）",
          "一个页面搞定，来源就像分组一样就地展开", ACCENT)
    tabbar_small(d, 32, ly + 88, pw - 24,
                 [("仓库管理", None, True), ("parent-a", "repo", False)])
    tx = 36
    tx = tbtn(d, tx, ly + 126, "＋ 添加来源 ▾", primary=True) + 6
    tx = tbtn(d, tx, ly + 126, "批量操作 (2)", 92) + 6
    tbtn(d, tx, ly + 126, "全部展开", 66)

    ty = ly + 158
    ty = tree_row(d, 36, ty, pw - 40, 0, "folder", "我的分组（原有）")
    ty = tree_row(d, 36, ty, pw - 40, 1, "repo", "ISA-367GAA", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, 36, ty, pw - 40, 1, "repo", "SoftPlat-prebuilt", "main", ("✓ 本地", GREEN, GREEN_L))
    ty += 4
    d.line((36, ty - 6, 36 + pw - 40, ty - 6), fill=BORDER2)
    ty = tree_row(d, 36, ty, pw - 40, 0, "expanded", "repos  (本地文件夹来源)")
    ty = tree_row(d, 36, ty, pw - 40, 1, "expanded", "sub")
    ty = tree_row(d, 36, ty, pw - 40, 2, "repo", "child-b", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, 36, ty, pw - 40, 2, "repo", "child-c", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, 36, ty, pw - 40, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    ty = tree_row(d, 36, ty, pw - 40, 1, "repo", "parent-b", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    ty += 4
    d.line((36, ty - 6, 36 + pw - 40, ty - 6), fill=BORDER2)
    ty = tree_row(d, 36, ty, pw - 40, 0, "expanded", "submodule-demo-project  (远程来源)")
    ty = tree_row(d, 36, ty, pw - 40, 1, "repo", "child-lib", "main", ("○ 未克隆", AMBER, AMBER_L))
    ty = tree_row(d, 36, ty, pw - 40, 1, "repo", "parent-a", "main", ("○ 未克隆", AMBER, AMBER_L))

    txt(d, (36, ly + ph - 34), "优点：一处搞定；缺点：来源与分组同处一棵树，大文件夹会把页面撑很长",
        F["xs"], RED)

    # ---------------- right: reusable tree control, rooted differently
    panel(d, 30 + pw, ry, pw, ph, "方案 B：同一个树控件，根不同",
          "仓库管理页 = 全部根；来源页标签 = 单个来源为根", GREEN)
    tabbar_small(d, 42 + pw, ry + 88, pw - 24,
                 [("仓库管理", None, False), ("repos", "folder", True), ("parent-a", "repo", False)])
    tx = 46 + pw
    tx = tbtn(d, tx, ry + 126, "↻ 重新扫描") + 6
    tx = tbtn(d, tx, ry + 126, "批量操作 (2)", 92, primary=True) + 6
    tbtn(d, tx, ry + 126, "折叠全部", 66)

    ty = ry + 158
    ty = tree_row(d, 46 + pw, ty, pw - 40, 0, "expanded", "repos")
    ty = tree_row(d, 46 + pw, ty, pw - 40, 1, "expanded", "sub")
    ty = tree_row(d, 46 + pw, ty, pw - 40, 2, "repo", "child-b", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, 46 + pw, ty, pw - 40, 2, "repo", "child-c", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, 46 + pw, ty, pw - 40, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    ty = tree_row(d, 46 + pw, ty, pw - 40, 1, "repo", "parent-b", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)

    ty += 18
    rrect(d, (46 + pw, ty, 46 + pw + pw - 40, ty + 92), r=8, fill=GREEN_L, outline=GREEN)
    txt(d, (58 + pw, ty + 12), "关键：两边用的是同一个控件", F["smb"], GREEN)
    for line in ("· 文件夹嵌套逻辑只写一次",
                 "· 仓库管理页把「分组 + 各来源」作为根列表传进去",
                 "· 来源页标签把「这一个来源」作为根传进去",
                 "· 额外成本只是标签页接线（很小）"):
        ty += 20
        txt(d, (60 + pw, ty + 8), line, F["xs"], INK2)

    # ---------------- bottom: comparison table
    y = 476
    rrect(d, (20, y, w - 20, h - 16), r=10, fill=CARD, outline=BORDER)
    txt(d, (36, y + 14), "三种做法对比", F["h2"], INK)

    cols = ["", "融合（A）", "独立来源页", "A + 都能开标签（推荐）"]
    rows = [
        ("工作量", "小（大部分已实现）", "大（新页面类型）", "小 + 一点接线"),
        ("同一棵树控件复用", "—", "—", "是"),
        ("多个文件夹并存", "同一棵树里，较长", "各自一个标签", "两者都有"),
        ("大文件夹（数百仓库）", "页面被撑长", "互不影响", "默认标签，不挤管理页"),
        ("与分组/书签概念", "混在一棵树", "清晰分离", "分离，但可就地看"),
        ("满足你之前要的「开 tab」", "✗", "✓", "✓"),
    ]

    cx0 = 36
    widths = [230, 300, 240, 320]
    ty = y + 46
    for i, c in enumerate(cols):
        x = cx0 + sum(widths[:i])
        if i == 3:
            rrect(d, (x - 6, ty - 6, x + widths[i] - 6, y + 46 + 20 * len(rows) + 4), r=6, fill=GREEN_L)
        txt(d, (x, ty), c, F["smb"], GREEN if i == 3 else INK2)
    ty += 24
    for r in rows:
        for i, cell in enumerate(r):
            x = cx0 + sum(widths[:i])
            f = F["xs"] if i > 0 else F["smb"]
            col = INK if i == 0 else (INK if i == 3 else INK2)
            txt(d, (x, ty), cell, f, col)
        ty += 20

    im.save(os.path.join(OUT, "m1-merge-options.png"))
    return "m1-merge-options.png"


if __name__ == "__main__":
    m = main()
    p = os.path.join(OUT, m)
    img = Image.open(p).convert("RGB")
    cols = img.getcolors(maxcolors=1 << 24)
    dom = max(cols, key=lambda c: c[0])[1]
    ink = sum(c for c, col in cols if col != dom) / (img.width * img.height) * 100
    print(f"{m}  {img.width}x{img.height}  {os.path.getsize(p)//1024} KB  colors={len(cols)} ink={ink:.2f}%")
