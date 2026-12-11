@echo off
rem Oyun bu dosyayi arka planda (pencere acmadan) calistirir.
cd /d "%~dp0"
where node >nul 2>nul || (echo HATA: Node.js kurulu degil. https://nodejs.org & exit /b 9)
set NODE_OPTIONS=--use-system-ca
if not exist node_modules\ws (
  echo Paketler kuruluyor...
  call npm install --no-audit --no-fund
  if errorlevel 1 (echo HATA: npm install basarisiz & exit /b 8)
)
node server.js
