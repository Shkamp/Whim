<#
	.SYNOPSIS
	Creates the Whim installer.
#>

param (
	[Parameter(Mandatory = $true, Position = 0)]
	[ValidateSet('x64', 'arm64')]
	[string]$Architecture
)

$buildDir = "src\Whim.Runner\bin\${Architecture}\Release\net10.0-windows10.0.19041.0"
$version = (Get-Item "${buildDir}\Whim.Runner.exe").VersionInfo.ProductVersion
$installerName = "WhimInstaller-${Architecture}-${version}"

$isccCandidates = @(
	"C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
	"C:\Program Files\Inno Setup 6\ISCC.exe"
	"$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
	$iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
}

if (-not $iscc) {
	Write-Host "Unable to find the Inno Setup compiler (ISCC.exe)"
	exit 1
}

$output = & $iscc .\whim-installer.iss `
	/DMyBuildDir="$buildDir" `
	/DMyOutputBaseFilename="$installerName" `
	/DMyVersion="$version"

$path = ($output -split "`r?`n" | Where-Object { $_ } | Select-Object -Last 1).Trim()

# Test if the installer exists.
if (Test-Path $path) {
	return $path
}
else {
	Write-Host "Failed to create installer"
	Write-Host $output
	exit 1
}
