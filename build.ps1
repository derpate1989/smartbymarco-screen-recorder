[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework C# compiler is required.'
}

$versionSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\Program.cs') -Raw
$version = [regex]::Match($versionSource, 'const string Version = "([0-9.]+)"').Groups[1].Value
if (-not $version) { throw 'Could not read the app version.' }

$output = Join-Path ([IO.Directory]::CreateDirectory($OutputDirectory).FullName) "SmartByMarco-Screen-Recorder-$version.exe"
Push-Location $PSScriptRoot
try {
    & $compiler /nologo /target:winexe /unsafe /optimize /platform:anycpu /win32manifest:src\recorder.manifest `
        /resource:assets\buy-me-a-coffee.png,SupportButton.png "/out:$output" `
        .\src\Program.cs .\src\Desktop.cs .\src\Audio.cs .\src\Encoder.cs .\src\Toolbar.cs .\src\Settings.cs .\src\DarkDialog.cs
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
    Get-Item -LiteralPath $output
}
finally {
    Pop-Location
}
