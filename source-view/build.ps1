<#
  Сборка Orvik Desktop на Windows 11.
  Примеры:
    .\build.ps1                 # Release, нужен установленный .NET 8 Desktop Runtime
    .\build.ps1 -SelfContained  # со встроенным .NET (больше размер, runtime не нужен)
    .\build.ps1 -Test           # сначала прогнать тесты
#>
param(
    [switch]$SelfContained,
    [switch]$Test
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error ".NET SDK 8 не найден. Установите его: https://dotnet.microsoft.com/download/dotnet/8.0"
}

if ($Test) {
    dotnet test tests/Orvik.Tests/Orvik.Tests.csproj -c Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$sc = if ($SelfContained) { "true" } else { "false" }
dotnet publish src/Orvik.Desktop/Orvik.Desktop.csproj -c Release -r win-x64 --self-contained $sc -o dist
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host ""
Write-Host "Готово. Запуск: .\dist\Orvik.exe"
