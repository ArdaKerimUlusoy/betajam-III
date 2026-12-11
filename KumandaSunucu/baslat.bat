@echo off
cd /d "%~dp0"
where node >nul 2>nul || (echo Node.js yok. https://nodejs.org adresinden LTS surumunu kur. & pause & exit /b)

rem Antivirus/ag HTTPS trafigini denetliyorsa Node'un Windows sertifikalarini kullanmasi gerekir.
set NODE_OPTIONS=--use-system-ca

if not exist node_modules\ws (
  echo Paketler kuruluyor...
  call npm install
  if errorlevel 1 (
    echo.
    echo npm install basarisiz oldu. Yukaridaki hatanin ekran goruntusunu gonder.
    pause
    exit /b
  )
)
node server.js
pause
