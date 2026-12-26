@echo off
if exist "%~dp0out\pause" (del "%~dp0out\pause" & echo Resumed.) else (type nul > "%~dp0out\pause" & echo Paused.)
timeout /t 2 >nul
