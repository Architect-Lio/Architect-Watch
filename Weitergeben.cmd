@echo off
rem Baut eine ZIP-Datei fuer andere: ohne deine Einstellungen, .NET muss dort nicht installiert sein.
setlocal
cd /d "%~dp0"

findstr /r "[0-9a-zA-Z]" api-key.txt >nul 2>nul
if errorlevel 1 (
    echo In api-key.txt steht noch kein API-Schluessel. Trag ihn dort ein und starte neu.
    pause
    exit /b 1
)

if exist Weitergabe rmdir /s /q Weitergabe
dotnet publish Architect.csproj -c Release -r win-x64 --self-contained true -p:DebugType=none -o Weitergabe\Architect --nologo
if errorlevel 1 (
    echo Bauen fehlgeschlagen.
    pause
    exit /b 1
)

powershell -NoProfile -Command "Compress-Archive -Path 'Weitergabe\Architect' -DestinationPath 'Weitergabe\Architect.zip' -Force"
if errorlevel 1 (
    echo ZIP konnte nicht erstellt werden.
    pause
    exit /b 1
)
echo.
echo Fertig: %~dp0Weitergabe\Architect.zip
pause
