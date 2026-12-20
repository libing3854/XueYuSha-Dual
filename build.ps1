param([switch]$Test,[switch]$Package)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force dist,build | Out-Null
$common = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/warn:4','/warnaserror+')
& $csc @common /target:winexe /out:dist\XueYuSha.exe src\*.cs
if ($LASTEXITCODE) { throw "Compilation failed" }
if ($Test) {
    & $csc @common /target:exe /out:build\Tests.exe /main:Xys.Tests src\*.cs tests\Tests.cs
    if ($LASTEXITCODE) { throw "Test compilation failed" }
    & .\build\Tests.exe
    if ($LASTEXITCODE) { throw "Tests failed" }
}
if ($Package) {
    $zip = 'dist\XueYuSha-0.1.0-win-x64.zip'
    Compress-Archive -Path dist\XueYuSha.exe,README.md,LICENSE,docs,CHANGELOG.md,TODO.md -DestinationPath $zip -Force
    Compress-Archive -Path src,tests,build.ps1,README.md,LICENSE,docs,CHANGELOG.md,TODO.md,AGENTS.md,.gitignore -DestinationPath 'dist\XueYuSha-0.1.0-source.zip' -Force
    Get-FileHash dist\XueYuSha.exe, $zip, 'dist\XueYuSha-0.1.0-source.zip' | ForEach-Object {
        $_.Hash+'  '+[IO.Path]::GetFileName($_.Path)
    } | Set-Content -Encoding ascii dist\SHA256SUMS.txt
}
} finally {
    Pop-Location
}

