@echo off
rem Builds RamGlance.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find %CSC%
  echo .NET Framework 4.8 is part of Windows 10 and 11; make sure it is enabled.
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /out:RamGlance.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll ^
  RamGlance.cs
if errorlevel 1 exit /b 1
echo Built RamGlance.exe
