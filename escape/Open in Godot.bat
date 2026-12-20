@echo off
rem Opens the Godot prototype in the Godot editor. Needs Godot 4.7 on your PATH.
where godot >nul 2>nul
if errorlevel 1 (
  echo Godot was not found. Install Godot 4.7, then run this again.
  pause
  exit /b 1
)
start "" godot --editor --path "%~dp0."
