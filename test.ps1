$samples=@($args | ForEach-Object {(Resolve-Path -LiteralPath $_).Path})
. "$PSScriptRoot\build.ps1"
foreach($fixture in @{'v1'='BASE';'v2'='UPDATED';'missing'='INCOMPATIBLE'}.GetEnumerator()){
    $dir="bin\$($fixture.Key)"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    & $csc @flags /target:library "/out:$dir\NightreignModLauncher.Core.dll" src\Core\Util.cs
    if($LASTEXITCODE){throw 'Core fixture compilation failed'}
    & $csc @flags /target:library "/define:$($fixture.Value)" "/out:$dir\NightreignModLauncher.Infrastructure.dll" tests\LauncherFixture.cs
    if($LASTEXITCODE){throw 'Launcher fixture compilation failed'}
}
& $csc @flags /target:exe /out:bin\Smoke.dll src\Core\*.cs tests\Smoke.cs
if($LASTEXITCODE){throw 'Test compilation failed'}
Copy-Item src\SkinAdapter.runtimeconfig.json bin\Smoke.runtimeconfig.json -Force
dotnet bin\Smoke.dll @samples
if($LASTEXITCODE){throw 'Tests failed'}
