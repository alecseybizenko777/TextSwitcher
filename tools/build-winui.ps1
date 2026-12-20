$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Push-Location -LiteralPath $root
try {
    dotnet publish 'src/winui/TextSwitcher.csproj' -c Release -o 'build/winui'
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
finally {
    Pop-Location
}
