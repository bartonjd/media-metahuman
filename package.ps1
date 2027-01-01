param([string]$WixDll)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $source = Get-Content -Raw -LiteralPath AssemblyInfo.cs
    if ($source -notmatch 'AssemblyFileVersion\("(\d+\.\d+\.\d+)\.0"\)') { throw 'Expected a three-part version followed by .0' }
    $version = $Matches[1]
    $folder = Join-Path $PSScriptRoot "release\v$version"
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $exe = Join-Path $folder 'MediaMetadataEditor.exe'
    $msi = Join-Path $folder 'MediaMetahuman-x64.msi'
    & .\build.ps1 -Output $exe
    $options = @('build','Installer.wxs','-arch','x64','-d',"Version=$version",'-d',"Binary=$exe",'-o',$msi)
    if ($WixDll) { & dotnet --roll-forward Major $WixDll @options }
    else { & wix @options }
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
    foreach ($asset in @($exe,$msi)) {
        $hash = (Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($asset))" | Set-Content -LiteralPath "$asset.sha256" -Encoding Ascii
        Write-Output $asset
    }
} finally {
    Pop-Location
}
