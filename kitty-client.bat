@echo off
cd /d %~dp0
where pythonw >nul 2>nul
if errorlevel 1 (
  echo python needed: python.org
  pause
  exit /b 1
)
python -c "import customtkinter, webview" >nul 2>nul
if errorlevel 1 python -m pip install customtkinter pillow pywebview
start "" pythonw kitty_client.py
