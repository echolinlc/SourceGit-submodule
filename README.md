# SourceGit - Opensource Git GUI client.

[![stars](https://img.shields.io/github/stars/sourcegit-org/sourcegit.svg)](https://github.com/sourcegit-org/sourcegit/stargazers)
[![forks](https://img.shields.io/github/forks/sourcegit-org/sourcegit.svg)](https://github.com/sourcegit-org/sourcegit/forks)
[![license](https://img.shields.io/github/license/sourcegit-org/sourcegit.svg)](LICENSE)
[![latest](https://img.shields.io/github/v/release/sourcegit-org/sourcegit.svg)](https://github.com/sourcegit-org/sourcegit/releases/latest)
[![downloads](https://img.shields.io/github/downloads/sourcegit-org/sourcegit/total)](https://github.com/sourcegit-org/sourcegit/releases)

---

> **本仓库是 SourceGit 的一个分支（fork）。** 在上游功能之上新增了
> **多仓库 / 子模块批量操作**能力：把一个文件夹当作一处工作区打开，在一个页面里管理它下面的多个仓库，
> 并围绕子模块做批量更新、锁定与发版。新增功能的完整操作说明见下方
> [批量操作](#批量操作本分支新增)。
> 新增功能的实现细节见本仓库提交历史（分支 `feature/batch-operations`）。

简易操作说明：[批量操作快速说明](../docs/batch-operations-quickstart.md)。

## 批量操作（本分支新增）

### 1. 它解决什么问题

一个解决方案常常包含多个仓库，彼此通过 `.gitmodules` 互相引用子模块（父仓库 → 子模块 → 更深层）。
上游 SourceGit 一次只能打开一个仓库，于是"把 10 个仓库的子模块统一升到某个版本"只能手工重复。

本分支提供：

* 把**一个文件夹**当作工作区打开，页面里就能看到并切换它下面的**多个仓库**；
* 一次对**多个仓库 × 多个子模块**做批量操作，**按 `.gitmodules` 的 `name` 跨仓库匹配**；
* 执行**之前**先给出逐项预览，执行**之后**自动验证；
* 失败隔离：单个仓库失败不影响其他仓库，失败的仓库会回滚；
* 结果需要推送时**不自动推送**，等你确认。

### 2. 怎么进入

| 入口 | 行为 |
|---|---|
| **批量添加** | 从「文件管理器」或仓库管理页进入。选**本地文件夹**（选完立即自动扫描）或填**远程地址**（先检索，再选后续方式） |
| **打开本地仓库** | 选中的是**仓库**时走原生逻辑；选中的是**文件夹**（里面含仓库）时，把它登记为一个"来源"并打开 |
| **克隆** | 保持原生行为：只克隆**单个**仓库 |
| 仓库管理页双击来源 | 打开该来源对应的标签页 |
| 仓库管理页右键 → 在新标签页打开 | 同上 |

**打开一个文件夹之后会发生什么**：开出一个**原生的仓库页**（不是新造的页面类型），
只是**左侧栏多了一块"当前文件夹的仓库"树**（按磁盘层级嵌套，仓库多时可滚动）。
点树里的另一个仓库，页面就切到那个仓库；**其他所有操作与原生完全相同**。

### 3. 批量修改按钮在哪

打开任意仓库页后，**工具栏上「清理本仓库(GC)」的右边**就是新增的「**批量修改**」按钮。
它是一个普通按钮（不是下拉菜单）。点它会：

* 如果这个页面是从**文件夹**打开的，作用范围 = 该文件夹下的**所有仓库**；
* 否则作用范围 = **当前这个仓库**。

仓库管理页也保留了批量入口：在仓库树里多选（按住 `Ctrl`），然后点批量操作。

### 4. 向导：按"作用域"分四段

向导里的每一项都归属一个明确的作用域，从上到下依次是：

#### ① 作用仓库

* 列出本次要操作的父仓库。
* **操作方式**
  * `克隆到工作区`——在本地克隆里提交，**可回滚**；
  * `直连远程（不克隆）`——直接在远端生成提交并推送，**先预演、确认后才推送，已推送不可回滚**。
* **检出工作区**
  * 勾选 = 拉出工作区（慢，但能本地查看/提交）；
  * 不勾选 = 只改记录（快）。

#### ② 子模块设置

* **递归更新**
  * 不勾选（默认）= 只处理第一层子模块；
  * 勾选 = **把更深的层也一并更新**（把孙层的代码也检出出来）。
  * 注意：它只影响"**更新到多深**"。**提交只发生在父仓库**——更深层的版本由**子模块自己的那个提交**决定，本操作不去改它。
* **选择子模块**：按 `.gitmodules` 的 `name` **跨仓库匹配**，勾选即代表"所有仓库里同名的这个子模块"。
* **指定方式**
  * `按子模块名称统一`——**一个名称设一次**，套用到所有仓库；
  * `逐仓库指定`——**每个（仓库 × 子模块）单独设**（列表可过滤、可滚动）。
    *区别*：前者表达"所有仓库都升到 v1.2.0"；后者表达"parent-a 升到 v1.2.0、parent-b 跟最新"。

#### ③ 父仓库设置

* **父仓库版本**——父仓库**自己**走到哪个版本。
* **锁定子模块**（默认**不锁**）
  * **锁定** = 在**父仓库产生一个提交**，把子模块写成上面选的版本。之后别人 checkout 父仓库的这个提交，子模块就是那个版本（被"钉住"）。
  * **不锁** = 父仓库**不产生提交**，只在"检出工作区"开启时更新子模块的工作区。**远程不会被钉住**。
  * 一句话：**锁定只针对父仓库这一层**；子模块内部要不要动它自己记录的下层，由"递归更新"决定。

#### ④ 发布父仓库

* **打 tag**：在父仓库的新提交上打标签。
* **自增格式**：`0.0.1`（小+1）/ `0.1.0`（中+1）/ `1.0.0`（大+1），按**各仓库自身最新的 tag** 递增。

### 5. 版本怎么选（重要）

每个"目标版本"都是**可编辑下拉框**，内容来自**该目标自己的远端**：

| 值 | 含义 |
|---|---|
| `最新（拉取最新提交）` | 拉取该远端**当前最新的那个提交**（执行时解析成一个具体提交） |
| `分支：xxx` | 该远端的分支 |
| `标签：vX.Y.Z` | 该远端的标签（按名称倒序，新的在前） |
| **什么都不选（留空）** | 见下表的**默认规则** |

留空时的默认：

| 字段 | 留空 = |
|---|---|
| **子模块版本** | **父仓库所选版本锁定值**（即父仓库在你选的那个版本里记录的该子模块版本，相对父而定） |
| **父仓库版本** | **它自己的最后 tag 版本**；该仓库**没有 tag** 时**保持不动**（不阻塞） |

> "不填"与"选最新"是两件事：**不填 = 不变**，**最新 = 拉到最新提交**。
> 下拉框里的灰字（`不填 = …`）就是这个默认规则的提示，它**不是**一个可选项。

### 6. 分析预览怎么读

点「**生成预览（不修改任何仓库）**」后，**不会改动任何东西**，只列出逐项结果：

```
变更：b-v1.0.0（父锁定值） → 最新提交（非锁定值，随远端变化）    clone-a · b (L1)
不变更：v1.0.0（无变化）                                        clone-a · （父自身）
不变更：未命名提交（沿用父锁定值）    clone-a · b/lib (L2)   (当前值无对应标签/分支；…)
```

* **变更**行 = `当前版本（父锁定值） → 目标版本（是否锁定值）`；
* **不变更**行 = 该目标不会被改动；
* 目标是**具体版本**标 `（锁定值）`，是**最新提交**标 `（非锁定值，随远端变化）`；
* 当前值若**没有任何标签/分支指向**它，会额外注明。
* 预览**只显示版本，不显示 SHA**。
* 顶部汇总给出：仓库数 / 子模块项数 / 预计提交数 / 跳过数 / 解析失败数 / 是否可执行。

### 7. 执行与结果

点「确定」执行。执行后：

* 逐仓库给出**成功 / 失败 / 跳过**，以及该仓库产生了几个提交、打了什么 tag；
* **失败隔离**：某个仓库失败不影响其他仓库；
* **失败回滚**：失败的仓库会回滚到操作前的状态；
* **自动验证**：执行后重新读一遍实际结果，与计划比对，不一致会明确标出；
* **提交不会自动推送**——结果区出现「**待推送提交**」列表，勾选后点「推送选中」；
  有嵌套时**内层先于外层推送**（外层 gitlink 不能先于它引用的提交发布）。

### 8. 直连模式（不克隆）

选择 `直连远程（不克隆）` 后：

1. 点「确定」时**只做预演**：在裸仓库上算出将生成的提交与新 SHA，**一个远端都不推**；
2. 结果区出现「**直连预演（确认后才会推送）**」，列出每个远端将要推进到什么；
3. 点「**确认推送到远端（无法回滚）**」才真正推送。

### 9. 构建与打包（免安装）

自包含便携版（目标机器**不需要装 .NET**）：

```bash
dotnet publish src/SourceGit.csproj -c Release -r win-x64 \
  -o publish-portable --self-contained true \
  -p:PublishAot=false -p:PublishTrimmed=false
```

产物目录整体拷贝即可运行，双击 `SourceGit.exe`。

上游默认的 **AOT**（体积更小、启动更快）方式：

```bash
dotnet publish src/SourceGit.csproj -c Release -r win-x64 -o publish
```

> AOT 需要 **Visual Studio 2022 的 MSVC 工具链**（`.NET 10` 的 AOT 要用到
> `__dyn_tls_on_demand_init` / `__tls_guard` 等符号）。只有 VS 2017 时链接会失败：
> `LNK2019 / LNK1120`。此时用上面的自包含方式即可。
>
> 另外，本应用用**反射**按约定解析弹窗视图（`ViewModels.X` → `Views.X`），
> 因此自包含方式特意**未启用裁剪**（`PublishTrimmed=false`），以免弹窗被裁掉。

### 10. 已知限制

* **会话恢复**：重启后会恢复上次打开的来源标签页；但只恢复"能打开仓库的"来源。
* 版本下拉的**完整分支/标签列表**依赖远端可访问；远端不可达时该项会退化为不可解析，
  在预览里以"解析失败"标出，且**阻止执行**。
* 「待推送提交」需要人工确认；批量操作**从不自动推送**。

## Screenshots

* Dark Theme

  ![Theme Dark](./screenshots/theme_dark.png)

* Light Theme

  ![Theme Light](./screenshots/theme_light.png)

* Custom

  You can find custom themes from [sourcegit-theme](https://github.com/sourcegit-org/sourcegit-theme.git). And welcome to share your own themes.

## Highlights

* Supports Windows/macOS/Linux
* Opensource/Free
* Fast
* Deutsch/English/Español/Bahasa Indonesia/Français/Italiano/Português/Русский/Українська/简体中文/繁體中文/日本語/தமிழ் (Tamil)/한국어
* Built-in light/dark themes
* Customize theme
* Visual commit graph
* Supports SSH access with each remote
* GIT commands with GUI
  * Clone/Fetch/Pull/Push...
  * Merge/Rebase/Reset/Revert/Cherry-pick...
  * Amend/Reword/Squash
  * Interactive rebase
  * Branches
  * Remotes
  * Tags
  * Stashes
  * Submodules
  * Worktrees
  * Archive
  * Diff
  * Save as patch/apply
  * File histories
  * Blame
  * Revision Diffs
  * Branch Diff
  * Image Diff - Side-By-Side/Swipe/Blend
* Git command logs
* Search commits
* GitFlow
* Git LFS
* Bisect
* Issue Link
* Workspace
* Custom Action
* Create PR on GitHub/Gitlab/Gitea/Gitee/Bitbucket...
* Using AI to generate commit message
* Built-in conventional commit message helper.

> [!WARNING]
> **Linux** only tested on **Debian 12** on both **X11** & **Wayland**.

## How to Use

**To use this tool, you need to install Git(>=2.25.1) first.**

You can download the latest stable from [Releases](https://github.com/sourcegit-org/sourcegit/releases/latest) or download workflow artifacts from [GitHub Actions](https://github.com/sourcegit-org/sourcegit/actions) to try this app based on latest commits.

This software creates a folder, which is platform-dependent, to store user settings, downloaded avatars and crash logs.

| OS      | PATH                                                                                             |
|---------|--------------------------------------------------------------------------------------------------|
| Windows | `%APPDATA%\SourceGit`                                                                            |
| Linux   | `${XDG_CONFIG_HOME}/SourceGit` (preference.json) `${XDG_CACHE_HOME}/SourceGit` (avatars & logs)  |
| macOS   | `~/Library/Application Support/SourceGit`                                                        |

> [!TIP]
> * You can open this data storage directory from the main menu `Open Data Storage Directory`.
> * You can create a `data` folder next to the `SourceGit` executable to force this app to store data (user settings, downloaded avatars and crash logs) into it (Portable-Mode). Only works with Windows packages and Linux AppImages.

For **Windows** users:

* **MSYS Git is NOT supported**. Please use official [Git for Windows](https://git-scm.com/download/win) instead.
* You can install the latest stable by `scoop` with follow commands:
  ```shell
  scoop bucket add extras
  scoop install sourcegit
  ```
* Pre-built binaries can be found in [Releases](https://github.com/sourcegit-org/sourcegit/releases/latest)

> [!NOTE]
> `git-flow` is no longer shipped with **Git for Windows** since `2.51.1`. You can use it by following these steps:
>  * Download [git-flow-next](https://github.com/gittower/git-flow-next/releases)
>  * Unzip & Rename the `git-flow-next` to `git-flow`
>  * Copy to `$GIT_INSTALL_DIR/cmd` or just add its path to you `PATH` directly

For **macOS** users:

* Thanks [@ybeapps](https://github.com/ybeapps) for making `SourceGit` available on `Homebrew`:
  ```shell
  brew install --cask sourcegit
  ```
* If you want to install `SourceGit.app` from GitHub Release manually, you need run following command to make sure it works:
  ```shell
  sudo xattr -cr /Applications/SourceGit.app
  ```
> [!NOTE]
> macOS packages in the `Release` page of this project are all unsigned. If you are worried about potential security issues with the above command, you can download the signed package from the [distribution repository](https://github.com/ybeapps/homebrew-sourcegit/releases) provided by [@ybeapps](https://github.com/ybeapps) (there is no need to execute the above command while installing `SourceGit`).

* Make sure [git-credential-manager](https://github.com/git-ecosystem/git-credential-manager/releases) is installed on your mac.
* You can run `echo $PATH > ~/Library/Application\ Support/SourceGit/PATH` to generate a custom PATH env file to introduce `PATH` env to SourceGit.

For **Linux** users:

* Thanks [@aikawayataro](https://github.com/aikawayataro) for providing `rpm` and `deb` repositories, hosted on [Codeberg](https://codeberg.org/yataro/-/packages).

  `deb` how to:
  ```shell
  sudo mkdir -p /etc/apt/keyrings
  curl https://codeberg.org/api/packages/yataro/debian/repository.key | sudo tee /etc/apt/keyrings/sourcegit.asc
  echo "deb [signed-by=/etc/apt/keyrings/sourcegit.asc, arch=amd64,arm64] https://codeberg.org/api/packages/yataro/debian generic main" | sudo tee /etc/apt/sources.list.d/sourcegit.list
  sudo apt update
  sudo apt install sourcegit
  ```

  `rpm` how to:
  ```shell
  curl https://codeberg.org/api/packages/yataro/rpm.repo | sed -e 's/gpgcheck=1/gpgcheck=0/' > sourcegit.repo

  # Fedora 41 and newer
  sudo dnf config-manager addrepo --from-repofile=./sourcegit.repo
  # Fedora 40 and earlier
  sudo dnf config-manager --add-repo ./sourcegit.repo

  sudo dnf install sourcegit
  ```

  If your distribution isn't using `dnf`, please refer to the documentation of your distribution on how to add an `rpm` repository.

* `AOSC OS`: In addition to AMD64 and ARM64, support for LoongArch and RISC-V has been added.
  ```shell
  sudo oma install sourcegit
  ```
  
> [!NOTE]
> RISC-V support is untested.

* `AppImage` files can be found on [AppImage hub](https://appimage.github.io/SourceGit/), `xdg-open` (`xdg-utils`) must be installed to support open native file manager.
* Make sure [git-credential-manager](https://github.com/git-ecosystem/git-credential-manager/releases) or [git-credential-libsecret](https://pkgs.org/search/?q=git-credential-libsecret) is installed on your Linux.
* Maybe you need to set environment variable `AVALONIA_SCREEN_SCALE_FACTORS`. See https://github.com/AvaloniaUI/Avalonia/wiki/Configuring-X11-per-monitor-DPI.
* If you can NOT type accented characters, such as `ê`, `ó`, try to set the environment variable `AVALONIA_IM_MODULE` to `none`.

## Commandline arguments

Users can also launcher `SourceGit` from commandline. Usage:

```
<SOURCEGIT_EXEC> <DIR>                       // Open repository in existing `SourceGit` instance or a new one
<SOURCEGIT_EXEC> --history <FILE_OR_DIR>     // Launch `SourceGit` to see the history of a file or dir
<SOURCEGIT_EXEC> --blame <FILE_PATH>         // Launch `SourceGit` to blame a file (HEAD version only) 
```

## OpenAI

This software supports using OpenAI or other AI service that has an OpenAI compatible HTTP API to generate commit message. You need configurate the service in `Preference` window.

For `OpenAI`:

* `Server` must be `https://api.openai.com/v1`

For `OrcaRouter`:

* `Server` should be `https://api.orcarouter.ai/v1`
* `API Key` should be an OrcaRouter API key (prefixed with `sk-orca-`)
* A good starting `Model` is `orcarouter/auto`, which routes each request to the best available model

For `Cheaper Inference`:

* `Server` should be `https://api.cheaperinference.com/v1`
* `API Key` should be a Cheaper Inference API key (prefixed with `ci_live_`)
* A good starting `Model` is `gpt-5.4-mini`

For `Opper`:

* `Server` should be `https://api.opper.ai/v3/compat`
* `API Key` should be an Opper API key, created at https://platform.opper.ai
* A good starting `Model` is `gpt-5.4-mini`

For `API Route`:

* `Server` should be `https://global.api-route.com/v1`
* `API Key` should be your API Route API key
* `Model` can be `gpt-6.1-sol` if it is available to your key; otherwise select an available chat model from the fetched catalog
* See the [API documentation](https://github.com/DennyHo0917/api-route/blob/main/API.md) for authentication and model discovery

For other AI service:

* The `Server` should fill in a URL equivalent to OpenAI's `https://api.openai.com/v1`. For example, when using `Ollama`, it should be `http://localhost:11434/v1` instead of `http://localhost:11434/api/generate`
* The `API Key` is optional that depends on the service

## External Tools

This app supports open repository in external tools listed in the table below.

| Tool                          | Windows | macOS | Linux |
|-------------------------------|---------|-------|-------|
| Visual Studio Code            | YES     | YES   | YES   |
| Visual Studio Code - Insiders | YES     | YES   | YES   |
| VSCodium                      | YES     | YES   | YES   |
| Cursor                        | YES     | YES   | YES   |
| Sublime Text                  | YES     | YES   | YES   |
| Zed                           | YES     | YES   | YES   |
| Visual Studio                 | YES     | NO    | NO    |

> [!NOTE]
> This app will try to find those tools based on some pre-defined or expected locations automatically. If you are using one portable version of these tools, it will not be detected by this app.  
> To solve this problem you can add a file named `external_editors.json` in app data storage directory (config dir for Linux) and provide the path directly.  
> User can also exclude some editors by using `external_editors.json`.

The format of `external_editors.json`:
```json
{
    "tools": {
        "Visual Studio Code": "D:\\VSCode\\Code.exe"
    },
    "excludes": [
        "Visual Studio Community 2019"
    ]
}
```

> [!NOTE]
> This app also supports a lot of `JetBrains` IDEs, installing `JetBrains Toolbox` will help this app to find them.

## Conventional Commit Helper

You can define your own conventional commit types (per-repository) by following steps:

1. Create a json file with your own conventional commit type definitions. For example:
```json
[
  {
    "Name": "New Feature",
    "Type": "Feature",
    "Description": "Adding a new feature",
    "PrefillShortDesc": "this is a test"
  },
  {
    "Name": "Bug Fixes",
    "Type": "Fix",
    "Description": "Fixing a bug"
  }
]
```
2. Configure the `Conventional Commit Types` in repository configuration window.  

## Contributing

Everyone is welcome to submit a PR. Please make sure your PR is based on the latest `develop` branch and the target branch of PR is `develop`.

This project has a submodule in `depends/AvaloniaEdit` which is a custom fork of [Official AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit). 
Please make sure it is initialized - enable `--recurse-submodules` option while cloning or run `git submodule update --init` after cloned.

In short, here are the commands to get started once [.NET tools are installed](https://dotnet.microsoft.com/en-us/download):

```sh
dotnet nuget add source https://api.nuget.org/v3/index.json -n nuget.org
dotnet restore
dotnet build
dotnet run --project src/SourceGit.csproj
```

Thanks to all the people who contribute.

[![Contributors](https://contrib.rocks/image?repo=sourcegit-org/sourcegit&columns=20)](https://github.com/sourcegit-org/sourcegit/graphs/contributors)

## Translation Status

You can find the current translation status in [TRANSLATION.md](https://github.com/sourcegit-org/sourcegit/blob/develop/TRANSLATION.md)

### Translate Utility Script

A script that assists with translations by reading the target language, comparing it with the base language, and going through missing keys one by one, so the translator can provide the translations interactively without needing to check each key manually.

#### Usage

Check for a given language (e.g., `pt_BR`) and optionally check for missing translations:

```bash
python translate_helper.py pt_BR [--check]
```

- `pt_BR` is the target language code (change as needed), it should correspond to a file named `pt_BR.axaml` in the `src/Resources/Locales/` directory, so you can replace it with any other language code you want to translate, e.g., `de_DE`, `es_ES`, etc.
- `--check` is an optional flag used to only check for missing keys without prompting for translations, useful for getting a list of missing translations.

The script will read the base language file (`en_US.axaml`) and the target language file (e.g., `pt_BR.axaml`), identify missing keys, and prompt you to provide translations for those keys. If the `--check` flag is used, it will only list the missing keys without prompting for translations.

## Third-Party Components

For detailed license information, see [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).
