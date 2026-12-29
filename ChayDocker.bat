@echo off
chcp 65001 >nul
cd /d "%~dp0"
if not exist .env (
  echo Chua co file .env - hay tao tu .env.example va doi mat khau.
  pause
  exit /b 1
)
echo Dang build va chay Quan ly van chuyen bang Docker...
docker compose up -d --build
if errorlevel 1 (
  echo Loi khi chay docker compose. Kiem tra Docker Desktop da mo chua.
  pause
  exit /b 1
)
timeout /t 15 >nul
start http://localhost:8180
