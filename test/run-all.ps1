# 运行全部验证套件（不需外部服务）
#
#   pwsh -File E:\ai_test\SourceGit-submodule\test\run-all.ps1
#
# 套件直接链接 ../../src/Batch/*.cs，所以内核一改，这里立刻反映。

$ErrorActionPreference = 'Continue'

$DotNet = 'E:\ai_test\SourceGit-submodule\dotnet'
if (-not (Test-Path (Join-Path $DotNet 'dotnet.exe'))) {
    throw "找不到 .NET SDK：$DotNet\dotnet.exe（路径变了就改本脚本第 10 行）"
}

$env:DOTNET_ROOT = $DotNet
$env:PATH        = "$DotNet;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$suites = @('p1-planner', 'p5-tag', 'p7-nested', 'p8-selection', 'p11-discovery', 'p12-direct', 'p13-model', 'p14-two-stage', 'p15-batch-commit', 'p10-ui', 'p6-matrix')
$failed = @()

foreach ($suite in $suites) {
    $dir = Join-Path $PSScriptRoot $suite
    if (-not (Test-Path $dir)) { Write-Host "跳过（不存在）：$suite"; continue }

    Push-Location $dir
    try {
        $proj = (Get-ChildItem -Filter '*.csproj' | Select-Object -First 1).Name
        Write-Host ""
        Write-Host "########## $suite ##########" -ForegroundColor Cyan
        & "$DotNet\dotnet.exe" run --project $proj -c Debug -v quiet
        if ($LASTEXITCODE -ne 0) { $failed += $suite }
    }
    finally {
        Pop-Location
    }
}

Write-Host ""
if ($failed.Count -eq 0) {
    Write-Host "全部套件通过" -ForegroundColor Green
    exit 0
}

Write-Host ("失败的套件：{0}" -f ($failed -join ', ')) -ForegroundColor Red
exit 1
