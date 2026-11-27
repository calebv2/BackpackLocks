param(
    [Parameter(Mandatory = $true)]
    [string]$GamePath,
    [string]$UnityEditor = 'C:\Program Files\Unity\Hub\Editor\2020.3.23f1\Editor',
    [string]$OutputPath = (Join-Path $PSScriptRoot 'BackpackLocks.dll')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $UnityEditor 'Data\Tools\Roslyn\csc.exe'
$managed = Join-Path $GamePath 'A Township Tale_Data\Managed'
$melon = Join-Path $GamePath 'MelonLoader\net35'
$responseFile = [System.IO.Path]::GetTempFileName()

try {
    $arguments = @('/nologo', '/target:library', '/langversion:8', '/nostdlib+', '/optimize+', '/warnaserror+')
    $arguments += '/out:"' + [System.IO.Path]::GetFullPath($OutputPath) + '"'
    $arguments += Get-ChildItem -LiteralPath $managed -Filter '*.dll' | ForEach-Object { '/reference:"' + $_.FullName + '"' }
    foreach ($name in @('MelonLoader.dll', '0Harmony.dll')) {
        $arguments += '/reference:"' + (Join-Path $melon $name) + '"'
    }
    $arguments += Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object { '"' + $_.FullName + '"' }
    Set-Content -LiteralPath $responseFile -Value $arguments -Encoding utf8
    & $compiler ('@' + $responseFile)
    if ($LASTEXITCODE -ne 0) { throw "Backpack Locks compilation failed ($LASTEXITCODE)." }
} finally {
    Remove-Item -LiteralPath $responseFile -ErrorAction SilentlyContinue
}
