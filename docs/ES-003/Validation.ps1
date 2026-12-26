# Functions only. No compilation, probing or launch on import.
function Assert-PlainEntry([IO.FileAttributes]$Attributes, [string]$LinkType) {
    if (($Attributes -band [IO.FileAttributes]::ReparsePoint) -or $LinkType) {
        throw 'Enlace o punto de reanalisis'
    }
}

function Assert-LocalPath([string]$Path, [switch]$Directory) {
    if ($Path -notmatch '^[A-Za-z]:\\[^/:*?"<>|]+$' -or $Path -match '(^|\\)(\.{1,2}|[^\\]*[. ])(\\|$)') {
        throw 'Ruta local absoluta requerida'
    }
    $root = [IO.Path]::GetPathRoot($Path)
    if ([IO.DriveInfo]::new($root).DriveType -ne [IO.DriveType]::Fixed) { throw 'Unidad no local' }
    $part = $root
    foreach ($component in $Path.Substring(3).Split('\')) {
        if (!$component) { throw 'Componente vacio' }
        $part = Join-Path $part $component
        $entry = Get-Item -LiteralPath $part -Force -ErrorAction Stop
        # Windows services its framework compiler through a WinSxS hard link.
        $systemCsc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        if ($part -ine $systemCsc -or $entry.LinkType -ne 'HardLink') {
            Assert-PlainEntry $entry.Attributes $entry.LinkType
        }
    }
    if ($entry.PSIsContainer -ne [bool]$Directory) { throw 'Tipo de ruta incorrecto' }
}

function Assert-DistinctPaths([string[]]$Paths) {
    $seen = @{}
    foreach ($path in $Paths) {
        $canonical = [IO.Path]::GetFullPath($path)
        if ($seen.ContainsKey($canonical)) { throw 'Colision de rutas' }
        $seen[$canonical] = $true
    }
}

function New-EscenaRun([string]$Parent) {
    Assert-LocalPath $Parent -Directory
    $path = Join-Path $Parent ('ES006-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $path -ErrorAction Stop | Out-Null
    Assert-LocalPath $path -Directory
    return $path
}

function Build-EscenaTool([string]$Compiler, [string]$OutputFile, [string[]]$Options) {
    Assert-LocalPath $Compiler
    Assert-LocalPath ([IO.Path]::GetDirectoryName($OutputFile)) -Directory
    if (Test-Path -LiteralPath $OutputFile) { throw 'Ejecutable existente' }
    & $Compiler /nologo /optimize+ /platform:anycpu /codepage:65001 "/out:$OutputFile" @Options
    if ($LASTEXITCODE -ne 0) { throw 'Error de compilacion' }
    Assert-LocalPath $OutputFile
}
