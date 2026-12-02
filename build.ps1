[CmdletBinding()]
param([string]$OutputFile)
$ErrorActionPreference = 'Stop'
if (-not $OutputFile) { $OutputFile = Join-Path $PSScriptRoot 'build\StudySpace.exe' }
$destination = [IO.Path]::GetFullPath($OutputFile)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$sdkRoot = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\UnionMetadata'
if (-not (Test-Path -LiteralPath $sdkRoot)) { throw 'Install a Windows 10 or Windows 11 SDK to build the source.' }
$sdk = Get-ChildItem -LiteralPath $sdkRoot -Directory | Where-Object {
    $_.Name -match '^10\.' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'Windows.winmd'))
} | Sort-Object { [version]$_.Name } | Select-Object -First 1
if (-not $sdk) { throw 'The Windows SDK UnionMetadata Windows.winmd file was not found.' }
$winmd = Join-Path $sdk.FullName 'Windows.winmd'
$icon = Join-Path $PSScriptRoot 'StudySpace.ico'
$art = Join-Path $PSScriptRoot 'botanical.png'
$files = Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs' | Select-Object -ExpandProperty FullName
$options = @('/nologo','/target:winexe','/platform:anycpu','/optimize+','/utf8output',"/out:$destination","/win32icon:$icon",
    "/reference:$winmd","/resource:$art,StudySpace.Botanical",
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll',
    '/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll','/reference:System.Xml.Linq.dll',
    '/reference:System.Runtime.WindowsRuntime.dll','/reference:System.Runtime.dll')
& (Join-Path $framework 'csc.exe') @options @files
if ($LASTEXITCODE) { throw "Compiler exited with code $LASTEXITCODE." }
Write-Output $destination
