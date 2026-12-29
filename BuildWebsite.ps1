param([switch]$NoZip)
$ErrorActionPreference = 'Stop'
function Get-ReleaseRevision {
    $revision = git -C $PSScriptRoot rev-parse --verify HEAD
    if ($LASTEXITCODE -or !$revision) { throw 'Cannot identify the RobAFK source commit.' }
    $changes = git -C $PSScriptRoot status --porcelain --untracked-files=all
    if ($LASTEXITCODE -or $changes) { throw 'Build the website from a clean, committed RobAFK checkout.' }
    return $revision
}
$revision = Get-ReleaseRevision
$site = Join-Path $PSScriptRoot 'Website'
$version = ([xml](Get-Content -LiteralPath "$PSScriptRoot/App/RobAFK.csproj" -Raw)).Project.PropertyGroup.Version
if (!(Select-String -LiteralPath "$site/index.html" -SimpleMatch "v$version<" -Quiet)) {
    throw "Update the website version to v$version before packaging."
}
$publish = Join-Path $PSScriptRoot "Release/v$version/publish"
$exe = Join-Path $publish 'RobAFK.exe'
# Several source revisions can share a version. Always publish and check the embedded commit.
dotnet restore "$PSScriptRoot/App/RobAFK.csproj" -r win-x64 --locked-mode
if ($LASTEXITCODE) { throw 'Locked dependency restore failed' }
dotnet publish "$PSScriptRoot/App" -c Release -r win-x64 --self-contained true --no-restore -o $publish
if ($LASTEXITCODE) { throw 'Windows publish failed' }
$info = (Get-Item -LiteralPath $exe).VersionInfo
if ($info.FileVersion -ne "$version.0" -or $info.ProductVersion -ne "$version+$revision") {
    throw 'Published executable does not identify this version and source commit.'
}
if ((Get-ReleaseRevision) -ne $revision) { throw 'RobAFK source changed during publish.' }
$media = Join-Path $site 'media'
New-Item -ItemType Directory -Path $media -Force | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot/App/Winter.jpg","$PSScriptRoot/App/Snowcap.svg" -Destination $media
foreach ($screen in 'autopilot','repeat','overnight','home','stack-prices','loot-editor','loot-highlights','loot-colors','collections',
    'collection-detail','net-worth','net-worth-history','colours','crosshairs','crosshair-editor','classic','winter-settings') {
    Copy-Item -LiteralPath "$PSScriptRoot/docs/$screen.png" -Destination $media
}
$digest = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
foreach ($destination in @("$site/RobAFK.exe", "$PSScriptRoot/Release/RobAFK.exe")) {
    Copy-Item -LiteralPath $exe -Destination $destination
    if ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $digest) {
        throw "Download verification failed for $destination"
    }
}
if (!$NoZip) {
    $zip = Join-Path $PSScriptRoot "Release/RobAFK-Website-v$version.zip"
    Compress-Archive -Path "$site/*" -DestinationPath $zip -CompressionLevel Fastest -Force
    Write-Output $zip
}
Write-Output "$site/index.html"
