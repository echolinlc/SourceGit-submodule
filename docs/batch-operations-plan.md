# SourceGit 批量操作（多仓库 × 多子模块）设计方案

> 目标版本：SourceGit `2026.25`（上游 `sourcegit-org/sourcegit` master，clone 于 `src/`）
> 交付仓库：https://github.com/echolinlc/SourceGit-submodule.git
> 状态：**方案定稿（关键技术与决策均已在真实环境验证）**，决策见第 10 节

---

## 0. 结论摘要（先给答案）

| 你的问题 | 结论 | 依据 |
|---|---|---|
| 能否用**插件**实现？ | **不能**。SourceGit 没有插件系统，没有任何扩展点/动态加载机制 | 全仓检索 `plugin / IPlugin / AssemblyLoadContext / MEF / ExtensionPoint / AddIn`，命中全部是误报（Avalonia `BindingPlugins`、`Padding`、`Adding`、`DateTimeFormat`） |
| 能否用**自定义操作（Custom Actions）**实现？ | **只能"桥接"，不能原生实现**。它能启动一个外部程序，但作用域永远绑定**单个**仓库，给不了"多仓库多选 + 分析预览 + 汇总 + 回滚" | `Models/CustomAction.cs`（Scope 只有 Repository/Commit/Branch/Tag/Remote/File）；`ViewModels/ExecuteCustomAction.cs:180` 构造函数签名 `(Repository repo, …)`，`WorkingDirectory = _repo.FullPath` |
| 那怎么实现？ | **改源码（fork）**，把批量编排做成一等公民（**仅 GUI 集成，不做 CLI**） | 见第 5、8 节 |

**一句话**：这个需求本质上需要"多仓库编排 + 预演 + 校验"三层能力，SourceGit 现有架构一层都没有，必须扩展源码；但可以把侵入面压到很小。

---

## 1. 源码事实盘点（可行性依据）

| 能力 | 现状 | 位置 |
|---|---|---|
| 子模块操作 | `add / update(--init,--recursive,--remote,-- <path>) / set-url / set-branch / deinit / rm` | `src/Commands/Submodule.cs` |
| 子模块查询 | 解析 `submodule status` 得 path+SHA+状态；再解析 `config --file .gitmodules --list` 得 **name**/path/url/branch | `src/Commands/QuerySubmodules.cs:67,79` |
| ⚠️ name 丢失 | 解析出的 `.gitmodules` **name 没有保存**，`Models.Submodule` 只有 `Path/SHA/URL/Branch/Status` | `src/Models/Submodule.cs:12-20` |
| 仓库树（多选仓库） | `RepositoryListBox x:Name="TreeContainer"`，`SelectionMode="Single"`，代码用 `TreeContainer.SelectedItem`（单值） | `src/Views/Welcome.axaml:62-70`、`Views/Welcome.axaml.cs:111` |
| 子模块侧栏（多选子模块） | 树/列表两个模板，均 `SelectionMode="Single"` | `src/Views/SubmodulesView.axaml:13,142` |
| 打标签 | `Tag.AddAsync(basedOn[,message,sign])` / `DeleteAsync`；`QueryTags` 输出 objecttype/objectname/creatordate/subject | `src/Commands/Tag.cs`、`src/Commands/QueryTags.cs` |
| 自定义操作占位符 | `${REPO} ${BRANCH} ${BRANCH_FRIENDLY_NAME} ${REMOTE} ${SHA} ${TAG} ${FILE}` + `$1..$n` 控件值 | `src/ViewModels/ExecuteCustomAction.cs:238-259` |
| 进度/日志 | `Repository.CreateLog(name)` → `ICommandLog`（ViewLogs 窗口）；`Popup.ProgressDescription` | `src/ViewModels/Repository.cs` |
| 构建 | `net10.0`；Release 走 `PublishAot + PublishTrimmed(link)` 单文件；JSON 用 source-gen | `src/SourceGit.csproj:5,22-26`、`src/App.JsonCodeGen.cs` |

**真实场景核对**（`E:\ai_test\onedevproject\demo-project\repos\ISA-367GAA`）：

```
ISA-367GAA
├── SoftPlat   → .gitmodules name="SoftPlat"  url=…/ProjectPlat.git  branch=main
│   └── lib    → .gitmodules name="lib"       url=…/SoftPlat-prebuilt.git
└── RelayCode  → .gitmodules name="RelayCode" url=…/RelayCode.git    branch=main
```

`git submodule status --recursive` 输出 3 条：`RelayCode`、`SoftPlat`、`SoftPlat/lib`。
→ 你说的 "softplan + relay" 实际名是 **`SoftPlat` + `RelayCode`**，**大小写不一致**，匹配必须支持忽略大小写/别名（见 6.1）。

---

## 2. 关键验证实验（PoC，均已在真实 `zzsv:6610` 上跑通）

这些实验决定了方案能不能成立，结论是**全部可行**：

| # | 验证内容 | 结果 |
|---|---|---|
| 1 | **分析阶段零副作用地拿到目标 SHA**：`git ls-remote <url> refs/heads/main` / `--tags` | ✅ 返回 HEAD/main/各 tag 的 SHA，**不需要 clone** |
| 2 | **不检出模式写 gitlink**：`git update-index --add --cacheinfo 160000,<sha>,lib` + 提交 | ✅ `ls-tree` 出现 `160000 commit <sha> lib`；`submodule status` 显示 `-<sha> lib`；工作区**没有** `lib/` 目录 |
| 3 | **检出模式**：`git submodule update --init lib` | ✅ 实体化并 detached 到记录的 gitlink（`## HEAD (no branch)`） |
| 4 | **到指定版本 + 锁定**：`ls-remote` 解析 `v1.0.1` → `checkout --detach` → `git add lib` | ✅ 父仓库 gitlink 由 `67ff48c` 变为 `843d171`，`submodule status` 显示 `(v1.0.1)` |
| 5 | ⚠️ **未检出时递归能否发现下层？** | ❌ **不能**：`submodule status --recursive` 在子模块未初始化时**只输出一层** |
| 6 | **替换方案**：bare 对象缓存 `git init --bare` + `git fetch <url> <sha>` | ✅ 可直接 `show <sha>:.gitmodules` 与 `ls-tree <sha>` 读出**嵌套** submodule 与 gitlink，**全程无工作区** |

> **实验 5+6 是本案最重要的发现**：它决定了"递归 + 不检出"必须引入**裸对象缓存层**，而不能依赖 `git submodule status --recursive`。这也正好解释了你要求的进度顺序为什么必须是"**先初始化，再分析**"。

---

## 3. 语义定稿（先把定义钉死）

### 3.1 8 操作矩阵

目标 `T ∈ {最新, 指定版本}` × 锁定 `L ∈ {否, 是}` × 递归 `R ∈ {否, 是}` = **8**：

| # | 目标 | 及锁定 | 递归 | 作用范围 |
|---|---|---|---|---|
| 1 | 更新到最新 | 否 | 否 | **父自身** + 直接子模块 |
| 2 | 更新到最新 | 是 | 否 | 同上 + 写回直接子模块 gitlink |
| 3 | 更新到最新 | 否 | 是 | 父自身 + 子模块及**所有下层** |
| 4 | 更新到最新 | 是 | 是 | 同上 + **自底向上**逐层写回 gitlink |
| 5 | 到指定版本 | 否 | 否 | 同 1，目标改为指定 rev |
| 6 | 到指定版本 | 是 | 否 | 同 2 |
| 7 | 到指定版本 | 否 | 是 | 同 3 |
| 8 | 到指定版本 | 是 | 是 | 同 4 |

### 3.2 术语精确定义

- **"所有更新含父本身"**：任何"更新"都对**父仓库自身**执行 `fetch` + 快进到其当前分支上游最新（策略可配：仅 fetch / 快进 / pull）。
- **"更新到最新"（对子模块）**：
  - `.gitmodules` 有 `branch` → 该 branch 的远端最新；
  - 否则 → 远端默认分支（`HEAD`）最新。
  - 实现：`git ls-remote` 求 SHA（分析阶段即可预知，零副作用）。
  - 语义对齐 `git submodule update --remote`，但**更可控**且可预演。
- **"到指定版本"**：rev 可为 tag / branch / SHA。分析阶段用 `ls-remote` 解析为 SHA；若用户直接给 SHA 则原样使用。
- **"及锁定"**：把**父仓库 index** 中该子模块 path 的 gitlink 写为目标 SHA。
  - **提交策略（已确认）：自动提交，但不 push。**
  - 递归时**自底向上**：先把最深层锁定进其直接父仓库并提交，逐层向上，最后锁到最外层父仓库。
  - 提交完成后弹出"待推送"检查提示，由你人工 push（见 6.6）。
- **"递归"**：子模块及其所有下层（孙、曾孙…），由裸对象缓存层递归解析 `.gitmodules` 得出。

---

## 4. 整体架构

新增独立命名空间 `SourceGit.Batch`，**与 UI 解耦**：

```
SourceGit.Batch
├── Analysis
│   ├── BatchRequest        用户意图：仓库集合 / 子模块 name 集合 / 操作# / 目标rev / 递归 / 检出模式 / tag策略
│   ├── BatchPlanner        ★纯分析、零副作用★ 产出 BatchPlan
│   └── BatchPlan           预演结果：逐项 预期动作 + 前/后 SHA + 跳过原因 + 风险
├── Runtime
│   ├── ObjectCache         裸对象缓存池（不检出模式递归分析的基础）
│   ├── BatchExecutor       按计划执行；仓库级失败隔离；阶段化进度上报
│   ├── Snapshot            执行前快照（父 HEAD/分支/各 gitlink 旧值/子模块 HEAD）
│   ├── Rollback            仅回滚失败仓库
│   ├── BatchVerifier       执行后重算并比对 实际 vs 预期
│   └── PushPrompt          锁定提交后的"待推送"检查提示（人工 push）
├── Tagging
│   ├── VersionParser       解析最新 tag → (major,minor,patch,prefix,suffix)
│   └── VersionBumper       小/中/大 +1 三候选 + 冲突检测
└── BatchReport             成功/失败/跳过 汇总 + 验证结论 + 回滚结论（可导出 JSON/MD）
```

**核心原则**：`BatchPlanner` 与 `BatchExecutor` **共用同一套动作推导逻辑**，保证"展示的预期"与"实际执行"一致；`BatchVerifier` 用同一逻辑再算一遍，与执行后的事实比对。

---

## 5. 执行模型：从 UI 到 git

### 5.1 阶段与进度（对齐你要求的"单进度通知"）

```
[1/5] 准备计划    解析选中仓库/子模块 → 定位 .gitmodules name → 构建 仓库×子模块 目标集
[2/5] 逐仓库初始化  fetch 父仓库；构建/更新裸对象缓存（递归所需）
[3/5] 分析预演     ls-remote 解析目标 SHA → 递归展开嵌套层 → 生成 BatchPlan（表格）
        └─ 在此暂停，展示预期结果（含 tag 三候选），等待你确认
[4/5] 执行         按 自底向上 顺序：更新 → 锁定(提交) → (可选) 打 tag
[5/5] 验证与汇总   重算实际 SHA 与预期比对 → 成功/失败/跳过 → 回滚失败仓库 → 报告
        └─ 若本次产生了锁定提交：弹出「待推送」提示，列出各仓库新提交，你检查后人工 push
```

- 进度载体：新增 `BatchJob`（ObservableObject）承载总进度、当前仓库、当前阶段；
  - 每个仓库的实际 git 输出仍写进 `Repository.CreateLog(...)`，可在 ViewLogs 里下钻；
  - 顶层只发**一条**汇总通知（成功/失败/跳过计数 + 可展开详情）。

### 5.2 失败隔离

- **仓库间并行、仓库内串行**（避免同一仓库 index.lock 争用）。
- 每个仓库独立 try/catch，异常只影响该仓库，标记 `Failed` 并记录消息，继续下一个。
- 预检已判定不可执行的项标记 `Skipped`（如：子模块有未提交改动且策略=保护、目标 SHA 不存在、仓库只读等）。

### 5.3 回滚（仅失败仓库）

`Snapshot` 记录：父仓库 `HEAD` sha + 当前分支 + 每个相关 gitlink 的旧值 + 各子模块 `HEAD` sha 与是否 detached。

失败回滚序列：
1. 恢复 index：`git update-index --cacheinfo 160000,<旧sha>,<path>`
2. 父仓库回到执行前：`git reset --hard <父HEAD>`（若已产生批量 commit，这一步会丢弃它 —— 这正是"回滚"的意图）
3. 子模块回到旧 SHA：`git -C <sub> checkout --detach <旧sha>`（仅在检出模式下）

> 因为**默认不 push**，回滚始终安全。一旦你人工 push 了某仓库，该仓库即失去回滚能力，报告与提示框中会显式标注。

---

## 6. 关键技术点逐个击破

### 6.1 按 `.gitmodules name` 跨仓库匹配

- **索引构建**：对每个选中仓库跑增强版 `QuerySubmodules`（新增 `Name`），得到 `name → 多个 (repo, path, depth, parentChain)`。
- **身份标识**：`(仓库绝对路径, 子模块相对路径)` 作为唯一键 —— 因为**同名 name 可能出现在不同层**（如 `lib` 只在 `SoftPlat` 内层），仅凭 name 不足以定位。
- **匹配策略（可配，默认②）**：
  1. 严格相等（区分大小写）
  2. **忽略大小写**（默认，解决 `softplan` vs `SoftPlat`）
  3. 名称包含 / 路径结尾匹配
  4. 正则
- **改动点（极小）**：`Models/Submodule.cs` 增加 `Name`；`Commands/QuerySubmodules.cs` 在 `ModuleInfo` 回填时把 name 写入。

### 6.2 递归展开（含不检出模式）★

因实验 5，**不依赖** `submodule status --recursive`。改为：

```
展开(url, rev):
   ensureFetched(url, rev)            # 裸缓存，无工作区
   tree = ls-tree(rev)                # 找 160000 gitlink
   mods = show(rev, ".gitmodules")    # 拿 name/path/url/branch
   for each gitlink: 展开(childUrl, childSha)   # 深度优先
```

- `ObjectCache`：按 url 归一化后落在缓存目录的 **bare 仓库**（`git init --bare` + `git fetch <url> <sha>`）。
- 可用 `--filter=blob:none` 部分克隆进一步降低开销。
- **缓存预热**正好对应进度阶段 `[2/5] 逐仓库初始化`。

### 6.3 检出 / 不检出 双模式

| 模式 | 子模块工作区 | 更新实现 | 适用 |
|---|---|---|---|
| **检出** | 实体化 | `submodule update --init [--recursive]`；指定版本用 `fetch` + `checkout --detach <sha>` | 需要编译/查看代码 |
| **不检出** | 不创建目录 | `ls-remote` 求 SHA + `update-index --cacheinfo 160000,<sha>,<path>` | 只要"锁定版本关系"、CI/元数据维护，**秒级且省盘** |

→ 完全满足你"想全部检出、甚至不检出，两种都能完成更新与锁定"的要求（实验 2/3 已验证）。

> ⚠️ **嵌套层的唯一例外**：当选中集合包含**第 2 层及更深**的子模块时，为了让深层 gitlink 能被写入，它的**中间容器必须存在为本地仓库**。因此即便在"不检出"模式下，**只有那些"存放更深选中项"的中间容器会被初始化**；被选中的叶子子模块工作区**仍然不会被创建**。
> 扁平选择（只选第 1 层，例如 `b` + `c`）完全不受影响 —— 不检出模式下依旧一个工作区都不建。

### 6.4 锁定后打 tag + 版本自增（已确认）

- **base 版本**：`QueryTags` 取该父仓库全部 tag → 按可配 pattern 解析 → 语义化排序取最大。
  - pattern 默认：`^[vV]?` + 三段数字（形如 `v1.2.3`）。
  - 排序默认按**语义化版本号最大**（`v1.10.0 > v1.9.0`），可切换为创建时间。
- **bump 级别由你显式选中**：位数对应 `major.minor.patch` ——
  - **大+1** → 第 1 位 +1（`x+1.0.0`）
  - **中+1** → 第 2 位 +1（`x.y+1.0`）
  - **小+1** → 第 3 位 +1（`x.y.z+1`）
- **分析阶段把三种候选新 tag 并列展示，界面提示你选中其中一种后再执行；不替你默认决定。**
- **是否打 tag 本身可选**：tag 开关**默认关闭**；不打 tag 也能正常完成"更新 + 锁定"。
- **范围：tag 只打在最外层父仓库上。** 递归时中间层只提交 gitlink，**不**各打自己的 tag。
- **冲突**：若候选新 tag 已存在 → 标红并阻止执行。
- **实现**：复用 `Commands.Tag.AddAsync`；annotated/lightweight 可选、message 支持模板（如 `batch: update {submodules} @ {date}`）。

### 6.5 执行前分析 → 执行后验证

- `BatchPlan` 表格列：`仓库 | 子模块 name | path | 层级 | 当前 SHA | 目标 SHA | 动作 | 预检结论 | 跳过原因`
- 执行后用同一逻辑重算，逐项比对：
  - 检出模式比对子模块 `rev-parse HEAD`；
  - 不检出模式比对 `ls-tree` 中 gitlink；
  - 父仓库比对目标分支是否快进到预期 SHA；
  - tag 比对是否创建成功且指向正确 commit。
- 差异即为**验证失败**，进入报告并（可选）触发该仓库回滚。

### 6.6 锁定提交后的"待推送"检查提示（已确认）

锁定会**自动提交但不 push**。执行结束、验证通过后，若有锁定提交产生，**必须弹出一个检查提示**，把控制权交回给你：

- **列出每个仓库的新提交**：仓库名 / 分支 / 新 commit SHA(短) / subject / 本次改动的 gitlink 列表（`path: 旧SHA → 新SHA`）。
- **提供操作**：
  - `查看详情` —— 打开该仓库的 commit 详情（复用 SourceGit 现有提交详情视图）；
  - `推送选中仓库` —— **需你手动点击**，逐仓库串行 push（不自动、不静默）；
  - `稍后` —— 关闭提示，提交留在本地，由你后续在 SourceGit 里正常推送。
- **安全联动**：
  - 未 push 的仓库仍处于"可安全回滚"状态；一旦你 push，该仓库回滚能力失效 → 提示框里对已 push 的仓库**显式标注"已推送，不可回滚"**。
  - 若某仓库提交失败，该仓库进入 `Failed` 并回滚，**不会**出现在待推送列表。

---

## 7. UI 方案（最小侵入）

| 位置 | 改动 | 侵入度 |
|---|---|---|
| `Views/Welcome.axaml` 仓库树 | `SelectionMode="Single"` → `Multiple`，`SelectedItem` → `SelectedItems` | 中（需同步改 `.axaml.cs` 中的取值逻辑） |
| 仓库树右键菜单 | 新增"批量操作…"（选中 ≥1 个仓库时可见）+ "全部仓库"入口 | 小（新增菜单项） |
| `Views/SubmodulesView.axaml` | 两个模板的 `SelectionMode` → `Multiple` | 小 |
| 新增 `Views/BatchOperation*.axaml` | 向导：①选仓库 ②选子模块 ③选操作/目标/检出/tag开关 ④**分析预览（含 tag 三候选）** ⑤执行进度 ⑥结果汇总 + 待推送提示 | 新文件，不改旧文件 |
| `Resources/Locales/*.axaml` | 新增文案（zh_CN 等） | 小 |

> 向导 ④ 是硬性要求"先分析展示预期结果再执行"的落点；⑥ 承载汇总、回滚结果与人工 push 入口。

---

## 8. 上游兼容策略

1. **以"新增文件"为主**：`SourceGit.Batch/*` 全新命名空间；UI 向导全新文件。
2. **对既有文件的改动收敛到 4 处**（每处都极小、易 rebase）：
   - `Models/Submodule.cs`（+`Name`）
   - `Commands/QuerySubmodules.cs`（回填 `Name`）
   - `Views/Welcome.axaml(.cs)`（仓库树多选 + 菜单入口）
   - `Views/SubmodulesView.axaml`（多选）
3. **JSON source-gen 必须同步**：`App.JsonCodeGen.cs` 是 AOT 裁剪前提，批处理若需持久化配置/报告，必须注册类型，否则 Release AOT 下运行期报错。
4. **分支与提交策略**：在 fork 上开长期分支 `feature/batch-operations`，按阶段拆小 commit（Planner / Executor / UI / Tagging 各自独立），便于上游升级时 `cherry-pick` 或 rebase。
5. **交付形态（已确认：仅 GUI 集成）**：不新增 CLI。`SourceGit.Batch/*` 作为纯内核库直接由 GUI 向导调用；"先分析后执行"由向导界面天然保证（预览页不确认就不进入执行阶段）。
   - 代价：无法脱离 GUI 运行。若日后需要，内核是解耦的，补一个 console 壳即可。

---

## 9. 风险清单

| # | 风险 | 影响 | 缓解 |
|---|---|---|---|
| R1 | **本机未安装 .NET 10 SDK** | **无法构建**，一切实施受阻 | 阶段 0 安装（已在进行） |
| R2 | `depends/AvaloniaEdit` 是 submodule，浅克隆后为空 | 编译失败 | `git submodule update --init --recursive`（已在进行） |
| R3 | AOT + Trim `link` 模式，新增反射/JSON 可能被裁掉 | Release 崩溃 | 同步 `App.JsonCodeGen.cs`；用 `TrimmerRootAssembly` |
| R4 | 不检出模式下 `update-index` 不校验对象存在性 | 可能记录一个"远端没有的 SHA" | 分析阶段一律先 `ls-remote` 解析校验；只接受能解析到的 SHA |
| R5 | 递归 + 不检出需缓存中间仓库 | 首次耗时/占盘 | 部分克隆 `--filter=blob:none`；缓存复用 |
| R6 | 父仓库有未提交改动 / 子模块脏 | 更新或回滚误伤用户工作 | 预检标记 → 默认 `Skipped`，需显式确认才继续 |
| R7 | 多仓库并行触发 `index.lock` 争用 | 随机失败 | 仓库级并行、仓库内串行；失败重试一次 |
| R8 | 已 push 的操作无法回滚 | 数据不一致 | 默认不 push；由人工在提示框中确认后 push |
| R9 | 同一 name 在多层出现 | 误操作错误层级 | 用 `(仓库, 相对路径)` 唯一键；UI 显示层级路径 |
| R10 | 上游大改导致 rebase 冲突 | 维护成本 | 新增文件为主 + 改动点收敛 + 分阶段 commit |
| R11 | 预览的"预计提交数"在"父仓库切到指定版本"时可能**偏大** | 预览与实际不一致 | ✅ **已修**：① 锁定提交的**向上传播**计入 `Recount`；② `BatchPlanner` 现在**按父仓库的目标版本 tree 重建子模块基线**（`IBatchTreeReader`），因此"目标版本里不存在的子模块"根本不会进入计划 —— 实测"预计 1 个提交"= 实际 1 个 |
| R12 | 递归只在**记录提交**上展开嵌套层 | 更新后**新出现**的嵌套子模块被静默漏掉 | ✅ **已修**：`ExpandTargetDescendantsAsync` 在每个计划项的目标提交上重新读取 tree，补上新增的下层 |
| R13 | 嵌套容器在**记录提交**上创建提交 | 外层 gitlink 指向的提交**不含**请求的目标版本 → 执行后验证失败 | ✅ **已修**：需要接收提交的中间容器**先切到目标版本**（检出与不检出两种模式都适用；叶子子模块在不检出模式下仍不实体化） |
| R14 | `BatchSnapshotBuilder` **从不读取 tags** | `VersionBumper.Latest` 恒为 null → 永远不产生 tag 计划 → **"锁定后打 tag"从界面上完全无法使用** | ✅ **已修**：快照现在读取 tag（名称+创建时间）与本地 refs；并把承诺"空=最新"的输入框占位文案改为"指定版本时必填" |

---

## 10. 已确认决策

| # | 决策 | 结论 |
|---|---|---|
| **Q1** | "及锁定"是否自动提交父仓库？ | ✅ **自动提交，但不 push**；提交后**弹出提示供你检查**，确认后由你**人工 push** |
| **Q2** | 递归锁定时每层父仓库是否都提交？ | ✅ **每层都提交**（自底向上逐层），否则中间层 gitlink 不固定 |
| **Q3** | 打 tag 的范围 | ✅ **只打在最外层父仓库**；且**"是否打 tag"是可选开关，默认关闭** |
| **Q4** | 最新 tag 判定 + bump 级别 | ✅ 界面把「小+1 / 中+1 / 大+1」**三种候选并列展示，提示你显式选中**一种后才执行；不默认替你决定 |
| **Q5** | 交付形态 | ✅ **仅 GUI 集成**，不新增 CLI |
| **Q6** | .NET 10 SDK | ✅ **已同意安装并开始实施** |

以下为仍按默认执行、如你有异议请随时叫停的次要项：

| # | 事项 | 当前默认 |
|---|---|---|
| D1 | "当前最新 tag"排序 | 语义化版本号最大（`v1.10.0 > v1.9.0`）；可切换为创建时间 |
| D2 | tag pattern / 预发布后缀 | 默认匹配 `v` + 三段数字；`-rc1` 之类默认剥离，可配 |
| D3 | "更新到最新"对子模块 | 跟随 `.gitmodules` 的 `branch` 远端最新（对齐 `submodule update --remote`） |
| D4 | 执行中是否 push | 不自动 push；仅在你确认的提示框中人工推送 |
| D5 | 检出模式是否支持部分子模块 | 支持，选中集合即检出集合 |
| D6 | name 匹配默认策略 | 忽略大小写（解决 `softplan` vs `SoftPlat`） |
| D7 | 脏工作区/子模块的处理 | 预检标记 `Skipped`，需显式确认才继续 |

---

## 11. 分阶段实施计划

| 阶段 | 内容 | 产出/验收 |
|---|---|---|
| **P0 环境** ✅ | 装 .NET 10 SDK；修复 `depends/AvaloniaEdit` 子模块；Debug 构建通过 | ✅ 已完成：SDK 10.0.404；构建 0 警告 0 错误 |
| **P1 地基** ✅ | `Models/Submodule` +`Name`；`QuerySubmodules` 回填；`SourceGit.Batch` 领域模型 + `BatchPlanner`（**零副作用**） | ✅ 已完成：19 项检查全部通过（对真实 demo 服务器） |
| **P2 内核** ✅ | `BatchSnapshotBuilder` / `BatchObjectCache` / `BatchExecutor`（失败隔离）/ `Rollback` / `BatchVerifier` | ✅ 19 + 33 + 20 + **144** 项全通过（含嵌套 `top→mid→inner`） |
| **P3 多选** ✅ | 仓库树多选 + 批量入口菜单 + 选择解析逻辑；子模块侧栏多选待做 | ✅ 解析 12 项通过；交互行为已与 Avalonia 源码核对确认 |
| **P4 向导** 🔶 | 向导已接通：仓库 / 名称多选 / 8 操作 / 检出模式 / tag 级别 / 两种版本指定 → **分析预览** → 执行 → 结果 → **人工推送** | ✅ 构建 + **无头运行时验证**（XAML 加载、资源解析、模板应用 5 checkbox/9 button、`SelectionMode` 实测为 Multiple、弹窗 VM→View 映射）；**视觉美观与交互手感仍需目视** |
| **P5 Tag** ✅ | `VersionParser` / `VersionBumper` / 三候选预览 / 由你选中小-中-大 / 打 tag（含冲突检测） | ✅ 已完成：33 项检查全通过；tag 只落最外层父仓库 |
| **P6 检出开关** ✅ | 检出/不检出双模式接入（PoC 已验证） | ✅ 已并入 **184 项**封闭 fixture 扫描（8 操作 × 2 模式，含嵌套） |
| **P7 兼容交付** 🔶 | ✅ 已推送到 `echolinlc/SourceGit-submodule`（`master` 镜像上游 + `feature/batch-operations` 5 个提交）；兼容性文档待补 | ✅ 远端 refs 与本地一致，已核验发布内容含全部 `src/Batch/*` 与向导 |

**验证基线**：全程用 `E:\ai_test\onedevproject\demo-project\repos\ISA-367GAA`（SoftPlat + RelayCode + 嵌套 lib）作为验收场景，并覆盖"不检出"路径。

---

## 12. 界面与操作流程（逐步说明）

### 12.1 界面位置（对应现有源码）

SourceGit 的窗口结构：`Launcher`（主窗口）→ `LauncherTabBar`（顶部标签）→ `LauncherPage`（标签内容）→ `WelcomeToolbar` + `Welcome`。
**仓库树就在 `Welcome` 页里**（`Welcome.axaml` 的 `<!-- Repository Tree -->`）。

```
┌─ SourceGit 主窗口 (Launcher) ────────────────────────────────────────────┐
│ [仓库管理] [repo-A] [repo-B] …            ← LauncherTabBar（标签）        │
├──────────────────────────────────────────────────────────────────────────┤
│  ┌── 仓库管理页 (Welcome) ─────────────────────────────────────────────┐  │
│  │            🔍 搜索仓库…                                             │  │
│  │  ┌────────────────────────────────────────────────────────────┐    │  │
│  │  │ ▼ 📁 平台组                                                │    │  │
│  │  │      📦 ISA-367GAA        ← Ctrl / Shift 多选这里           │    │  │
│  │  │      📦 ProjectPlat                                        │    │  │
│  │  │      📦 RelayCode                                          │    │  │
│  │  │   📦 SoftPlat-prebuilt                                     │    │  │
│  │  └────────────────────────────────────────────────────────────┘    │  │
│  │        ▲ 右键 → 「批量操作…」 / 「全部仓库批量操作…」               │  │
│  └────────────────────────────────────────────────────────────────────┘  │
└──────────────────────────────────────────────────────────────────────────┘
```

**三个入口**（都在同一个右键菜单里）：

| 入口 | 触发方式 | 作用范围 |
|---|---|---|
| **E1 多选仓库批量** | 仓库树里 `Ctrl+点击` 多个 → 右键 → 「批量操作…」 | 选中的若干个仓库 |
| **E2 全部仓库批量** | 右键任意位置（不选也可）→ 「全部仓库批量操作…」 | 当前仓库树里所有仓库 |
| **E3 分组批量** | 右键一个**分组**节点 → 「批量操作…」 | 该分组下所有仓库（递归） |

另有一个**可选**的补充入口（第二阶段做）：
在某个仓库页左侧边栏的 `Submodules` 分组里多选子模块 → 右键 → 「对选中子模块批量操作」——但它只作用于**当前这一个仓库**，不能跨仓库，所以主力仍是 E1/E2。

### 12.2 多选操作方式

- `Ctrl + 点击` —— 逐个加选 / 取消
- `Shift + 点击` —— 从上次点到的位置连选一段
- 分组节点（非仓库）单独点选不产生操作对象；右键分组 = 对组内全部仓库
- 向导 Step 1 里再提供「全选 / 全不选 / 反选」，避免手点很多个

> ✅ **已实施，并与 Avalonia 源码核对**（`SelectingItemsControl.UpdateSelection` + `SelectionMode`，11.3 分支）：
> `SelectionMode="Multiple"` 是 `0x01`，**不包含** `Toggle`(`0x02`)。源码中
> `toggle = toggleModifier || mode.HasAllFlags(SelectionMode.Toggle)`，因此无修饰键单击走 `Selection.Clear(); Selection.Select(index)`
> —— 即**单击仍是单选，与上游行为完全一致**；`Ctrl+单击` 加选/取消，`Shift+单击` 范围选，
> **右键已选中项会保持多选**（正是批量操作所需）。所以**不需要手写修饰键逻辑**。

### 12.3 向导六步（弹出窗口）

```
Step 1 选仓库 ──▶ Step 2 选子模块 ──▶ Step 3 选操作 ──▶ Step 4 分析预览 ──▶ Step 5 执行 ──▶ Step 6 汇总
                                                          （必须你确认）（进度）（+人工push）
```

**Step 1 · 选仓库**
```
┌─ 批量操作 · 1/4 选择仓库 ────────────────────────────────────────────┐
│ 共 6 个仓库，其中 4 个含子模块          [全选] [全不选] [反选]      │
│ ┌──────────────────────────────────────────────────────────────────┐ │
│ │ ☑ ISA-367GAA      main   ● 有子模块(SoftPlat, RelayCode)         │ │
│ │ ☑ ProjectPlat     main   ● 有子模块(lib)                         │ │
│ │ ☑ RelayCode       main   ○ 无子模块                              │ │
│ │ ☐ SoftPlat-prebuilt main ○ 无子模块                              │ │
│ └──────────────────────────────────────────────────────────────────┘ │
│                                                   [取消] [下一步 ▶]  │
└──────────────────────────────────────────────────────────────────────┘
```

**Step 2 · 选子模块（按 `.gitmodules` name，跨仓库聚合）**
```
┌─ 批量操作 · 2/4 选择子模块 ──────────────────────────────────────────┐
│ 🔍 搜索名称…         匹配方式: [忽略大小写 ▾]                        │
│ ┌──────────────────────────────────────────────────────────────────┐ │
│ │ ☑ SoftPlat    出现在 2 个仓库 / 第 1 层   ▸ 展开                  │ │
│ │ ☑ RelayCode   出现在 1 个仓库 / 第 1 层   ▸ 展开                  │ │
│ │ ☐ lib         出现在 1 个仓库 / 第 2 层   ▸ 展开                  │ │
│ └──────────────────────────────────────────────────────────────────┘ │
│ 展开后可见：SoftPlat → ISA-367GAA/SoftPlat、ISA-367GAB/SoftPlat …    │
│                                         [◀ 上一步] [下一步 ▶]        │
└──────────────────────────────────────────────────────────────────────┘
```
> 列显示"出现在几个仓库 / 第几层"，因为**同名可能在不同层**；身份键是 `(仓库, 相对路径)`，不是单纯 name。

**Step 3 · 选操作（8 矩阵 + 模式开关）**
```
┌─ 批量操作 · 3/4 选择操作 ────────────────────────────────────────────┐
│ 目标:   (•) 更新到最新                                               │
│         ( ) 到指定版本  [ v1.0.3            ▾ ] (tag/branch/SHA)     │
│                                                                      │
│ 选项:   [☑] 及锁定（把更新的 SHA 写回父仓库 gitlink 并提交，不 push）│
│         [☑] 递归（子模块及其所有下层）                               │
│                                                                      │
│ 检出:   (•) 检出（拉取子模块工作区）  ( ) 不检出（只更新 gitlink）   │
│                                                                      │
│ 打 tag: [☐] 锁定后打 tag（默认关闭）                                 │
│         └ 开启后，在下一步会列出「小+1 / 中+1 / 大+1」三候选供你选   │
│                                                                      │
│ 脏工作区: [☐] 允许在脏仓库上继续（默认否，脏仓库将被跳过）           │
│                                         [◀ 上一步] [分析 ▶]          │
└──────────────────────────────────────────────────────────────────────┘
```
> 「分析 ▶」只做**零副作用**的计算，不碰任何仓库。

**Step 4 · 分析预览（关键页 —— 先看预期，再决定执行）**
```
┌─ 批量操作 · 4/4 分析预览 ────────────────────────────────────────────┐
│ 汇总: 3 个仓库 / 5 个子模块项 / 预计产生 3 个提交 / 跳过 1 项        │
│ ┌──────────────────────────────────────────────────────────────────┐ │
│ │ 仓库         项目            层级  当前SHA   目标SHA    动作 预检 │ │
│ │ ISA-367GAA   (父自身)         —    618212e→  a1b2c3d   快进  ✓   │ │
│ │ ISA-367GAA   SoftPlat         1    a674987→  1a18883   更新  ✓   │ │
│ │ ISA-367GAA   SoftPlat/lib     2    f0e1d2c→  90b6891   更新  ✓   │ │
│ │ ISA-367GAA   RelayCode        1    76a9406→  76a9406   无变化 ○   │ │
│ │ ProjectPlat  lib              1    cda9772→  90b6891   更新  ⚠   │ │
│ │   └ 跳过原因: ProjectPlat 工作区有未提交改动                         │ │
│ └──────────────────────────────────────────────────────────────────┘ │
│ ── 打 tag（最外层父仓库）──────────────────────────────────────────── │
│ ISA-367GAA   当前最新 tag: v1.0.2                                     │
│   ( ) 小+1 → v1.0.3    (•) 中+1 → v1.1.0    ( ) 大+1 → v2.0.0        │
│   ⚠ v1.0.3 已存在（若选小+1 将被阻止）                               │
│                                                                      │
│              [◀ 上一步] [重新分析] [执行 ▶  (需先选定 tag 级别)]     │
└──────────────────────────────────────────────────────────────────────┘
```
**这个页面就是"所有操作要先分析和展示预期结果后才执行"的落点**；未选定 tag 级别（当开启打 tag 时）时「执行」按钮保持禁用。

**Step 5 · 执行进度（单进度通知）**
```
┌─ 批量操作 · 执行中 ──────────────────────────────────────────────────┐
│ [3/5] 分析完成 → 执行中     ████████████░░░░░░░░  62%                │
│ 当前: ISA-367GAA / SoftPlat/lib  (自底向上锁定)                      │
│ 阶段: 准备计划 ✓ → 逐仓库初始化 ✓ → 分析 ✓ → 执行… → 验证           │
│ ──────────────────────────────────────────────────────────────────── │
│ ▸ 详细日志（可折叠，内容同步写入该仓库的 ViewLogs）                  │
│   $ git -C … fetch origin 1a18883…                                   │
│   $ git update-index --cacheinfo 160000,1a18883…,SoftPlat           │
│   $ git commit -m "batch: lock SoftPlat"                             │
│                                                       [取消]         │
└──────────────────────────────────────────────────────────────────────┘
```

**Step 6 · 结果汇总 + 人工 push**
```
┌─ 批量操作 · 完成 ────────────────────────────────────────────────────┐
│ ✅ 成功 2 仓库   ❌ 失败 0   ⏭ 跳过 1                                │
│ 验证: 5/5 项与预期一致                                               │
│ ── 已产生的提交（待推送）────────────────────────────────────────── │
│ ┌──────────────────────────────────────────────────────────────────┐ │
│ │ ☑ ISA-367GAA  main  a1b2c3d  batch: update SoftPlat,RelayCode     │ │
│ │      SoftPlat: a674987 → 1a18883                                 │ │
│ │      SoftPlat/lib: f0e1d2c → 90b6891                             │ │
│ │      ➕ tag v1.1.0 已创建                                         │ │
│ │ ☑ ProjectPlat main  d4e5f6a  batch: update lib                    │ │
│ └──────────────────────────────────────────────────────────────────┘ │
│ [查看详情] [推送选中仓库（需人工确认）] [稍后]      [导出报告]       │
│ ⓘ 未推送的仓库仍可安全回滚；推送后该仓库不可回滚                     │
└──────────────────────────────────────────────────────────────────────┘
```
> **推送永远由你手动点击触发**（逐仓库串行），符合"自动提交不 push、弹出提示检查后人工 push"。

### 12.4 你的要求 → 界面落点对照

| 你的要求 | 落在哪里 |
|---|---|
| 多选仓库（Ctrl+点击） | 12.1 的 **E1**；仓库树 `SelectionMode` 改多选 |
| "全部仓库"入口 | 12.1 的 **E2** |
| 按 `.gitmodules` name 跨仓库匹配 | **Step 2** 的名称列表（忽略大小写，展开可见所在仓库与层级） |
| 同时多选多个子模块（如 SoftPlat + RelayCode） | **Step 2** 多选 |
| 8 操作矩阵 | **Step 3**：目标 × 及锁定 × 递归 |
| 所有"更新"含父本身 | **Step 4** 预览表第一行 `(父自身)` 显式列出 |
| "及锁定" = 锁到更新后 gitlink | **Step 3** 文案 + **Step 4** 的 gitlink 变化 + **Step 5** 的 `update-index`/`commit` |
| 递归 = 子及所有下层 | **Step 3** 递归开关；**Step 4** 展示 `SoftPlat/lib` 这类第 2 层 |
| 检出 / 不检出都要能完成更新锁定 | **Step 3** 检出模式单选 |
| 锁定后打 tag + 自动增子版本（小/中/大+1） | **Step 3** tag 开关 + **Step 4** 三候选并列、**由你选中** |
| 失败隔离 + 汇总（成功/失败/跳过） | **Step 5** 单仓库异常不影响其他；**Step 6** 计数 |
| 回滚失败仓库 | **Step 6** 失败项旁显示回滚结果 |
| 点击后即时进度（准备计划→逐仓库初始化→分析→执行，单进度通知） | **Step 5** 的阶段条与单一进度条 |
| 先分析展示预期结果再执行 | **Step 4**（独立预览页，"执行"按钮受控） |
| 执行后验证结果 | **Step 5 末 → Step 6** 的"验证: N/N 项与预期一致" |
| 锁定后人工 push | **Step 6**「推送选中仓库」按钮 |

---

### 12.5 「到指定版本」的版本指定方式（已确认）

为了避免"每个仓库都要逐个选子模块版本"，默认采用**按名称统一**；同时保留逐个分开设置。

Step 3 的「版本指定」区提供三种方式：

| 方式 | 说明 | 适用 |
|---|---|---|
| **① 按名称统一（默认）** | 一个 `.gitmodules name` **只填一次版本**，自动套用到**所有含该名称的仓库**。表格按 name 分组，显示 `覆盖的仓库 / 远端仓库 / 统一版本` | 绝大多数情况 —— 这正是"同名子模块统一更新" |
| **② 逐项指定** | 每个 `(仓库, 子模块)` 各填各的版本 | 需要精细控制、各仓库确实要用不同版本时 |
| **③ 逐仓库覆盖（方式①内部）** | 默认**继承**统一版本；只有需要例外的那一行改掉即可，其余继续继承 | 个别仓库要偏离统一版本 |

**父仓库自身单独一段（B 区）**，因为它不是子模块：
- 「统一一个版本套用到所有父仓库」—— 填分支名（如 `main`）最省事；
- 或「逐仓库指定」—— 各仓库 tag 往往不同名（`parent-a` 用 `v1.x`、`parent-b` 用 `v2.x`）。

**安全兜底**：当**同名 ≠ 同远端**（同一个 name 在不同仓库指向不同 URL）时，预览页会把解析失败的那一行**单独标红**，并允许只对那一行覆盖 —— 你不需要事先知道哪些仓库的 URL 不一致。

**效果**：填写 2 个子模块名称 + 1 个父版本 → 自动展开为 **5 个对象 / 2 个仓库**，无需逐仓库点击。

> 配套设计图：`docs/mockups/08`、`09`（逐项指定）、`10`、`11`（按名称统一 + 展开结果）。

---

## 附录 C：交付记录（P7）

交付仓库：https://github.com/echolinlc/SourceGit-submodule

| ref | 提交 | 说明 |
|---|---|---|
| `master` | `197646f` | 上游 v2026.25 基线镜像 |
| `feature/batch-operations` | `1a17933` | 本特性 5 个提交（见下） |

提交划分（便于日后 rebase / cherry-pick）：

```
7d6ad87 refactor(batch): move the 8-operation mapping into the kernel and verify it
4913b3b feat(batch): manual push step for the lock commits
1a17933 feat(batch): per-item version mode alongside per-name
24bca58 feat(welcome): multi-select repositories and batch operation entries
25f0630 feat(batch): add the batch operation wizard
01b92d8 feat(batch): add the SourceGit.Batch kernel
75d6615 feat(submodule): expose the .gitmodules name on Models.Submodule
197646f Merge branch 'release/v2026.25'   ← 上游基线
```

**上游兼容性实测**：抓取上游 `master` 后，`origin/master` 仍等于基线 `197646f`（领先 0 个提交），
即当前分支**已经站在最新上游之上**，rebase 是空操作。改动面统计：

| 类别 | 数量 | 行数 |
|---|---|---|
| **新增文件**（零冲突风险） | 18 | +3,793 |
| 修改的上游文件 | **6** | **+123 / −2** |

> ⚠️ **本机网络注意事项**（踩过的坑，供复现参考）：
> ① 一次性 `git fetch --unshallow` / 直接 `git push` 94 MB 历史都会 `early EOF` / `remote end hung up`；
> ② 解法是**分块传输**：用 `git fetch --deepen=200` 循环补齐历史，用临时 ref 分 14 批推送累积对象，
>    最后再推目标分支（对象已在远端，最后一步只需 2 秒）。
> ③ 浅克隆**无法推送**（远端 `index-pack` 报 `did not receive expected object`），必须补齐完整历史。

---

## 附录 D：验证套件（全部自封闭）

六个套件共 **309 项检查**，**全部不再依赖任何外部服务** —— 已实测：把 demo 服务器停掉后逐个运行，仍然全绿。

| 套件 | 检查数 | 覆盖 |
|---|---|---|
| P1 | 19 | 跨仓库按 name 匹配、忽略大小写、逐项/按名版本、递归选择、`CanExecute` 门禁 |
| P5 | 33 | tag 小/中/大自增、语义排序、预发布、冲突检测、端到端打 tag |
| P6 | 184 | **8 操作矩阵 × 检出/不检出**，含目标版本才出现的嵌套层 |
| P7 | 20 | 嵌套 fixture（top→mid→inner）、相对 URL 解析、INI 解析 |
| P8 | 14 | 选择解析 E1/E2/E3、8 操作工厂双射 |
| P10 | 39 | **无头运行时 UI**：XAML 加载/资源解析/模板应用/SelectionMode 实测、向导端到端、真实渲染截图 |

> 自动化无法覆盖的只剩**视觉美观与交互手感** —— 需要人来看。
> 渲染截图见 `docs/screenshots/`（由 P10 每次运行重新生成）。

**踩过的环境坑（供复现参考）**：
1. 一次性 `git fetch --unshallow` / 直推 94 MB 会 `early EOF` / `remote end hung up` → 用 `--deepen` 分块 + 临时 ref 分批推送；
2. 浅克隆**无法推送**（远端 `index-pack` 报 `did not receive expected object`）；
3. demo 服务器的 OneDev 沙箱在**物理内存仅剩 ~1 GB** 时 JVM 被压死（**无日志静默退出**）；一次硬杀还会留下 **HSQLDB `onedev.lck` 残留锁**，导致后续启动 `Database lock acquisition failure`；
4. `git add -A` 会**暂存无工作目录的 gitlink 的删除**，构造 fixture 时必须先 `add .gitmodules` 再 `update-index --cacheinfo`，最后直接 `commit`。

---

## 附录 A：核心 git 原语速查（均已 PoC 验证）

```bash
# 分析（零副作用）—— 目标 SHA
git ls-remote <url> refs/heads/main
git ls-remote --heads --tags <url>

# 不检出：写 gitlink（路径已存在于 index）
git update-index --cacheinfo 160000,<sha>,<path>
# 不检出：新增 gitlink（路径不存在）
git update-index --add --cacheinfo 160000,<sha>,<path>

# 检出
git submodule update --init [--recursive] [-- <path>]

# 指定版本（检出模式）
git -C <sub> fetch --tags origin && git -C <sub> checkout --detach <sha>

# 锁定（检出模式，等价写法）
git add <path>

# 嵌套分析（不检出）
git init --bare <cache> && git -C <cache> fetch <url> <sha>
git -C <cache> show <sha>:.gitmodules
git -C <cache> ls-tree <sha> | grep 160000

# 校验
git ls-tree HEAD -- <path>
git submodule status [--recursive]
```

> ⚠️ PowerShell 陷阱：`--cacheinfo 160000,$sha,lib` 中的**逗号会被当作数组分隔符**，必须整体加引号写成 `"160000,$sha,lib"`（本次 PoC 已踩过一次）。

## 附录 B：本次 PoC 现场
- `E:\ai_test\_poc-nocheckout\parent` —— 不检出写 gitlink、检出实体化、到指定版本+锁定
- `E:\ai_test\_poc-nested\parent` + `cache\ProjectPlat.git` —— 未检出时递归不可发现、裸缓存可发现
- 上游源码：`E:\ai_test\SourceGit-submodule\src`（2026.25, master 浅克隆）
