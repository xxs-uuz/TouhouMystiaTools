@echo off
chcp 65001 >nul
python -B "%~dp0demo.py" %*
pause
