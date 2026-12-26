# Synthetic validation only. Never run Harness, ClipGen, ffmpeg, ffprobe or the app.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
. (Join-Path $here 'Validation.ps1')
$script:checks = 0
function Expect-Rejection([scriptblock]$Case) {
    try { & $Case } catch { $script:checks++; return }
    throw 'Se acepto un caso invalido'
}
Expect-Rejection { Assert-PlainEntry ([IO.FileAttributes]::ReparsePoint) 'Junction' }
Expect-Rejection { Assert-PlainEntry ([IO.FileAttributes]::Normal) 'HardLink' }
Expect-Rejection { Assert-LocalPath '..\escape.mp4' }
Expect-Rejection { Assert-LocalPath '\\invalid\fixture.mp4' }
Expect-Rejection { Assert-DistinctPaths @('C:\fixture\a.mp4','C:\fixture\A.mp4') }
$work = New-EscenaRun $env:TEMP
Write-Output "Compilacion exclusiva: $work"
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$val = Join-Path $here 'Validation.cs'
$test = Join-Path $work 'ValidationTests.exe'
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
Push-Location -LiteralPath $work
try {
    $env:TEMP = $work
    $env:TMP = $work
    Expect-Rejection { Assert-LocalPath (Join-Path $work 'missing-ffprobe.exe') }
    Build-EscenaTool $csc (Join-Path $work 'Harness.exe') @('/target:exe',
        "/win32manifest:$here\..\..\EscenaSync.manifest","/reference:$fx\WPF\UIAutomationClient.dll",
        "/reference:$fx\WPF\UIAutomationTypes.dll","/reference:$fx\WPF\WindowsBase.dll",
        '/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Xml.Linq.dll',
        $val,(Join-Path $here 'Harness.cs'))
    Write-Output 'csc Harness exit=0'
    Build-EscenaTool $csc (Join-Path $work 'ClipGen.exe') @('/target:exe','/reference:System.Drawing.dll',(Join-Path $here 'ClipGen.cs'))
    Write-Output 'csc ClipGen exit=0'
    Build-EscenaTool $csc $test @('/target:exe','/reference:System.Xml.Linq.dll',$val,(Join-Path $here 'ValidationTests.cs'))
    Write-Output 'csc ValidationTests exit=0'
    & $test
    if ($LASTEXITCODE -ne 0) { throw 'Fallo de validacion C#' }
    Write-Output "ValidationTests exit=0; PowerShell checks=$script:checks"
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
