"""Step 3 / Step 4 mockups: assign a version ONCE per submodule NAME.

Solves: no more picking a version per submodule per repository.
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import (new, rrect, txt, tw, sha, chip, get, radio, btn,
                    header_row, window, F, INK, INK2, INK3, BORDER, BORDER2,
                    PANEL, ACCENT, ACCENT_L, GREEN, GREEN_L, AMBER, AMBER_L,
                    RED, RED_L)
from PIL import Image, ImageDraw

OUT = os.path.dirname(os.path.abspath(__file__))
_m = Image.new("RGB", (10, 10)); _d = ImageDraw.Draw(_m)
def W(s, font): return _d.textlength(s, font=font)


def combo(d, x, y, w, text, mono=False, h=28, fill="#FFFFFF", outline=BORDER):
    rrect(d, (x, y, x + w, y + h), r=5, fill=fill, outline=outline)
    txt(d, (x + 9, y + h / 2), text, F["mono"] if mono else F["ui"], INK, anchor="lm")
    cx = x + w - 14
    d.polygon([(cx - 4, y + h / 2 - 2), (cx + 4, y + h / 2 - 2), (cx, y + h / 2 + 3)], fill=INK3)
    return x + w


# ------------------------------------------------------------------ page 10
def page_by_name():
    w, h = 1180, 1000
    im, d, y = window("批量操作 · 3/6 选择操作（到指定版本 · 按名称统一）", w, h, step=3)
    x0 = 34
    y += 10
    txt(d, (x0, y), "目标", F["h2"], INK)
    y += 26
    radio(d, x0, y, False, "更新到最新")
    radio(d, x0 + 160, y, True, "到指定版本")
    y += 32

    rrect(d, (x0, y, w - 34, y + 560), r=8, fill="#FFFFFF", outline=ACCENT)
    txt(d, (x0 + 16, y + 14), "版本指定", F["h2"], ACCENT)
    radio(d, x0 + 16, y + 40, True, "按名称统一（推荐）")
    radio(d, x0 + 230, y + 40, False, "逐项指定（每个仓库各填各的）")
    txt(d, (w - 50, y + 49), "一处填写 → 所有含该名称的仓库全部生效", F["sm"], GREEN, anchor="rm")

    # ---- section A: submodules by name
    ay = y + 74
    txt(d, (x0 + 16, ay), "A · 子模块（按 .gitmodules name 分组）", F["smb"], INK2)
    ay += 22
    cw = [40, 60, 80, 250, 200, 190, 90]
    header_row(d, x0 + 16, ay, cw, ["", "名称", "仓库数", "覆盖的仓库", "远端仓库", "统一版本", ""])
    ay += 30
    # row b (selected + expanded override)
    rrect(d, (x0 + 16, ay, x0 + 16 + sum(cw), ay + 40), r=0, fill="#F4F8FF")
    get(d, x0 + 26, ay + 12, True, "")
    txt(d, (x0 + 16 + cw[0] + 10, ay + 20), "b", F["monob"], ACCENT, anchor="lm")
    txt(d, (x0 + 16 + cw[0] + cw[1] + 10, ay + 20), "2", F["ui"], INK2, anchor="lm")
    txt(d, (x0 + 16 + cw[0] + cw[1] + cw[2] + 10, ay + 20), "parent-a, parent-b", F["ui"], INK2, anchor="lm")
    txt(d, (x0 + 16 + cw[0] + cw[1] + cw[2] + cw[3] + 10, ay + 20), "child-b.git", F["mono"], INK2, anchor="lm")
    combo(d, x0 + 16 + cw[0] + cw[1] + cw[2] + cw[3] + cw[4] + 6, ay + 6, cw[5] - 12, "b-v1.2.0", mono=True)
    txt(d, (x0 + 16 + sum(cw) - 84, ay + 20), "▾ 覆盖", F["sm"], ACCENT, anchor="lm")
    ay += 40
    # override rows for b
    rrect(d, (x0 + 16, ay, x0 + 16 + sum(cw), ay + 76), r=0, fill="#FAFBFC")
    txt(d, (x0 + 130, ay + 12), "逐仓库覆盖（默认继承上面的统一版本；改哪行哪行生效）", F["sm"], INK3)
    for i, (repo, val, over) in enumerate([("parent-a / b", "b-v1.2.0", False),
                                           ("parent-b / b", "b-v1.2.0", False)]):
        ry = ay + 28 + i * 24
        txt(d, (x0 + 150, ry + 9), repo, F["ui"], INK2, anchor="lm")
        combo(d, x0 + 300, ry - 2, 170, val, mono=True, h=22)
        txt(d, (x0 + 484, ry + 9), "继承" if not over else "覆盖", F["sm"], INK3, anchor="lm")
    ay += 80
    # row c
    rrect(d, (x0 + 16, ay, x0 + 16 + sum(cw), ay + 40), r=0, fill="#FFFFFF")
    get(d, x0 + 26, ay + 12, True, "")
    txt(d, (x0 + 16 + cw[0] + 10, ay + 20), "c", F["monob"], ACCENT, anchor="lm")
    txt(d, (x0 + 16 + cw[0] + cw[1] + 10, ay + 20), "1", F["ui"], INK2, anchor="lm")
    txt(d, (x0 + 16 + cw[0] + cw[1] + cw[2] + 10, ay + 20), "parent-b", F["ui"], INK2, anchor="lm")
    txt(d, (x0 + 16 + cw[0] + cw[1] + cw[2] + cw[3] + 10, ay + 20), "child-c.git", F["mono"], INK2, anchor="lm")
    combo(d, x0 + 16 + cw[0] + cw[1] + cw[2] + cw[3] + cw[4] + 6, ay + 6, cw[5] - 12, "c-v1.0.1", mono=True)
    ay += 54

    # ---- section B: parents
    txt(d, (x0 + 16, ay), "B · 父仓库自身（不是子模块，需要单独给）", F["smb"], INK2)
    ay += 24
    radio(d, x0 + 26, ay, True, "统一一个版本套用到所有父仓库")
    combo(d, x0 + 330, ay - 2, 170, "main", mono=True, h=26)
    txt(d, (x0 + 514, ay + 11), "（填分支名最省事；也可填各自 tag）", F["sm"], INK3, anchor="lm")
    ay += 34
    radio(d, x0 + 26, ay, False, "逐仓库给父仓库指定版本（各仓库 tag 往往不同名）")
    ay += 30
    for i, (repo, val) in enumerate([("parent-a", "v1.1.0"), ("parent-b", "v2.0.1")]):
        ry = ay + i * 28
        rrect(d, (x0 + 60, ry, x0 + 420, ry + 24), r=4, fill="#FAFBFC", outline=BORDER2)
        txt(d, (x0 + 72, ry + 12), repo, F["mono"], INK2, anchor="lm")
        combo(d, x0 + 230, ry - 1, 180, val, mono=True, h=26)
    ay += 2 * 28 + 14

    # ---- warning about same name -> different remotes
    rrect(d, (x0 + 16, ay, w - 34 - 16, ay + 62), r=6, fill=AMBER_L, outline=AMBER)
    txt(d, (x0 + 28, ay + 12), "⚠ 同名 ≠ 同远端时会被拦下：", F["smb"], AMBER)
    txt(d, (x0 + 28, ay + 30),
        "若某个名称在不同仓库指向不同 URL，而统一版本在其中一个不存在，预览里那一行会标红，"
        "并允许你只对它单独覆盖。",
        F["sm"], AMBER)
    y += 576

    # ---- options condensed
    rrect(d, (x0, y, w - 34, y + 96), r=8, fill="#FFFFFF", outline=BORDER)
    txt(d, (x0 + 16, y + 12), "选项", F["h2"], INK)
    get(d, x0 + 16, y + 40, True, "及锁定 —— 写回父仓库 gitlink 并自动提交（不 push）")
    get(d, x0 + 560, y + 40, True, "递归 —— 子模块及其所有下层")
    txt(d, (x0 + 16, y + 72), "检出模式：", F["ui"], INK, anchor="lm")
    radio(d, x0 + 100, y + 63, True, "检出")
    radio(d, x0 + 220, y + 63, False, "不检出（只写 gitlink）")
    get(d, x0 + 560, y + 63, False, "打 tag（默认关闭）")
    y += 112
    btn(d, w - 34 - 320, y, "◀ 上一步", 100)
    btn(d, w - 34 - 200, y, "分析 ▶", 118, primary=True)
    im.save(os.path.join(OUT, "10-step3-version-by-name.png"))
    return "10-step3-version-by-name.png"


# ------------------------------------------------------------------ page 11
def page_preview_by_name():
    w, h = 1180, 840
    im, d, y = window("批量操作 · 4/6 分析预览（按名称统一的展开结果）", w, h, step=4)
    x0 = 34
    y += 10
    rrect(d, (x0, y, w - 34, y + 42), r=8, fill=ACCENT_L, outline=ACCENT)
    txt(d, (x0 + 14, y + 21),
        "填写 2 个子模块名称 + 1 个父版本  →  展开为 5 个对象 / 2 个仓库  ·  4 项变更  ·  0 项失败",
        F["uib"], ACCENT, anchor="lm")
    y += 56
    cw = [118, 140, 54, 112, 132, 112, 64, 92, 288]
    header_row(d, x0, y, cw,
               ["仓库", "项目", "层级", "当前 SHA", "指定版本", "目标 SHA", "动作", "解析", "说明"])
    y += 30
    rows = [
        ("parent-a", "(父自身)", "—", "618212e", "main",     "244c451", "检出", "ok",   "父版本统一=main"),
        ("parent-a", "b",        "1", "ac2ac29", "b-v1.2.0", "c826146", "检出", "ok",   "名称 b 统一"),
        ("parent-b", "(父自身)", "—", "c2d9f50", "main",     "ad9fb15", "检出", "ok",   "父版本统一=main"),
        ("parent-b", "b",        "1", "c2d9f50", "b-v1.2.0", "c826146", "检出", "ok",   "名称 b 统一"),
        ("parent-b", "c",        "1", "d6f14e3", "c-v1.0.1", "d6f14e3", "检出", "same", "目标与当前相同"),
    ]
    for i, (repo, item, lvl, cur, rev, tgt, act, st, note) in enumerate(rows):
        ry = y + i * 38
        if i % 2 == 0:
            rrect(d, (x0, ry, x0 + sum(cw), ry + 38), r=0, fill="#FAFBFC")
        cxx = x0
        txt(d, (cxx + 10, ry + 19), repo, F["uib"], INK, anchor="lm"); cxx += cw[0]
        txt(d, (cxx + 10, ry + 19), item, F["ui"], INK2, anchor="lm"); cxx += cw[1]
        txt(d, (cxx + 10, ry + 19), lvl, F["sm"], INK2, anchor="lm"); cxx += cw[2]
        sha(d, (cxx + 10, ry + 19), cur, INK2, anchor="lm"); cxx += cw[3]
        txt(d, (cxx + 10, ry + 19), rev, F["mono"], AMBER, anchor="lm"); cxx += cw[4]
        sha(d, (cxx + 10, ry + 19), tgt, ACCENT, anchor="lm"); cxx += cw[5]
        txt(d, (cxx + 10, ry + 19), act, F["ui"], INK, anchor="lm"); cxx += cw[6]
        if st == "ok":
            chip(d, cxx + 8, ry + 9, "✓ 已解析", GREEN, GREEN_L)
        else:
            chip(d, cxx + 8, ry + 9, "○ 无变化", INK2, "#EDF0F4")
        cxx += cw[7]
        txt(d, (cxx + 10, ry + 19), note, F["sm"], INK3, anchor="lm")
    y += len(rows) * 38 + 14

    rrect(d, (x0, y, w - 34, y + 46), r=8, fill=GREEN_L, outline=GREEN)
    txt(d, (x0 + 16, y + 14), "✓ 这就是“同名统一”省下的工作量：", F["smb"], GREEN)
    txt(d, (x0 + 16, y + 30),
        "你只填了 2 个子模块名称（b、c）+ 1 个父版本，它自动展开成 5 行、覆盖 2 个仓库，不需要逐个仓库去点。",
        F["sm"], GREEN)
    y += 62

    rrect(d, (x0, y, w - 34, y + 116), r=8, fill=RED_L, outline=RED)
    txt(d, (x0 + 16, y + 12), "同名但远端不同的情况（自动拦下，可单独覆盖）：", F["smb"], RED)
    fy = y + 34
    for (obj, url, rev, tgt, ok, note) in [
            ("parent-a / b", "child-b.git", "b-v1.2.0", "c826146", True, "远端有该 tag"),
            ("parent-x / b", "other-b.git", "b-v1.2.0", "—", False, "该远端没有此 tag → 只改这一行")]:
        txt(d, (x0 + 20, fy + 10), obj, F["ui"], INK, anchor="lm")
        txt(d, (x0 + 150, fy + 10), url, F["mono"], INK2, anchor="lm")
        txt(d, (x0 + 280, fy + 10), rev, F["mono"], AMBER, anchor="lm")
        sha(d, (x0 + 400, fy + 10), tgt, ACCENT, anchor="lm")
        if ok:
            chip(d, x0 + 520, fy, "✓ 已解析", GREEN, GREEN_L)
        else:
            chip(d, x0 + 520, fy, "✗ 无法解析", RED, "#FFFFFF")
        txt(d, (x0 + 630, fy + 10), note, F["sm"], RED if not ok else INK3, anchor="lm")
        fy += 30
    y += 132

    rrect(d, (x0, y, w - 34, y + 48), r=8, fill=PANEL, outline=BORDER2)
    txt(d, (x0 + 14, y + 14), "解析规则：", F["smb"], INK2)
    txt(d, (x0 + 14, y + 30),
        "每个对象都在【它自己那个远端】上解析版本：tag / branch 用 ls-remote 校验，直接填 SHA 则标注“未校验”。有任一项失败即禁用「执行」。",
        F["sm"], INK2)
    y += 64
    txt(d, (x0, y + 14), "✓ 以上均为预演结果，尚未对任何仓库做出修改", F["smb"], GREEN)
    btn(d, w - 34 - 330, y, "◀ 上一步", 96)
    btn(d, w - 34 - 224, y, "重新分析", 104)
    btn(d, w - 34 - 110, y, "执行 ▶", 110, primary=True)
    im.save(os.path.join(OUT, "11-step4-preview-by-name.png"))
    return "11-step4-preview-by-name.png"


if __name__ == "__main__":
    made = [page_by_name(), page_preview_by_name()]
    print("generated:")
    for m in made:
        print(f"  {m}  ({os.path.getsize(os.path.join(OUT, m))//1024} KB)")

    print("\n--- layout checks ---")
    tests = [
        ("10", "目标行", "到指定版本", "ui", 300),
        ("10", "方式说明", "一处填写 → 所有含该名称的仓库全部生效", "sm", 1180 - 50 - 700),
        ("10", "A区标题", "A · 子模块（按 .gitmodules name 分组）", "smb", 700),
        ("10", "覆盖的仓库", "parent-a, parent-b", "ui", 250),
        ("10", "远端仓库", "child-b.git", "mono", 200),
        ("10", "统一版本框", "b-v1.2.0", "mono", 178),
        ("10", "覆盖行说明", "逐仓库覆盖（默认继承上面的统一版本；改哪行哪行生效）", "sm", 700),
        ("10", "B区标题", "B · 父仓库自身（不是子模块，需要单独给）", "smb", 700),
        ("10", "父统一说明", "（填分支名最省事；也可填各自 tag）", "sm", 1180 - 34 - 514 - 20),
        ("10", "父逐仓库说明", "逐仓库给父仓库指定版本（各仓库 tag 往往不同名）", "ui", 900),
        ("10", "警告1", "⚠ 同名 ≠ 同远端时会被拦下：", "smb", 1080),
        ("10", "警告2", "若某个名称在不同仓库指向不同 URL，而统一版本在其中一个不存在，预览里那一行会标红，并允许你只对它单独覆盖。", "sm", 1080),
        ("10", "选项-锁定", "及锁定 —— 写回父仓库 gitlink 并自动提交（不 push）", "ui", 530),
        ("10", "标题", "批量操作 · 3/6 选择操作（到指定版本 · 按名称统一）", "uib", 1148),
        ("11", "汇总条", "填写 2 个子模块名称 + 1 个父版本  →  展开为 5 个对象 / 2 个仓库  ·  4 项变更  ·  0 项失败", "uib", 1084),
        ("11", "说明列", "父版本统一=main", "sm", 288),
        ("11", "绿色说明", "你只填了 2 个子模块名称（b、c）+ 1 个父版本，它自动展开成 5 行、覆盖 2 个仓库，不需要逐个仓库去点。", "sm", 1080),
        ("11", "红色说明", "该远端没有此 tag → 只改这一行", "sm", 1180 - 34 - 630 - 20),
        ("11", "解析规则", "每个对象都在【它自己那个远端】上解析版本：tag / branch 用 ls-remote 校验，直接填 SHA 则标注“未校验”。有任一项失败即禁用「执行」。", "sm", 1084),
    ]
    bad = 0
    for p, what, text, font, avail in tests:
        need = W(text, F[font])
        ok = need <= avail
        bad += 0 if ok else 1
        print(f"{p:<4}{what:<16}{round(need):>7}{avail:>7}  {'OK' if ok else '**OVERFLOW**'}")
        if not ok:
            print(f"      {text!r}")
    print("\nRESULT:", "ALL FIT" if not bad else f"{bad} OVERFLOW(S)")
