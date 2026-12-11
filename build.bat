@echo WebOne build script	11.12.2026
@echo.

@echo Clean up directories:
@rmdir bin\Release /S
@rmdir bin\ReleaseSC /S
@echo.

@echo Checking for packaging toolkit updates...
@dotnet tool update --global dotnet-zip
@IF ERRORLEVEL 1 GOTO NoToolkit
@IF ERRORLEVEL 9009 GOTO NoNetSDK
@dotnet tool update --global dotnet-deb
@IF ERRORLEVEL 1 GOTO NoToolkit
@dotnet tool update --global dotnet-rpm
@IF ERRORLEVEL 1 GOTO NoToolkit
@dotnet tool update --global dotnet-tarball
@IF ERRORLEVEL 1 GOTO NoToolkit
@echo.

:Build
@echo Building WebOne for Debian/Ubuntu, RedHat/CentOS, macOS and Windows...
dotnet restore
dotnet publish -c Release -r linux-x64 -t:CreateDeb,CreateRpm,Clean
dotnet publish -c ReleaseSC -r linux-arm64 -t:CreateDeb,CreateRpm,Clean
dotnet publish -c ReleaseSC -r linux-arm -t:CreateDeb,CreateRpm,Clean
@echo Fix file names of RedHat packages...		(works only with RTM builds)
@cd bin\Release\net10.0\linux-x64\
@ren webone.?.??.?.linux-amd64.rpm webone.?.??.?.linux-x86_64.rpm
@cd ..\..\..\..\bin\ReleaseSC\net10.0\linux-arm64
@ren webone.?.??.?.linux-arm64.rpm webone.?.??.?.linux-aarch64.rpm
@cd ..\..\..\..\bin\ReleaseSC\net10.0\linux-arm
@ren webone.?.??.?.linux-armhf.rpm webone.?.??.?.linux-armhfp.rpm
@cd ..\..\..\..\
dotnet publish -c Release -r osx-x64 -t:CreateZip,Clean
dotnet publish -c Release -r osx-arm64 -t:CreateZip,Clean
dotnet publish -c Release -r win-x86 -t:CreateZip,Clean
dotnet publish -c ReleaseSC -r win-x86 -t:CreateZip,Clean
dotnet publish -c Release -r win-arm64 -t:CreateZip,Clean
dotnet publish -c Release -r win-x64 -t:CreateZip,Clean
@rem Win32 build must be last because else debugging under VS will be broken.
@echo.
@echo All platforms and kinds of packages are processed.
@echo.
@GOTO :EOF

:NoToolkit
@echo BUILD PROBLEM:
@echo Your environment does not have Packaging utilities for .NET installed.
@echo Press any key to install them and try again, or Ctrl+C to exit this script now.
@echo.
@pause
dotnet tool install --global dotnet-zip
dotnet tool install --global dotnet-tarball
dotnet tool install --global dotnet-rpm
dotnet tool install --global dotnet-deb
dotnet zip install
dotnet tarball install
dotnet rpm install
dotnet deb install
@IF ERRORLEVEL 0 GOTO Build
@echo Seems, an error occured. How about to read this:
@echo https://github.com/quamotion/dotnet-packaging  ?
@GOTO :EOF

:NoNetSDK
@echo ERROR:
@echo You need to have Microsoft .NET SDK 10 or Microsoft Visual Studio 2026.
@echo Download it here: https://dotnet.microsoft.com/en-us/download/dotnet/10.0
@echo          or here: https://visualstudio.microsoft.com/vs/community/