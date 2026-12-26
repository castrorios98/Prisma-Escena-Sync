# ES-006. Solo para una ejecucion futura autorizada, sin proyectores.
[CmdletBinding()]
param(
    [switch]$TestShort,
    [switch]$SkipGenerate,
    [string]$Fondo,
    [string]$Subtitulos,
    [Parameter(Mandatory)][string]$Ffmpeg,
    [Parameter(Mandatory)][string]$Ffprobe
)
function Quote-NativeArgument([string]$Value) {
    if ($Value -notmatch '[\s"]') { return $Value }
    $Value = [regex]::Replace($Value, '(\\+)$', '$1$1')
    return '"' + [regex]::Replace($Value, '(\\*)"', '$1$1\"') + '"'
}
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..\..'))
$helper = Join-Path $here 'Validation.ps1'
# Check the helper and ancestors before sourcing any functions.
$component = Get-Item -LiteralPath $helper -Force
while ($null -ne $component) {
    if ($component.LinkType -or ($component.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Enlace en el origen'
    }
    if ($component.PSIsContainer) { $component = $component.Parent }
    else { $component = $component.Directory }
}
. $helper
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$source = @('EscenaSync.Transition.cs','EscenaSync.Installation.cs','EscenaSync.cs','EscenaSync.UI.cs','EscenaSync.Theme.cs') | ForEach-Object { Join-Path $repo $_ }
$logo = Join-Path $repo 'assets\brand\prisma-logo-512.png'
$manifest = Join-Path $repo 'EscenaSync.manifest'
$validation = Join-Path $here 'Validation.cs'
$harness = Join-Path $here 'Harness.cs'
$generator = Join-Path $here 'ClipGen.cs'
foreach ($path in @($Ffmpeg,$Ffprobe,$csc,$logo,$manifest,$harness,$validation,$generator) + $source) {
    Assert-LocalPath $path
}
if ([IO.Path]::GetFileName($Ffmpeg) -ine 'ffmpeg.exe' -or
    [IO.Path]::GetFileName($Ffprobe) -ine 'ffprobe.exe') { throw 'Herramientas locales incorrectas' }
if ($SkipGenerate) {
    Assert-LocalPath $Fondo
    Assert-LocalPath $Subtitulos
    Assert-DistinctPaths @($Fondo,$Subtitulos,$Ffmpeg,$Ffprobe)
} elseif ($Fondo -or $Subtitulos) { throw 'Las rutas de clips requieren -SkipGenerate' }
if (Get-Process -Name 'Kilo*' -ErrorAction SilentlyContinue) { throw 'Aplazar mientras Kilo este activo' }
$work = New-EscenaRun $env:TEMP
Write-Output "Directorio de evidencia: $work"
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
$locks = @()
Push-Location -LiteralPath $work
try {
    $env:TEMP = $work
    $env:TMP = $work
    & $Ffprobe -version | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'ffprobe no disponible' }
    $seconds = if ($TestShort) { 120 } else { 2730 }
    $duration = if ($TestShort) { 25 } else { 2730 }
    $gen = Join-Path $work 'ClipGen.exe'
    $tool = Join-Path $work 'Harness.exe'
    $app = Join-Path $work 'EscenaSync.exe'
    if (!$SkipGenerate) {
        $Fondo = Join-Path $work 'fondo.mp4'
        $Subtitulos = Join-Path $work 'subtitulos.mp4'
    }
    Assert-DistinctPaths @($Fondo,$Subtitulos,$gen,$tool,$app,$Ffmpeg,$Ffprobe)
    if (!$SkipGenerate) {
        Build-EscenaTool $csc $gen @('/target:exe','/reference:System.Drawing.dll',$generator)
        foreach ($role in 'fondo','subtitulos') {
            $path = if ($role -eq 'fondo') { $Fondo } else { $Subtitulos }
            Assert-LocalPath $work -Directory
            if (Test-Path -LiteralPath $path) { throw 'Clip existente' }
            & $gen $path $seconds $role $Ffmpeg 1200
            if ($LASTEXITCODE -ne 0) { throw "Fallo ClipGen $role" }
        }
    }
    foreach ($path in $Fondo,$Subtitulos) {
        Assert-LocalPath $path
        $locks += [IO.File]::Open($path,'Open','Read','Read')
    }
    $refs = @("/win32manifest:$manifest","/reference:$fx\WPF\WindowsBase.dll",
        '/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Xml.Linq.dll')
    Build-EscenaTool $csc $tool ($refs + @('/target:exe',"/reference:$fx\WPF\UIAutomationClient.dll",
        "/reference:$fx\WPF\UIAutomationTypes.dll",$validation,$harness))
    Build-EscenaTool $csc $app ($refs + @('/target:winexe',"/resource:$logo,PrismaLogo.png",
        "/reference:$fx\WPF\PresentationCore.dll","/reference:$fx\WPF\PresentationFramework.dll",
        '/reference:System.Xaml.dll') + $source)
    foreach ($path in $Fondo,$Subtitulos,$tool,$app,$Ffmpeg) { Assert-LocalPath $path }
    $log = Join-Path $work 'ensayo.log'
    $stderr = Join-Path $work 'ensayo.err.log'
    $arguments = @('mode=long', "work=$work", "duration_s=$duration", "fondo=$Fondo",
        "sub=$Subtitulos", "ffmpeg=$Ffmpeg", "ffprobe=$Ffprobe") |
        ForEach-Object { Quote-NativeArgument $_ }
    $run = Start-Process -FilePath $tool -ArgumentList ($arguments -join ' ') -WorkingDirectory $work `
        -RedirectStandardOutput $log -RedirectStandardError $stderr -NoNewWindow -PassThru -Wait
    $code = $run.ExitCode
    Assert-LocalPath $log
    Assert-LocalPath $stderr
    $stdoutText = [IO.File]::ReadAllText($log)
    $stderrText = [IO.File]::ReadAllText($stderr).Trim()
    if ($stdoutText.Length -gt 0) { Write-Output $stdoutText.TrimEnd() }
    if ($stderrText.Length -gt 0) { Write-Output $stderrText }
    if ($stdoutText.Length -eq 0 -or $code -ne 0) {
        $detail = if ($stderrText.Length -gt 0) { " stderr: $stderrText" } else { '' }
        throw "Ensayo incompleto ($code).$detail"
    }
    Write-Output "Validacion de ventanas terminada. Evidencia: $work"
} finally {
    foreach ($stream in $locks) { $stream.Dispose() }
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
