"""Layout sanity check for the rendered mockups.

Measures every overflow-prone string against the column/box it must fit in,
so layout correctness is verified numerically rather than by eye.
"""
import os
from PIL import ImageFont, ImageDraw, Image

FONTS = r"C:\Windows\Fonts"
def f(n, s): return ImageFont.truetype(os.path.join(FONTS, n), s)

F = {
    "ui":   f("msyh.ttc", 14), "uib": f("msyhbd.ttc", 14),
    "sm":   f("msyh.ttc", 12), "smb": f("msyhbd.ttc", 12),
    "xs":   f("msyh.ttc", 11), "mono": f("consola.ttf", 12),
    "monob": f("consola.ttf", 13), "h2": f("msyhbd.ttc", 15),
    "big":  f("msyhbd.ttc", 17),
}
im = Image.new("RGB", (10, 10)); d = ImageDraw.Draw(im)
def w(s, font): return d.textlength(s, font=font)

checks = []
def chk(page, what, text, font, avail, indent=0):
    need = w(text, F[font]) + indent
    checks.append((page, what, text, round(need), avail, need <= avail))

# --- page 02: step1 table  cw = [46,250,150,300]
chk("02", "仓库列", "parent-a", "uib", 250)
chk("02", "分支列", "main", "mono", 150)
chk("02", "子模块列", "b, c", "ui", 300)
chk("02", "子模块列(最长)", "—（无子模块）", "ui", 300)
chk("02", "汇总行", "共 4 个仓库，其中 3 个含子模块", "h2", 1180 - 34 - 34 - 306)
chk("02", "提示行2", "因此按 .gitmodules name 匹配会在两个仓库里同时命中 —— 这正是跨仓库匹配的场景。", "sm", 1180 - 34 - 34 - 28)

# --- page 03: step2 table cw = [46,220,300,160]
chk("03", "name列", "b", "monob", 220)
chk("03", "出现位置列", "parent-a(1层), parent-b(1层)", "ui", 300)
chk("03", "影响列", "2 个仓库 / 2 项", "ui", 160)
chk("03", "标题", "批量操作 · 2/6 选择子模块（按 .gitmodules name 跨仓库匹配）", "uib", 1180 - 32)
chk("03", "副标题右", "（解决 softplan vs SoftPlat 这类差异）", "sm", 1180 - 34 - (34 + 640))
chk("03", "展开明细行", "E:\\…\\submodule-demo-project\\parent-a", "mono", 540)
chk("03", "明细说明", "同名可能出现在不同层，因此不能只按 name 定位，必须带上相对路径一起作为唯一键。", "sm", 1180 - 68 - 40)

# --- page 04: step3 matrix + options
chk("04", "矩阵单元格", "④ 到最新 + 锁定（递归）", "ui", 216 - 24)
chk("04", "矩阵行标签", "递归 = 是", "uib", 205)
chk("04", "选项-锁定", "及锁定 —— 把更新的 SHA 写回父仓库 gitlink，并自动提交（不 push）", "ui", 1180 - 34 - 34 - 36, indent=20)
chk("04", "选项-递归", "递归 —— 子模块及其所有下层（孙、曾孙…）", "ui", 1180 - 34 - 34 - 36, indent=20)
chk("04", "单选-不检出", "不检出（只更新 gitlink，秒级、省盘）", "ui", 1180 - 34 - 34 - (34 + 340), indent=21)
chk("04", "脏仓库选项", "允许在脏仓库上继续（默认否；脏仓库将被标记为跳过）", "ui", 1180 - 34 - 34 - 36, indent=20)
chk("04", "tag说明行", "开启后，下一步（分析预览）会列出「小+1 / 中+1 / 大+1」三种候选，必须由你选中一种才能执行。", "sm", 1180 - 34 - 34 - 32)
chk("04", "指定rev说明", "支持 tag / branch / SHA（分析时用 ls-remote 解析）", "sm", 1180 - 34 - (34 + 300))

# --- page 05: step4 preview table cw = [128,150,62,118,118,96,78]
chk("05", "仓库列", "parent-b", "uib", 128)
chk("05", "项目列", "(父自身)", "ui", 150)
chk("05", "层级列", "1", "sm", 62)
chk("05", "当前SHA列", "d6f14e3", "mono", 118)
chk("05", "目标SHA列", "c30bd83", "mono", 118)
chk("05", "动作列", "快进", "ui", 96)
chk("05", "预检chip", "可执行", "xs", 78, indent=12)
chk("05", "汇总条", "汇总： 2 个仓库  ·  3 个子模块项  ·  预计产生 4 个提交  ·  跳过 0 项", "uib", 1180 - 34 - 34 - 28)
chk("05", "tag行-base标签", "当前最新 tag:", "sm", 96)
chk("05", "tag候选1", "小+1 → v1.2.1", "ui", 190 - 31, indent=10)
chk("05", "tag说明", "必须选中一种级别；若候选 tag 已存在会被标红并阻止执行。（此处为最外层父仓库，各自按自己的最新 tag 自增）", "sm", 1180 - 34 - 34 - 32)
chk("05", "tag区标题", "打 tag —— 仅最外层父仓库（已开启）", "h2", 1180 - 34 - 34 - 32)

# --- page 06: progress + log
chk("06", "阶段标题", "阶段 5/5：执行中", "h2", 1180 - 34 - 34 - 60)
chk("06", "当前行", "子模块 c：fetch → checkout --detach 4511cdf → git add c → commit", "sm", 1180 - 34 - 34 - 28)
chk("06", "日志最长", "$ git -C parent-a update-index --cacheinfo 160000,c30bd83…,b", "mono", 1180 - 34 - 34 - 32)
chk("06", "日志最长2", "$ git -C parent-b add c && git commit -m \"batch: lock b,c\"", "mono", 1180 - 34 - 34 - 32)

# --- page 07: result
chk("07", "标题", "已产生的提交（待推送）—— 推送需你手动点击，逐仓库串行", "h2", 1180 - 68)
chk("07", "提交信息", "batch: update + lock b, c", "ui", 1180 - 34 - (34 + 350) - 130)
chk("07", "按钮行最右", "推送选中仓库（需人工确认）", "uib", 1180 - 68 - (16 + 110 + 10 + 120 + 10))
chk("07", "警告行", "ⓘ 未推送的仓库仍可安全回滚；一旦推送，该仓库将失去回滚能力（界面会显式标注）。", "sm", 1180 - 34 - 34 - 140)
chk("07", "卡片计数", "5/5 一致", "h2", 258 - 52 - 16)
chk("07", "说明行", "一次批量操作同时更新并锁定了两个仓库 —— 即“多仓库 × 多子模块”。", "sm", 1180 - 68)

bad = [c for c in checks if not c[5]]
print(f"{len(checks)} layout checks, {len(bad)} overflow\n")
print(f"{'page':<5}{'item':<18}{'need':>7}{'avail':>7}  ok")
for p, what, text, need, avail, ok in checks:
    flag = "OK" if ok else "**OVERFLOW**"
    print(f"{p:<5}{what:<18}{need:>7}{avail:>7}  {flag}")
    if not ok:
        print(f"      text: {text!r}")
print()
print("RESULT:", "ALL FIT" if not bad else f"{len(bad)} OVERFLOW(S)")
