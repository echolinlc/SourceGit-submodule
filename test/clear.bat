@echo off

echo 正在清理(.bak)文件...
for /r %%i in (*.bak) do del "%%i"
echo 清理完毕
echo.

echo 正在清理(.mk)文件...
for /r %%i in (*.mk) do del "%%i"
echo 清理完毕
echo.

echo 正在清理(.o)文件...
for /r %%i in (*.o) do del "%%i"
echo 清理完毕
echo.

echo 正在清理（.d）文件...
for /r %%i in (*.d) do del "%%i"
echo 清理完毕
echo.

echo 正在清理（.obj）文件...
for /r %%i in (*.obj) do del "%%i"
echo 清理完毕
echo.

echo 正在清理（.vs）文件...
for /r %%i in (*.vs) do del "%%i"
echo 清理完毕
echo.

echo 正在清理（makefile）文件...
for /r %%i in (makefile) do del "%%i"
echo 清理完毕
echo.

echo 正在清理（.settings.xml）文件...
for /r %%i in (*.settings.xml) do del "%%i"
echo 清理完毕
echo.
pause
