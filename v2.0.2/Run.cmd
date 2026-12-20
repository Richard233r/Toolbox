@echo off
cd /d "%~dp0"
for %%f in ("bin\实用工具箱-v*.exe") do start "" "%%f"
