@echo off
setlocal EnableExtensions

set "RepoRoot=%~dp0"
set "Project=%RepoRoot%src\SourceGit.csproj"
set "DotNet=%RepoRoot%dotnet\dotnet.exe"
set "PackageBuildDir=%RepoRoot%src\bin\Release\net10.0\win-x64\publish"
set "PackageOutDir=%RepoRoot%dist\SourceGit-portable-win-x64"
set "PackageZipPath=%RepoRoot%dist\SourceGit-portable-win-x64.zip"

if not exist "%DotNet%" set "DotNet=dotnet"
if not exist "%Project%" (
    echo Source project not found: "%Project%"
    pause
    exit /b 1
)

tasklist /FI "IMAGENAME eq SourceGit.exe" 2>NUL | find /I "SourceGit.exe" >NUL
if %ERRORLEVEL% EQU 0 (
    set /p KillSourceGit=SourceGit.exe is running. Close it and continue packaging? [Y/N]:
    if /i not "%KillSourceGit%"=="Y" (
        echo Packaging cancelled.
        exit /b 1
    )
    taskkill /IM SourceGit.exe /F >NUL 2>&1
)

set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
set DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
set AVALONIA_TELEMETRY=disable

echo Cleaning previous portable output...
if exist "%PackageBuildDir%" rmdir /s /q "%PackageBuildDir%"
if exist "%PackageOutDir%" rmdir /s /q "%PackageOutDir%"
if exist "%PackageZipPath%" del /q "%PackageZipPath%"

echo Building portable single-file release...
"%DotNet%" publish "%Project%" ^
  -c Release ^
  -r win-x64 ^
  --self-contained true ^
  -p:DisableAOT=true ^
  -p:PublishTrimmed=true ^
  -p:TrimMode=full ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none ^
  -p:DebugSymbols=false ^
  -p:PublishDir="%PackageBuildDir%\"
if %ERRORLEVEL% NEQ 0 (
    echo Build failed.
    pause
    exit /b %ERRORLEVEL%
)

if not exist "%PackageBuildDir%\SourceGit.exe" (
    echo Build succeeded, but SourceGit.exe was not produced.
    pause
    exit /b 1
)

if not exist "%PackageOutDir%" mkdir "%PackageOutDir%"
copy /Y "%PackageBuildDir%\SourceGit.exe" "%PackageOutDir%\" >NUL
if exist "%RepoRoot%src\LICENSE" copy /Y "%RepoRoot%src\LICENSE" "%PackageOutDir%\" >NUL
if exist "%RepoRoot%src\THIRD-PARTY-LICENSES.md" copy /Y "%RepoRoot%src\THIRD-PARTY-LICENSES.md" "%PackageOutDir%\" >NUL

echo Creating portable zip...
if exist "%PackageOutDir%\zh-Hans" rmdir /s /q "%PackageOutDir%\zh-Hans"

powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path \"%PackageOutDir%\*\" -DestinationPath \"%PackageZipPath%\" -Force"
if %ERRORLEVEL% NEQ 0 (
    echo Zip creation failed, but the portable folder is ready: "%PackageOutDir%"
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo Portable release ready:
echo   Folder: %PackageOutDir%
echo   Zip:    %PackageZipPath%
echo.
pause
