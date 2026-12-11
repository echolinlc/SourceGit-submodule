"""Render the requirement-alignment picture: how it is displayed, and the context menus."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import (new, rrect, txt, tw, chip, F,
                    INK, INK2, INK3, BORDER, BORDER2, PANEL,
                    ACCENT, ACCENT_L, GREEN, GREEN_L, AMBER, AMBER_L,
                    RED, RED_L, CARD, TITLEBG, BG)
from render_source_tab import folder_icon, repo_icon, cloud_icon, tbtn, tabbar as tabbar_small
from PIL import Image

OUT = os.path.dirname(os.path.abspath(__file__))


def tree_row(d, x0, y, width, depth, kind, name, branch=None, badge=None,
             selected=False, action=None, note=None):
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
    txt(d, (cx, y + 12), name, F["uib"], INK, anchor="lm")
    cx += tw(d, name, F["uib"]) + 12
    if branch:
        txt(d, (cx, y + 12), branch, F["mono"], INK2, anchor="lm")
        cx += 54
    if badge:
        chip(d, cx, y + 4, badge[0], badge[1], badge[2])
        cx += tw(d, badge[0], F["sm"]) + 16
    if action:
        tbtn(d, cx, y + 2, action, 46, h=20)
    if note:
        txt(d, (x0 + width - 6, y + 12), note, F["xs"], INK3, anchor="rm")
    return y + 25


def menu(d, x, y, w, title, title_color, items):
    """items: (label, kind) kind in {old,new,sep,head}"""
    rrect(d, (x, y, x + w, y + 26), r=6, fill=title_color)
    txt(d, (x + 12, y + 13), title, F["smb"], "#FFFFFF", anchor="lm")
    h = 12 + sum(10 if k == "sep" else (20 if k == "head" else 28) for _, k in items)
    ty = y + 32
    rrect(d, (x + 3, ty + 3, x + w + 3, ty + h + 3), r=7, fill="#C8CDD6")
    rrect(d, (x, ty, x + w, ty + h), r=7, fill="#FFFFFF", outline=BORDER)
    iy = ty + 6
    for label, kind in items:
        if kind == "sep":
            d.line((x + 10, iy + 4, x + w - 10, iy + 4), fill=BORDER2)
            iy += 10
        elif kind == "head":
            txt(d, (x + 14, iy + 8), label, F["xs"], INK3, anchor="lm")
            iy += 20
        else:
            new = kind == "new"
            if new:
                rrect(d, (x + 4, iy, x + w - 4, iy + 24), r=4, fill=ACCENT_L)
            txt(d, (x + 14, iy + 12), label, F["uib"] if new else F["ui"],
                ACCENT if new else INK2, anchor="lm")
            if new:
                chip(d, x + w - 44, iy + 3, "新增", "#FFFFFF", ACCENT)
            iy += 28
    return ty + h


def main():
    w, h = 1280, 780
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "需求对齐：展示方式 与 右键菜单（原有 = 灰，新增 = 高亮）", F["uib"], "#FFFFFF")

    # ---------------- left: the repository-management page, nested tree
    pw = 700
    px, py = 20, 54
    rrect(d, (px, py, px + pw, py + 560), r=10, fill=CARD, outline=ACCENT)
    rrect(d, (px, py, px + pw, py + 32), r=10, fill=ACCENT)
    d.rectangle((px, py + 22, px + pw, py + 32), fill=ACCENT)
    txt(d, (px + 14, py + 16), "仓库管理页（就地展开，方案 A 与 C 完全相同）", F["uib"], "#FFFFFF", anchor="lm")

    tabbar_small(d, px + 12, py + 44, pw - 24, [("仓库管理", None, True), ("parent-a", "repo", False)])

    tx = px + 16
    tx = tbtn(d, tx, py + 84, "＋ 添加来源 ▾", 110, h=26, primary=True) + 8
    tx = tbtn(d, tx, py + 84, "批量操作 (2)", 100, h=26) + 8
    tbtn(d, tx, py + 84, "全部展开", 76, h=26)
    txt(d, (px + pw - 18, py + 97), "🔍 搜索…", F["sm"], INK3, anchor="rm")

    ty = py + 124
    ty = tree_row(d, px + 16, ty, pw - 36, 0, "expanded", "我的分组", note="原有")
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "repo", "ISA-367GAA", "feature/upgrade", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "repo", "SoftPlat-prebuilt", "main", ("✓ 本地", GREEN, GREEN_L))
    ty += 6
    d.line((px + 16, ty - 8, px + pw - 16, ty - 8), fill=BORDER2)
    ty = tree_row(d, px + 16, ty, pw - 36, 0, "expanded", "repos", note="来源 · 本地来源")
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "expanded", "sub")
    ty = tree_row(d, px + 16, ty, pw - 36, 2, "repo", "child-b", "feature/upgrade", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, px + 16, ty, pw - 36, 2, "expanded", "deep", note="两层文件夹也支持")
    ty = tree_row(d, px + 16, ty, pw - 36, 3, "repo", "child-c", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "repo", "zzz-last", "main", ("✓ 本地", GREEN, GREEN_L))
    ty += 6
    d.line((px + 16, ty - 8, px + pw - 16, ty - 8), fill=BORDER2)
    ty = tree_row(d, px + 16, ty, pw - 36, 0, "expanded", "submodule-demo-project", note="来源 · 远程来源")
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L))
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "cloud", "child-b", None, ("○ 未克隆", AMBER, AMBER_L), action="克隆")
    ty = tree_row(d, px + 16, ty, pw - 36, 1, "cloud", "child-c", None, ("○ 未克隆", AMBER, AMBER_L), action="克隆")

    rrect(d, (px + 16, py + 512, px + pw - 16, py + 548), r=6, fill=ACCENT_L, outline=ACCENT)
    txt(d, (px + 28, py + 522), "层级 = 磁盘层级 · 文件夹在前 · 空文件夹消失 · 已在别处登记的仓库不重复",
        F["xs"], INK)

    # ---------------- right: context menus
    mx = px + pw + 24
    mw = w - mx - 20

    y1 = 54
    y1 = menu(d, mx, y1, mw, "右键「仓库节点」", GREEN, [
        ("打开", "new"), ("批量操作此仓库", "new"), ("———— 以下为原有项 ————", "head"),
        ("打开所在文件夹", "old"), ("打开终端", "old"), ("刷新状态", "old"),
        ("编辑", "old"), ("移动", "old"), ("删除", "old"),
    ])

    y2 = y1 + 16
    y2 = menu(d, mx, y2, (mw - 12) // 2, "右键「来源节点」", ACCENT, [
        ("重新扫描 / 重新检索", "new"), ("批量操作（该来源下 N 个）", "new"),
        ("克隆全部未克隆项 (N)", "new"), ("在文件管理器中打开", "old"),
        ("编辑（重命名）", "new"), ("移除来源", "new"),
    ])

    x3 = mx + (mw - 12) // 2 + 12
    menu(d, x3, y1 + 16, (mw - 12) // 2, "右键「文件夹节点」", ACCENT, [
        ("批量操作此文件夹下全部 (N)", "new"), ("展开全部 / 折叠全部", "new"),
        ("在文件管理器中打开", "old"),
    ])

    y3 = max(y2, y1 + 16 + 200) + 16
    menu(d, mx, y3, mw, "右键「未克隆仓库」", AMBER, [
        ("克隆到工作区…", "new"), ("克隆并批量操作", "new"),
        ("复制仓库地址", "old"), ("移除", "new"),
    ])

    # ---------------- bottom: A vs C delta
    by = 630
    rrect(d, (20, by, w - 20, h - 16), r=10, fill=CARD, outline=BORDER)
    txt(d, (36, by + 12), "A 与 C 的唯一区别", F["h2"], INK)

    rrect(d, (36, by + 44, 610, by + 118), r=8, fill=GREEN_L, outline=GREEN)
    txt(d, (50, by + 54), "A：只有就地展开（上图就是 A 的样子）", F["smb"], GREEN)
    txt(d, (52, by + 78), "来源永远在仓库管理页里展开；没有新标签页。", F["sm"], INK2)
    txt(d, (52, by + 98), "上图所有操作、所有菜单，A 全都有。", F["sm"], INK2)

    rrect(d, (632, by + 44, w - 36, by + 118), r=8, fill=ACCENT_L, outline=ACCENT)
    txt(d, (646, by + 54), "C = A + 一个入口（不影响 A 的任何操作）", F["smb"], ACCENT)
    txt(d, (648, by + 78), "来源节点右键 / 双击 →「在新标签页打开」", F["sm"], INK2)
    txt(d, (648, by + 98), "标签页里显示同一棵树，只是根锁定为该来源。", F["sm"], INK2)

    im.save(os.path.join(OUT, "a1-alignment.png"))
    return "a1-alignment.png"


if __name__ == "__main__":
    m = main()
    p = os.path.join(OUT, m)
    img = Image.open(p).convert("RGB")
    cols = img.getcolors(maxcolors=1 << 24)
    dom = max(cols, key=lambda c: c[0])[1]
    ink = sum(c for c, col in cols if col != dom) / (img.width * img.height) * 100
    print(f"{m}  {img.width}x{img.height}  {os.path.getsize(p)//1024} KB  colors={len(cols)} ink={ink:.2f}%")
