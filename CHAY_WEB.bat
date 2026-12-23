@echo off
rem Chay ca backend (cong 5000) va frontend (cong 5173) trong mot cua so.
rem Bam phim bat ky trong cua so nay la tat ca hai.
setlocal
title TutorHub - bam phim bat ky de tat web
cd /d "%~dp0"

set "DOTNET=dotnet"
if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
  set "DOTNET=%USERPROFILE%\.dotnet\dotnet.exe"
  set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
)
set "ASPNETCORE_ENVIRONMENT=Development"
rem Tu tao bang con thieu trong CSDL tren may khi mo web
set "Database__AutoMigrateOnStartup=true"
set "LOG_API=%TEMP%\tutorhub-api.log"
set "LOG_WEB=%TEMP%\tutorhub-web.log"

curl -s -f -m 2 -o nul http://localhost:5000/api/health
if not errorlevel 1 goto chay_web
echo [1/3] Dang khoi dong may chu (backend)...
start "" /b cmd /c ""%DOTNET%" run --no-launch-profile --project backend\src\TutorHub.Api --urls http://localhost:5000 > "%LOG_API%" 2>&1 < nul"

:chay_web
curl -s -f -m 2 -o nul http://localhost:5173/
if not errorlevel 1 goto cho
echo [2/3] Dang khoi dong giao dien (frontend)...
start "" /b cmd /c "npx --yes serve frontend -l 5173 > "%LOG_WEB%" 2>&1 < nul"

:cho
echo [3/3] Dang cho web san sang, lan dau co the mat 1-2 phut...
set /a DEM=0
:lap
curl -s -f -m 2 -o nul http://localhost:5000/api/health && curl -s -f -m 2 -o nul http://localhost:5173/ && goto xong
set /a DEM+=1
if %DEM% geq 90 goto loi
ping -n 3 127.0.0.1 >nul
goto lap

:xong
echo.
echo  WEB DA CHAY: http://localhost:5173
echo  Giu cua so nay mo khi dung web. Muon tat web: bam phim bat ky tai day.
if not defined KHONG_MO_TRINH_DUYET start "" http://localhost:5173
pause >nul
echo  Dang tat web...
call :tat
exit /b 0

:loi
echo.
echo  KHONG KHOI DONG DUOC. Kiem tra SQL Server da bat chua, roi xem loi ben duoi:
echo  ---- backend ----
powershell -NoProfile -Command "Get-Content -Tail 15 $env:LOG_API -ErrorAction SilentlyContinue"
echo  ---- frontend ----
powershell -NoProfile -Command "Get-Content -Tail 10 $env:LOG_WEB -ErrorAction SilentlyContinue"
pause
call :tat
exit /b 1

:tat
rem Chi tat cac tien trinh do chinh cua so nay mo ra
powershell -NoProfile -Command "$cha=(Get-CimInstance Win32_Process -Filter ('ProcessId='+$PID)).ParentProcessId; Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$cha) | Where-Object { $_.Name -eq 'cmd.exe' } | ForEach-Object { taskkill /T /F /PID $_.ProcessId | Out-Null }"
exit /b 0
