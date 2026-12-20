@echo off
chcp 65001 >nul
python -B "%~dp0analyze_ledger.py"
pause
