param([string]$Output = 'MediaMetadataEditor.exe')

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'The 64-bit .NET Framework compiler was not found.'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $sources = 'Icons.cs', 'AssemblyInfo.cs', 'Editor.cs', 'Workspace.cs', 'Operations.cs', 'MediaTools.cs', 'Mp4Metadata.cs', 'Editing.cs', 'Batch.cs'
    & $compiler /nologo /target:winexe /optimize+ /warnaserror+ /platform:x64 /win32icon:Metahuman-M.ico /resource:Icons.svg,Icons.svg /resource:Rosario-Bold.ttf,Rosario-Bold.ttf /resource:Rosario-OFL.txt,Rosario-OFL.txt "/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" "/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll" "/out:$Output" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll $sources
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
} finally {
    Pop-Location
}
