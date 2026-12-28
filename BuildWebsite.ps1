param([switch]$NoZip)
$ErrorActionPreference = 'Stop'
$site = Join-Path $PSScriptRoot 'Website'
$version = ([xml](Get-Content -LiteralPath "$PSScriptRoot/App/RobAFK.csproj" -Raw)).Project.PropertyGroup.Version
if (!(Select-String -LiteralPath "$site/index.html" -SimpleMatch "v$version<" -Quiet)) {
    throw "Update the website version to v$version before packaging."
}
$publish = Join-Path $PSScriptRoot "Release/v$version/publish"
$exe = Join-Path $publish 'RobAFK.exe'
if (!(Test-Path -LiteralPath $exe)) {
    dotnet publish "$PSScriptRoot/App" -c Release -r win-x64 --self-contained true -o $publish
    if ($LASTEXITCODE) { throw 'Windows publish failed' }
}
if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne "$version.0") { throw 'Unexpected executable version' }
$media = Join-Path $site 'media'
New-Item -ItemType Directory -Path $media -Force | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot/App/Winter.jpg","$PSScriptRoot/App/Snowcap.svg" -Destination $media
foreach ($screen in 'autopilot','repeat','overnight','home','stack-prices','loot-editor','loot-highlights','loot-colors','collections',
    'collection-detail','net-worth','net-worth-history','colours','crosshairs','crosshair-editor','classic','winter-settings') {
    Copy-Item -LiteralPath "$PSScriptRoot/docs/$screen.png" -Destination $media
}
Copy-Item -LiteralPath $exe -Destination "$site/RobAFK.exe"
if ((Get-FileHash "$site/RobAFK.exe").Hash -ne (Get-FileHash $exe).Hash) { throw 'Download verification failed' }
if (!$NoZip) {
    $zip = Join-Path $PSScriptRoot "Release/RobAFK-Website-v$version.zip"
    Compress-Archive -Path "$site/*" -DestinationPath $zip -CompressionLevel Fastest -Force
    Write-Output $zip
}
Write-Output "$site/index.html"
