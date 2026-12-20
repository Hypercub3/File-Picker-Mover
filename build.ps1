$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\FilePickerMover.csproj'
$output = Join-Path $PSScriptRoot 'dist'
dotnet publish $project -c Release -r win-x64 --self-contained true -o $output `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Publishing File Picker Mover failed.' }
Get-Item -LiteralPath (Join-Path $output 'FilePickerMover.exe')
