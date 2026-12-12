#!/bin/bash
# Builds and runs the Fizz tests with Mono (Linux / CI). Pass "--filter <Suite>" to run one suite, e.g.
#   ./tests/run.sh --filter FizzStage1Tests
# On Windows use: dotnet build tests\FizzTests\FizzTests.csproj  then  tests\FizzTests\bin\Release\FizzTests.exe --filter FizzStage1Tests
set -e
cd "$(dirname "$0")/.."
API=/usr/lib/mono/4.8-api
LIB=lib/lhm096
mkdir -p tests/out
mcs -target:exe -platform:x64 -main:Fizz.Tests.T -nostdlib -noconfig -langversion:7.2 -nowarn:618,169,414,649,67 \
  -out:tests/out/FizzTests.exe \
  -resource:src/fizz.ico,Fizz.fizz.ico -resource:src/fizz-tray.ico,Fizz.fizz-tray.ico \
  -resource:src/fonts/Outfit-Regular.ttf,Fizz.Outfit-Regular.ttf -resource:src/fonts/Outfit-SemiBold.ttf,Fizz.Outfit-SemiBold.ttf \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll \
  -r:$API/System.Runtime.Serialization.dll -r:$API/System.Xml.dll -r:$API/Facades/System.Runtime.dll -r:$API/System.IO.Compression.dll \
  -r:$LIB/LibreHardwareMonitorLib.dll \
  src/*.cs tests/Tests.cs tests/Render.cs $(ls tests/FizzTests/*.cs 2>/dev/null)
cp $LIB/*.dll tests/out/
mono tests/out/FizzTests.exe "$@"
