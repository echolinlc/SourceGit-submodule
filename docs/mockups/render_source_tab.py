"""Render the source-tab (folder tab) redesign mockups."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import (new, rrect, txt, tw, chip, get, btn, F,
                    INK, INK2, INK3, BORDER, BORDER2, PANEL,
                    ACCENT, ACCENT_L, GREEN, GREEN_L, AMBER, AMBER_L,
                    RED, RED_L, CARD, TITLEBG, BG)
from PIL import Image

OUT = os.path.dirname(os.path.abspath(__file__))


def folder_icon(d, x, y, col="#E8B84B"):
    d.rectangle((x, y + 2, x + 6, y + 7), fill=col)
    d.rectangle((x, y + 4, x + 14, y + 13), fill="#F0C75E" if col == "#E8B84B" else col)


def repo_icon(d, x, y, col=INK2):
    d.rectangle((x, y + 2, x + 13, y + 14), outline=col, width=1)
    for i, w in enumerate((7, 7, 4)):
        d.line((x + 3, y + 6 + i * 3, x + 3 + w, y + 6 + i * 3), fill=col, width=1)


def file_icon(d, x, y, col=INK3):
    d.rectangle((x + 1, y + 1, x + 11, y + 14), outline=col, width=1)
    d.line((x + 3, y + 5, x + 9, y + 5), fill=col, width=1)
    d.line((x + 3, y + 8, x + 9, y + 8), fill=col, width=1)
    d.line((x + 3, y + 11, x + 7, y + 11), fill=col, width=1)


def cloud_icon(d, x, y, col=INK2):
    d.ellipse((x + 1, y + 5, x + 8, y + 12), outline=col, width=1)
    d.ellipse((x + 6, y + 2, x + 14, y + 12), outline=col, width=1)
    d.ellipse((x + 11, y + 6, x + 17, y + 12), outline=col, width=1)


def tbtn(d, x, y, label, w=None, h=26, primary=False, enabled=True, small=False):
    font = F["sm"] if small else F["ui"]
    w = w or (tw(d, label, font) + 20)
    fill = (ACCENT if primary else "#FFFFFF") if enabled else "#F0F2F5"
    outline = (ACCENT if primary else BORDER) if enabled else BORDER2
    fg = ("#FFFFFF" if primary else INK) if enabled else INK3
    rrect(d, (x, y, x + w, y + h), r=6, fill=fill, outline=outline)
    txt(d, (x + w / 2, y + h / 2), label, font, fg, anchor="mm")
    return x + w


def tabbar(d, x, y, w, tabs):
    """tabs: list of (label, icon, active)"""
    rrect(d, (x, y, x + w, y + 34), r=8, fill="#E3E7EC")
    cx = x + 8
    for label, icon, active in tabs:
        wd = tw(d, label, F["uib"] if active else F["ui"]) + (34 if icon else 24)
        rrect(d, (cx, y + 4, cx + wd, y + 30), r=6,
              fill="#FFFFFF" if active else "#DFE3E9",
              outline=BORDER if active else None)
        ix = cx + 10
        if icon == "folder":
            folder_icon(d, ix, y + 12)
            ix += 20
        elif icon == "repo":
            repo_icon(d, ix, y + 11)
            ix += 20
        elif icon == "cloud":
            cloud_icon(d, ix, y + 12)
            ix += 22
        txt(d, (ix, y + 17), label, F["uib"] if active else F["ui"],
            ACCENT if active else INK2, anchor="lm")
        cx += wd + 6
    return cx


def checkbox(d, x, y, on):
    get(d, x, y, on, "")


# ------------------------------------------------------------------ F1
def f1_folder_tab():
    w, h = 1200, 700
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 36), radius=10, fill=TITLEBG)
    d.rectangle((0, 24, w - 1, 36), fill=TITLEBG)
    txt(d, (16, 10), "SourceGit  —  来源页（文件夹标签页）", F["uib"], "#FFFFFF")

    tabbar(d, 10, 42, w - 20, [("仓库管理", None, False), ("repos", "folder", True),
                               ("parent-a", "repo", False), ("submodule-demo-project", "cloud", False)])

    # toolbar
    ty = 84
    tx = 22
    tx = tbtn(d, tx, ty, "↻  重新扫描") + 8
    tx = tbtn(d, tx, ty, "批量操作 (2)", 130, primary=True) + 8
    tbtn(d, tx, ty, "展开全部")
    tbtn(d, tx + 96, ty, "折叠全部")
    tbtn(d, tx + 192, ty, "显示全部文件")
    rrect(d, (w - 268, ty, w - 126, ty + 26), r=13, fill=PANEL, outline=BORDER)
    txt(d, (w - 254, ty + 13), "🔍 搜索文件夹内…", F["sm"], INK3, anchor="lm")
    rrect(d, (w - 116, ty, w - 22, ty + 26), r=6, fill="#FFFFFF", outline=BORDER)
    txt(d, (w - 69, ty + 13), "⟳ 状态", F["sm"], INK2, anchor="mm")

    # body
    by = ty + 38
    rrect(d, (10, by, 700, h - 14), r=8, fill=CARD, outline=BORDER)
    rrect(d, (710, by, w - 10, h - 14), r=8, fill=CARD, outline=BORDER)

    # left tree
    txt(d, (26, by + 16), "来源：E:\\work\\repos", F["sm"], INK3)
    y = by + 40

    def row(y, depth, kind, name, branch=None, badge=None, selected=False, action=None):
        x0 = 26 + depth * 18
        if selected:
            rrect(d, (x0 - 6, y, 690, y + 26), r=4, fill=ACCENT_L, outline=ACCENT)
        cx = x0
        if kind in ("folder", "expanded"):
            d.polygon([(cx, y + 9), (cx + 7, y + 9), (cx + 3.5, y + 14 if kind == "expanded" else y + 4)], fill=INK2)
        cx += 14
        if kind in ("folder", "expanded"):
            folder_icon(d, cx, y + 5)
        elif kind == "repo":
            repo_icon(d, cx, y + 5)
        elif kind == "cloud":
            cloud_icon(d, cx, y + 6)
        else:
            file_icon(d, cx, y + 5)
        cx += 22
        txt(d, (cx, y + 13), name, F["uib"] if kind != "file" else F["ui"],
            INK if kind != "file" else INK3, anchor="lm")
        cx += tw(d, name, F["uib"] if kind != "file" else F["ui"]) + 14
        if branch:
            txt(d, (cx, y + 13), branch, F["mono"], INK2, anchor="lm")
            cx += 62
        if badge:
            chip(d, cx, y + 5, badge[0], badge[1], badge[2])
            cx += tw(d, badge[0], F["sm"]) + 18
        if action:
            tbtn(d, cx, y + 3, action, 54, h=20, small=True)
        return y + 28

    y = row(y, 0, "expanded", "repos")
    y = row(y, 1, "expanded", "sub")
    y = row(y, 2, "repo", "child-b", "main", ("✓ 本地", GREEN, GREEN_L))
    y = row(y, 2, "repo", "child-c", "main", ("✓ 本地", GREEN, GREEN_L))
    y = row(y, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    y = row(y, 1, "repo", "parent-b", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    y = row(y, 1, "file", "README.md")
    y = row(y, 1, "folder", "docs")

    txt(d, (26, h - 44), "文件夹层级原样保留；仓库是叶子；非仓库文件默认隐藏（工具栏可切换）",
        F["sm"], INK3)

    # right detail
    rx = 726
    txt(d, (rx, by + 16), "已选 2 个仓库", F["h2"], INK)
    ry = by + 46
    for name in ("parent-a", "parent-b"):
        rrect(d, (rx, ry, w - 26, ry + 34), r=6, fill="#FAFBFC", outline=BORDER2)
        repo_icon(d, rx + 12, ry + 10)
        txt(d, (rx + 34, ry + 17), name, F["uib"], INK, anchor="lm")
        txt(d, (rx + 150, ry + 17), "main", F["mono"], INK2, anchor="lm")
        chip(d, rx + 230, ry + 8, "✓ 本地", GREEN, GREEN_L)
        ry += 40
    tbtn(d, rx, ry + 8, "批量操作这些仓库  →", 220, h=30, primary=True)

    ry += 56
    d.line((rx, ry, w - 26, ry), fill=BORDER2)
    ry += 16
    txt(d, (rx, ry), "来源概览", F["smb"], INK2)
    for line in ("路径：E:\\work\\repos",
                 "仓库：4 个（全部在本地）",
                 "分支：main × 4",
                 "子文件夹：sub，docs"):
        ry += 20
        txt(d, (rx, ry), line, F["sm"], INK2)

    im.save(os.path.join(OUT, "f1-folder-tab.png"))
    return "f1-folder-tab.png"


# ------------------------------------------------------------------ F2
def f2_remote_tab():
    w, h = 1200, 720
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 36), radius=10, fill=TITLEBG)
    d.rectangle((0, 24, w - 1, 36), fill=TITLEBG)
    txt(d, (16, 10), "远程来源页（未克隆 / 克隆 / 直连）", F["uib"], "#FFFFFF")

    tabbar(d, 10, 42, w - 20, [("仓库管理", None, False), ("repos", "folder", False),
                               ("submodule-demo-project", "cloud", True)])

    ty = 84
    tx = 22
    tx = tbtn(d, tx, ty, "↻  重新检索") + 8
    tx = tbtn(d, tx, ty, "克隆全部 (3)", 110) + 8
    tx = tbtn(d, tx, ty, "批量操作 (2)", 130, primary=True) + 16
    # operation mode dropdown
    rrect(d, (tx, ty, tx + 190, ty + 26), r=6, fill="#FFFFFF", outline=ACCENT)
    txt(d, (tx + 10, ty + 13), "操作方式：克隆到工作区 ▾", F["sm"], ACCENT, anchor="lm")

    by = ty + 38
    rrect(d, (10, by, 700, h - 14), r=8, fill=CARD, outline=BORDER)
    rrect(d, (710, by, w - 10, h - 14), r=8, fill=CARD, outline=BORDER)

    txt(d, (26, by + 16), "来源：http://zzsv:6610/submodule-demo-project", F["sm"], INK3)
    y = by + 40

    def row(y, depth, kind, name, branch=None, badge=None, selected=False, action=None):
        x0 = 26 + depth * 18
        if selected:
            rrect(d, (x0 - 6, y, 690, y + 26), r=4, fill=ACCENT_L, outline=ACCENT)
        cx = x0
        if kind in ("folder", "expanded"):
            d.polygon([(cx, y + 9), (cx + 7, y + 9), (cx + 3.5, y + 14 if kind == "expanded" else y + 4)], fill=INK2)
        cx += 14
        if kind in ("folder", "expanded"):
            folder_icon(d, cx, y + 5)
        elif kind == "repo":
            repo_icon(d, cx, y + 5)
        elif kind == "cloud":
            cloud_icon(d, cx, y + 6)
        cx += 22
        txt(d, (cx, y + 13), name, F["uib"], INK, anchor="lm")
        cx += tw(d, name, F["uib"]) + 14
        if branch:
            txt(d, (cx, y + 13), branch, F["mono"], INK2, anchor="lm")
            cx += 62
        if badge:
            chip(d, cx, y + 5, badge[0], badge[1], badge[2])
            cx += tw(d, badge[0], F["sm"]) + 18
        if action:
            tbtn(d, cx, y + 3, action, 50, h=20, small=True)
        return y + 28

    y = row(y, 0, "expanded", "submodule-demo-project")
    y = row(y, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    y = row(y, 1, "repo", "parent-b", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    y = row(y, 1, "repo", "child-b", "main", ("○ 未克隆", AMBER, AMBER_L), action="克隆")
    y = row(y, 1, "repo", "child-c", "main", ("○ 未克隆", AMBER, AMBER_L), action="克隆")
    y = row(y, 1, "repo", "child-lib", "main", ("○ 未克隆", AMBER, AMBER_L), action="克隆")

    # context menu overlay
    mx, my = 300, y + 6
    items = ["克隆到工作区…", "克隆并批量操作", None, "复制仓库地址"]
    mh = 14 + sum(10 if i is None else 30 for i in items)
    rrect(d, (mx + 4, my + 4, mx + 250, my + mh + 4), r=8, fill="#C8CDD6")
    rrect(d, (mx, my, mx + 250, my + mh), r=8, fill="#FFFFFF", outline=BORDER)
    iy = my + 6
    for it in items:
        if it is None:
            d.line((mx + 10, iy + 4, mx + 240, iy + 4), fill=BORDER2)
            iy += 10
            continue
        txt(d, (mx + 16, iy + 13), it, F["ui"], INK, anchor="lm")
        iy += 30

    txt(d, (26, h - 44), "远程条目多出「未克隆」状态与行尾「克隆」；批量操作只处理已在本地的仓库",
        F["sm"], INK3)

    # right: operation modes
    rx = 726
    txt(d, (rx, by + 16), "操作方式（远程来源特有）", F["h2"], INK)
    ry = by + 46
    card = [
        ("克隆到工作区", GREEN, GREEN_L,
         ["先把仓库克隆到本地工作目录",
          "在本地提交 / 检出 / 打 tag",
          "人工确认后再推送 —— 可回滚",
          "支持「检出到指定版本」"]),
        ("直连远程（不克隆）", RED, "#FFF0F0",
         ["裸仓库 + git 管线直接生成提交并推送",
          "不占磁盘、速度快，适合批量刷版本",
          "无法回滚已推送的改动",
          "不支持「检出到指定版本」"]),
    ]
    for title, col, bg, lines in card:
        rrect(d, (rx, ry, w - 26, ry + 34 + len(lines) * 18), r=8, fill=bg, outline=col)
        txt(d, (rx + 12, ry + 10), title, F["uib"], col)
        ly = ry + 34
        for line in lines:
            txt(d, (rx + 14, ly), "· " + line, F["sm"], INK2)
            ly += 18
        ry += 34 + len(lines) * 18 + 12

    rrect(d, (rx, ry, w - 26, ry + 62), r=8, fill=ACCENT_L, outline=ACCENT)
    txt(d, (rx + 12, ry + 10), "直连模式的安全保护（必须做）", F["smb"], ACCENT)
    txt(d, (rx + 14, ry + 32), "先出 dry-run 预览（列出将生成的新 SHA）", F["sm"], INK2)
    txt(d, (rx + 14, ry + 48), "→ 二次确认 → 才推送", F["sm"], INK2)

    im.save(os.path.join(OUT, "f2-remote-tab.png"))
    return "f2-remote-tab.png"


# ------------------------------------------------------------------ F3
def f3_open_paths():
    w, h = 1200, 640
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "如何打开：三个入口，都通向「来源页标签」", F["uib"], "#FFFFFF")

    paths = [
        ("①", "＋ 添加来源 ▾  →  本地文件夹…", ACCENT,
         ["仓库管理页工具栏最左", "选目录 → 立刻扫描", "→ 打开该文件夹的来源页", "并登记为来源，下次可直接进"]),
        ("②", "打开本地仓库（Ctrl+L）", GREEN,
         ["现有按钮，行为扩展", "选到单个仓库 → 打开仓库页（不变）", "选到含多仓库的文件夹", "→ 打开该文件夹的来源页"]),
        ("③", "双击来源条目", AMBER,
         ["仓库管理页里的来源列表", "双击某一行", "→ 打开该来源的来源页", "来源不再内联展开子仓库"]),
    ]

    cw = 380
    for i, (num, title, col, lines) in enumerate(paths):
        x = 20 + i * (cw + 20)
        y = 56
        rrect(d, (x, y, x + cw, y + 210), r=10, fill=CARD, outline=col)
        d.ellipse((x + 14, y + 12, x + 40, y + 38), fill=col)
        txt(d, (x + 27, y + 25), num, F["uib"], "#FFFFFF", anchor="mm")
        txt(d, (x + 50, y + 25), title, F["uib"], col, anchor="lm")
        ly = y + 54
        for line in lines:
            txt(d, (x + 16, ly), "· " + line, F["sm"], INK2)
            ly += 20
        # arrow to result
        ly += 6
        rrect(d, (x + 16, ly, x + cw - 16, ly + 34), r=6, fill=col)
        txt(d, (x + cw / 2, ly + 17), "→  打开「来源页」标签", F["smb"], "#FFFFFF", anchor="mm")

    # before / after
    y = 292
    rrect(d, (20, y, w - 20, y + 120), r=10, fill=PANEL, outline=BORDER2)
    txt(d, (36, y + 14), "与上一版的关键区别", F["h2"], INK)
    txt(d, (36, y + 48), "上一版：选完文件夹 → 弹「确认导入」对话框 → 内容内联进仓库管理页的树里",
        F["ui"], INK2)
    txt(d, (36, y + 72), "本  版：选完文件夹 → 直接开一个来源页标签 → 在页内看到完整嵌套树，并在页内多选要处理哪些",
        F["ui"], ACCENT)
    txt(d, (36, y + 96), "好处：可同时打开多个文件夹；浏览不污染仓库管理页；确认动作从弹窗变成看得见的页面。",
        F["sm"], INK3)

    # resulting tab bar illustration
    y = 436
    rrect(d, (20, y, w - 20, y + 96), r=10, fill=CARD, outline=ACCENT)
    txt(d, (36, y + 14), "打开后的标签栏", F["smb"], ACCENT)
    tabbar(d, 36, y + 36, w - 72,
           [("仓库管理", None, False), ("repos", "folder", True),
            ("parent-a", "repo", False), ("submodule-demo-project", "cloud", False),
            ("SoftPlat-prebuilt", "repo", False)])
    txt(d, (36, y + 78), "来源页与仓库页同级：可拖动排序、可固定宽度、可同时开多个、会话可恢复",
        F["sm"], INK3)

    im.save(os.path.join(OUT, "f3-open-paths.png"))
    return "f3-open-paths.png"


# ------------------------------------------------------------------ F4
def f4_rows():
    w, h = 1200, 660
    im, d = new(w, h)
    rrect(d, (0, 0, w - 1, h - 1), r=10, fill=BG, outline=BORDER)
    d.rounded_rectangle((0, 0, w - 1, 38), radius=10, fill=TITLEBG)
    d.rectangle((0, 26, w - 1, 38), fill=TITLEBG)
    txt(d, (16, 11), "多仓库如何展示：行结构、层级、选择规则", F["uib"], "#FFFFFF")

    # row anatomy
    y = 60
    rrect(d, (20, y, w - 20, y + 132), r=10, fill=CARD, outline=BORDER)
    txt(d, (36, y + 12), "一个仓库行的构成", F["smb"], INK2)

    rx, ry = 60, y + 44
    rrect(d, (rx - 8, ry - 6, rx + 900, ry + 28), r=5, fill=ACCENT_L, outline=ACCENT)
    cx = rx
    d.polygon([(cx, ry + 9), (cx + 7, ry + 9), (cx + 3.5, ry + 14)], fill=INK2)
    cx += 16
    repo_icon(d, cx, ry + 5); cx += 22
    txt(d, (cx, ry + 13), "parent-a", F["uib"], INK, anchor="lm"); cx += tw(d, "parent-a", F["uib"]) + 16
    txt(d, (cx, ry + 13), "main", F["mono"], INK2, anchor="lm"); cx += 62
    chip(d, cx, ry + 5, "✓ 本地", GREEN, GREEN_L); cx += 62
    chip(d, cx, ry + 5, "● 3 处改动", AMBER, AMBER_L); cx += 92
    chip(d, cx, ry + 5, "已选", ACCENT, "#FFFFFF"); cx += 52
    tbtn(d, cx, ry + 3, "克隆", 50, h=20, small=True)

    labels = [("折叠符", 60), ("图标", 76), ("名称", 104), ("分支", 214),
              ("状态徽标", 282), ("变更数", 356), ("选中标记", 446), ("行尾操作", 502)]
    for text, lx in labels:
        d.line((lx + 14, ry + 30, lx + 14, ry + 44), fill=INK3)
        txt(d, (lx + 14, ry + 54), text, F["sm"], INK3, anchor="ma")

    # three kinds of rows
    y = 210
    rrect(d, (20, y, 700, y + 250), r=10, fill=CARD, outline=BORDER)
    txt(d, (36, y + 12), "三类行", F["smb"], INK2)
    ry2 = y + 42

    def row(y, depth, kind, name, branch=None, badge=None, selected=False, action=None, note=None):
        x0 = 40 + depth * 20
        if selected:
            rrect(d, (x0 - 6, y, 680, y + 26), r=4, fill=ACCENT_L, outline=ACCENT)
        cx = x0
        if kind in ("folder", "expanded"):
            d.polygon([(cx, y + 9), (cx + 7, y + 9), (cx + 3.5, y + 14 if kind == "expanded" else y + 4)], fill=INK2)
        cx += 14
        if kind in ("folder", "expanded"):
            folder_icon(d, cx, y + 5)
        elif kind == "repo":
            repo_icon(d, cx, y + 5)
        else:
            file_icon(d, cx, y + 5)
        cx += 22
        txt(d, (cx, y + 13), name, F["uib"] if kind != "file" else F["ui"],
            INK if kind != "file" else INK3, anchor="lm")
        cx += tw(d, name, F["uib"]) + 14
        if branch:
            txt(d, (cx, y + 13), branch, F["mono"], INK2, anchor="lm"); cx += 60
        if badge:
            chip(d, cx, y + 5, badge[0], badge[1], badge[2]); cx += tw(d, badge[0], F["sm"]) + 18
        if action:
            tbtn(d, cx, y + 3, action, 50, h=20, small=True)
        if note:
            txt(d, (610, y + 13), note, F["sm"], INK3, anchor="lm")
        return y + 28

    ry2 = row(ry2, 0, "expanded", "repos")
    ry2 = row(ry2, 1, "expanded", "sub")
    ry2 = row(ry2, 2, "repo", "child-b", "main", ("✓ 本地", GREEN, GREEN_L))
    ry2 = row(ry2, 1, "repo", "parent-a", "main", ("✓ 本地", GREEN, GREEN_L), selected=True)
    ry2 = row(ry2, 1, "file", "README.md")
    ry2 = row(ry2, 1, "folder", "docs")

    # rules panel
    x2 = 720
    rrect(d, (x2, y, w - 20, y + 250), r=10, fill=CARD, outline=BORDER)
    txt(d, (x2 + 16, y + 12), "选择与操作规则", F["smb"], INK2)
    rules = [
        "文件夹 = 递归容器：选中它 = 选中其下全部仓库",
        "Ctrl+点击 多选；Shift+点击 范围选（沿用已验证行为）",
        "工具栏「批量操作 (N)」随选中数变化，未选中置灰",
        "双击仓库 → 在新标签页打开（= 现有仓库页）",
        "右键仓库 → 打开 / 批量操作此仓库 / 文件管理器 / 终端",
        "右键文件夹 → 批量操作该文件夹全部 / 只打开此子文件夹",
        "文件夹在前、仓库在后，各自按名称排序",
        "空文件夹 → 灰显；无仓库的文件夹 → 不显示（可切换）",
    ]
    ly = y + 42
    for r in rules:
        txt(d, (x2 + 18, ly), "· " + r, F["sm"] if len(r) < 34 else F["xs"], INK2)
        ly += 24

    # bottom note
    rrect(d, (20, y + 268, w - 20, h - 16), r=10, fill=ACCENT_L, outline=ACCENT)
    txt(d, (36, y + 282), "和仓库管理页的分工", F["smb"], ACCENT)
    txt(d, (36, y + 308), "仓库管理页 = 你登记过的仓库（长期资产），保持分组/书签/工作区；来源页 = 某个文件夹此刻的样子（可随时重扫、可开多个）",
        F["ui"], INK)
    txt(d, (36, y + 334), "两者不互相污染：来源页的浏览不会往仓库管理页塞东西；仓库管理页里的来源只是一行入口，双击才进来源页。",
        F["sm"], INK2)

    im.save(os.path.join(OUT, "f4-multi-repo-rows.png"))
    return "f4-multi-repo-rows.png"


if __name__ == "__main__":
    from PIL import ImageDraw
    made = [f1_folder_tab(), f2_remote_tab(), f3_open_paths(), f4_rows()]
    print("generated:")
    for m in made:
        p = os.path.join(OUT, m)
        img = Image.open(p).convert("RGB")
        cols = img.getcolors(maxcolors=1 << 24)
        dom = max(cols, key=lambda c: c[0])[1]
        ink = sum(c for c, col in cols if col != dom) / (img.width * img.height) * 100
        print(f"  {m:28} {img.width}x{img.height}  {os.path.getsize(p)//1024:>3} KB  colors={len(cols):<5} ink={ink:.2f}%")
