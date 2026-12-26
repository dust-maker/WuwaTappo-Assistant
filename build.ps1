param([switch]$LiveCheck)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
$refs = @('/nologo','/codepage:65001','/platform:x64','/optimize+',"/lib:$wpf",'/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:WindowsBase.dll','/r:UIAutomationTypes.dll','/r:UIAutomationClient.dll','/r:Microsoft.CSharp.dll','/r:System.Core.dll')
Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Path 'bin' -Force | Out-Null
    $core = @('src\TappoWindow.cs','src\ClaimEngine.cs','src\Schedule.cs','src\PetHotkey.cs','src\Runner.cs')
    foreach($test in @('EngineTests','ScheduleTests','DiscoveryTests','RunnerTests','ModeTests')) {
        & $compiler @refs "/out:bin\$test.exe" "tests\$test.cs" @core
        if ($LASTEXITCODE -ne 0) {throw "Compile failed ($test)"}
        & ".\bin\$test.exe"
        if ($LASTEXITCODE -ne 0) {throw "Tests failed ($test)"}
    }
    if ($LiveCheck) {
        & '.\bin\DiscoveryTests.exe' --live
        if ($LASTEXITCODE -ne 0) {throw 'Running pet discovery failed'}
    }
    & $compiler @refs /target:winexe /win32manifest:assets\app.manifest /win32icon:assets\TappoChest.ico /resource:assets\TappoChest.ico,TappoChest.ico /out:bin\TappoChestHelper.exe @core src\Program.cs src\StartUp.cs src\ConnectForm.cs
    if ($LASTEXITCODE -ne 0) {throw 'Build failed'}
    Get-Item -LiteralPath 'bin\TappoChestHelper.exe' | Select-Object FullName,Length
} finally {
    Pop-Location
}
