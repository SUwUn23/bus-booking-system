@echo off
REM Chạy tao-mat-khau-hash.ps1 mà không bị chặn bởi ExecutionPolicy.
REM Dùng: nhấp đúp tệp này, hoặc: tao-mat-khau-hash.cmd "MatKhauCuaBan"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tao-mat-khau-hash.ps1" %*
echo.
pause
