$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fx="$env:ProgramFiles\dotnet\shared"
$refs=@{}
foreach($runtime in 'Microsoft.NETCore.App','Microsoft.WindowsDesktop.App'){
    $dir=Get-ChildItem "$fx\$runtime\8.0.*" -Directory | Sort-Object {[version]$_.Name} | Select-Object -Last 1
    if(!$dir){throw "Missing .NET 8 $runtime"}
    foreach($f in Get-ChildItem $dir.FullName -Filter '*.dll'){
        try { $null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName) } catch { continue }
        $refs[$f.Name]="/r:$($f.FullName)"
    }
}
$flags=@('/nologo','/nostdlib','/noconfig','/codepage:65001','/platform:x64','/optimize+')+$refs.Values
New-Item -ItemType Directory -Force bin | Out-Null
& $csc @flags /target:library /out:bin\SkinAdapter.Core.dll src\Core\*.cs
if($LASTEXITCODE){throw 'Core compilation failed'}
& $csc @flags /target:exe /r:bin\SkinAdapter.Core.dll /out:bin\SkinAdapter.dll src\Desktop\*.cs
if($LASTEXITCODE){throw 'Desktop compilation failed'}
& $csc /nologo /platform:x64 /codepage:65001 /target:winexe /r:System.Windows.Forms.dll /out:bin\SkinAdapter.exe src\Bootstrap.cs
if($LASTEXITCODE){throw 'Host compilation failed'}
Copy-Item src\SkinAdapter.runtimeconfig.json bin -Force
