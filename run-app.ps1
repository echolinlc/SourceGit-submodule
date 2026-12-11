# 启动已构建的 SourceGit（含批量操作功能）
#
#   pwsh -File E:\ai_test\SourceGit-submodule\run-app.ps1
#
# 若尚未构建（或源码有改动），加 -Rebuild：
#   pwsh -File E:\ai_test\SourceGit-submodule\run-app.ps1 -Rebuild

param(
    [switch] $Rebuild
)

$ErrorActionPreference = 'Stop'

$DotNet = 'E:\ai_test\SourceGit-submodule\dotnet'
$Repo   = 'E:\ai_test\SourceGit-submodule\src'
$Exe    = Join-Path $Repo 'bin\Debug\net10.0\SourceGit.exe'

if (-not (Test-Path (Join-Path $DotNet 'dotnet.exe'))) {
    throw "找不到 .NET SDK：$DotNet\dotnet.exe（路径变了就改本脚本第 12 行）"
}

$env:DOTNET_ROOT = $DotNet
$env:PATH        = "$DotNet;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

if ($Rebuild -or -not (Test-Path $Exe)) {
    $running = Get-Process -Name SourceGit -ErrorAction SilentlyContinue
    if ($running) {
        Write-Host ("检测到 SourceGit 正在运行（pid {0}）。" -f ($running.Id -join ', ')) -ForegroundColor Yellow
        throw "请先关闭正在运行的 SourceGit，再重试（运行中的应用会锁住 bin 下的文件）。"
    }

    Write-Host "构建 SourceGit（Debug）…"
    Push-Location $Repo
    try {
        & "$DotNet\dotnet.exe" build 'SourceGit.csproj' -c Debug -v minimal
        if ($LASTEXITCODE -ne 0) { throw "构建失败（exit $LASTEXITCODE）" }
    }
    finally {
        Pop-Location
    }
}

Write-Host "启动：$Exe"
Start-Process -FilePath $Exe
