param([switch]$Test,[switch]$Package,[switch]$WindowTest)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $flags=@('/nologo','/platform:x64','/codepage:65001','/optimize+','/warnaserror+','/win32icon:assets\XueYuSha.ico','/resource:assets\XueYuSha.ico,Xys.Icon')
    $source=@('src\Native.cs','src\Input.cs','src\Layout.cs','dual\*.cs')
    New-Item -ItemType Directory -Force dist,build,dist\0.7.3 | Out-Null
    $binary='dist\0.7.3\XueYuSha.Dual.exe'
    & $csc @flags /target:winexe /out:dist\0.7.3\XueYuSha.Dual.exe @source
    if ($LASTEXITCODE) { throw 'Dual compile failed' }
    if ($Test -or $WindowTest) {
        & $csc @flags /target:exe /main:Xys.Dual.DualTests /out:build\DualTests.exe @source tests\DualTests.cs
        if ($LASTEXITCODE) { throw 'Test compile failed' }
        if ($WindowTest) { & .\build\DualTests.exe --windows }
        else { & .\build\DualTests.exe }
        if ($LASTEXITCODE) { throw 'Dual checks failed' }
    }
    if ($Package) {
        $zip='dist\XueYuSha-Dual-0.7.3-win-x64.zip'
        $code='dist\XueYuSha-Dual-0.7.3-source.zip'
        Compress-Archive -Path $binary,README.md,docs,LICENSE,CHANGELOG.md,TODO.md -DestinationPath $zip -Force
        Compress-Archive -Path .gitignore,assets,dual,src,tests,build.ps1,dual-build.ps1,docs,README.md,LICENSE,CHANGELOG.md,TODO.md,AGENTS.md -DestinationPath $code -Force
        Get-FileHash $binary,$zip,$code | ForEach-Object {
            $_.Hash+'  '+$_.Path.Substring((Resolve-Path dist).Path.Length+1).Replace('\','/')
        } | Set-Content -Encoding ascii dist\DUAL-SHA256.txt
    }
} finally { Pop-Location }
