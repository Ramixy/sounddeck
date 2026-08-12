param(
    [switch]$CreateInstaller
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $projectRoot "src\SoundDeck\SoundDeck.csproj"
$publishDirectory = Join-Path $projectRoot "publish"

dotnet test (Join-Path $projectRoot "SoundDeck.sln") -c Release
dotnet publish $projectFile -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $publishDirectory

if ($CreateInstaller) {
    $compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if (-not $compiler) {
        throw "Inno Setup 6 не найден. Установите его и добавьте ISCC.exe в PATH."
    }
    & $compiler.Source (Join-Path $projectRoot "installer\SoundDeck.iss")
}

Write-Host "Релиз готов: $publishDirectory"
