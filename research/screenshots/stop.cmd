@echo off
if not exist "%~dp0out" mkdir "%~dp0out"
type nul > "%~dp0out\stop"
