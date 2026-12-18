param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

Write-Host "Running ZenControl S14 unit tests..." -ForegroundColor Cyan
dotnet test tests/ZenControlS14.Core.Tests/ZenControlS14.Core.Tests.csproj -c Release

if ($SelfContained) {
    Write-Host "Publishing self-contained single-file Windows x64 executable..." -ForegroundColor Cyan
    dotnet publish src/ZenControlS14.App/ZenControlS14.App.csproj `
        -c Release -r win-x64 -p:SelfContained=true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
        -o dist/win-x64-standalone
    Write-Host "Done! Output: dist\win-x64-standalone\ZenControlS14.exe" -ForegroundColor Green
} else {
    Write-Host "Publishing lightweight framework-dependent Windows x64 executable (.NET 8 Desktop Runtime)..." -ForegroundColor Cyan
    dotnet publish src/ZenControlS14.App/ZenControlS14.App.csproj `
        -c Release -r win-x64 -p:SelfContained=false `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false `
        -o dist/win-x64-lite
    Write-Host "Done! Output: dist\win-x64-lite\ZenControlS14.exe" -ForegroundColor Green
}
