@echo off
cd /d %~dp0
python -m pip install --upgrade pyinstaller customtkinter pillow pywebview
python -m PyInstaller --onefile --windowed --name kitty-client --collect-all customtkinter kitty_client.py
pause
